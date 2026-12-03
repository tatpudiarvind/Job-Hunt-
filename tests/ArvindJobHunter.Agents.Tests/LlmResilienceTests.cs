using System.Net;
using System.Net.Http.Headers;
using ArvindJobHunter.Agents.Llm;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Agents.Tests;

/// <summary>
/// A call to the AI provider is tried again only after a failure that may pass, within a time limit, honouring the
/// provider's Retry-After; an answer of another shape is refused; and every call that went out is counted.
/// </summary>
public sealed class LlmResilienceTests
{
    private const string Answer = """{"requiredSkills":["C#"]}""";
    private readonly List<TimeSpan> waited = [];
    private readonly MemoryRepository<LlmUsage> usage = new(u => u.Id);

    private sealed record AnalysisShape(List<string> RequiredSkills);

    private OpenAiLlmProvider Provider(ScriptedHandler handler, TimeSpan? attempt = null, TimeSpan? call = null, int maxRetries = 2) => new(
        new HttpClient(handler),
        new FixedSettings(new RuntimeSettings { LlmProvider = "OpenAI", LlmDisplayName = "Gateway", LlmBaseUrl = "https://llm.example.com/v1/", LlmApiKey = "sk-test", LlmModel = "test-model" }),
        new OpenAiOptions(),
        NullLogger<OpenAiLlmProvider>.Instance,
        new LlmCallOptions
        {
            MaxRetries = maxRetries, AttemptTimeout = attempt ?? TimeSpan.FromSeconds(30), CallTimeout = call ?? TimeSpan.FromSeconds(120),
            Delay = (wait, _) => { waited.Add(wait); return Task.CompletedTask; }
        },
        new LlmUsageService(usage, new FixedSettings(new RuntimeSettings()), NullLogger<LlmUsageService>.Instance));

    private static LlmRequest Request() => new("system", [new LlmMessage("user", "the posting")], "JobAnalysis", Prompt: PromptCatalog.JobAnalysis);

    private static HttpResponseMessage Ok(string content = Answer) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new
        {
            model = "test-model-2026", choices = new[] { new { message = new { content } } }, usage = new { prompt_tokens = 120, completion_tokens = 30 }
        }), System.Text.Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Refused(HttpStatusCode status, string message, TimeSpan? retryAfter = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { error = new { message } })) };
        if (retryAfter is { } wait) response.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
        return response;
    }

    private LlmUsage Counted() => Assert.Single(usage.ListAsync(CancellationToken.None).Result);

    [Fact]
    public async Task TooManyRequests_IsTriedAgain_AfterTheWaitTheProviderAskedFor_AndTheCallIsCountedOnce()
    {
        var handler = new ScriptedHandler(Now(() => Refused(HttpStatusCode.TooManyRequests, "Rate limit reached", TimeSpan.FromSeconds(3))), Now(() => Ok()));

        var (value, response) = await Provider(handler).AskAsync<AnalysisShape>(Request(), CancellationToken.None);

        Assert.Equal(["C#"], value.RequiredSkills);
        Assert.Equal((120, 30), (response.PromptTokens, response.CompletionTokens));
        Assert.Equal([TimeSpan.FromSeconds(3)], waited);
        Assert.Equal(2, handler.Requests);
        var counted = Counted();
        Assert.Equal(("Gateway", "test-model", "job-analysis@1"), (counted.Provider, counted.Model, counted.Prompt));
        Assert.Equal((1, 1, 0, 0, 1, 120L, 30L), (counted.Calls, counted.Answered, counted.Unusable, counted.Failed, counted.Retries, counted.PromptTokens, counted.CompletionTokens));
    }

    [Fact]
    public async Task AFaultOfTheProvider_IsTriedAtMostTwiceMore_WaitingLongerEachTime_AndThenFailsWithItsReason()
    {
        var handler = new ScriptedHandler(Now(() => Refused(HttpStatusCode.ServiceUnavailable, "The model is overloaded")));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => Provider(handler).CompleteAsync(Request(), CancellationToken.None));

        Assert.Equal("Gateway returned 503 Service Unavailable: The model is overloaded. It was tried 3 times.", error.Message);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], waited);
        Assert.Equal(3, handler.Requests);
        Assert.Equal((1, 0, 1, 2), (Counted().Calls, Counted().Answered, Counted().Failed, Counted().Retries));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotImplemented)]
    public async Task ARefusalThatWouldNotPass_IsNotTriedAgain(HttpStatusCode status)
    {
        var handler = new ScriptedHandler(Now(() => Refused(status, "No")));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => Provider(handler).CompleteAsync(Request(), CancellationToken.None));

        Assert.StartsWith($"Gateway returned {(int)status} ", error.Message);
        Assert.DoesNotContain("tried", error.Message);
        Assert.Equal(1, handler.Requests);
        Assert.Empty(waited);
        Assert.Equal((1, 1, 0), (Counted().Calls, Counted().Failed, Counted().Retries));
    }

    [Fact]
    public async Task AWaitLongerThanTheCallMayTake_IsNotWaited_AndTheReasonSaysSo()
    {
        var handler = new ScriptedHandler(Now(() => Refused(HttpStatusCode.TooManyRequests, "Slow down", TimeSpan.FromMinutes(5))), Now(() => Ok()));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => Provider(handler).CompleteAsync(Request(), CancellationToken.None));

        Assert.Equal("Gateway returned 429 Too Many Requests: Slow down. It asked to wait 300 seconds before trying again, longer than what is left of the 120 seconds a call may take.", error.Message);
        Assert.Equal(1, handler.Requests);
        Assert.Empty(waited);
    }

    [Fact]
    public async Task AWaitThatFitsTheCallButNotWhatIsLeftOfIt_IsNotWaited_AndTheReasonSaysSo()
    {
        // The refusal comes after half the call's time, and asks for a wait shorter than the call but longer than the rest.
        var handler = new ScriptedHandler(
            async ct => { await Task.Delay(TimeSpan.FromMilliseconds(1500), ct); return Refused(HttpStatusCode.TooManyRequests, "Slow down", TimeSpan.FromSeconds(2)); },
            Now(() => Ok()));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Provider(handler, attempt: TimeSpan.FromSeconds(3), call: TimeSpan.FromSeconds(3)).CompleteAsync(Request(), CancellationToken.None));

        Assert.Equal("Gateway returned 429 Too Many Requests: Slow down. It asked to wait 2 seconds before trying again, longer than what is left of the 3 seconds a call may take.", error.Message);
        Assert.Equal(1, handler.Requests);
        Assert.Empty(waited);
    }

    [Fact]
    public async Task AnAttemptLeftLessThanItsOwnTime_IsEndedByTheCallsLimit_AndTheReasonNamesThatLimit()
    {
        // The first refusal comes late, so the second attempt has only what is left of the call: less than an attempt may take.
        var handler = new ScriptedHandler(
            async ct => { await Task.Delay(TimeSpan.FromMilliseconds(1500), ct); return Refused(HttpStatusCode.ServiceUnavailable, "Busy", TimeSpan.Zero); },
            async ct => { await Task.Delay(Timeout.Infinite, ct); return Ok(); });

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Provider(handler, attempt: TimeSpan.FromSeconds(2), call: TimeSpan.FromSeconds(3)).CompleteAsync(Request(), CancellationToken.None));

        Assert.Equal("Gateway did not answer within 3 seconds. It was tried 2 times.", error.Message);
        Assert.Equal(2, handler.Requests);
        Assert.Equal([TimeSpan.Zero], waited);
        Assert.Equal((1, 1, 1), (Counted().Calls, Counted().Failed, Counted().Retries));
    }

    [Fact]
    public async Task NoAnswerInTime_IsTriedAgain_AndNoConnection_AsWell()
    {
        var handler = new ScriptedHandler(
            async ct => { await Task.Delay(Timeout.Infinite, ct); return Ok(); },
            _ => throw new HttpRequestException("No connection could be made because the target machine actively refused it."),
            Now(() => Ok()));

        var response = await Provider(handler, attempt: TimeSpan.FromMilliseconds(200)).CompleteAsync(Request(), CancellationToken.None);

        Assert.Equal(Answer, response.Content);
        Assert.Equal(3, handler.Requests);
        Assert.Equal((1, 1, 2), (Counted().Calls, Counted().Answered, Counted().Retries));
    }

    [Fact]
    public async Task ACallWithNoAnswerInTime_EndsWithTheTimeItMayTake()
    {
        var handler = new ScriptedHandler(async ct => { await Task.Delay(Timeout.Infinite, ct); return Ok(); });

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Provider(handler, attempt: TimeSpan.FromMilliseconds(150), maxRetries: 1).CompleteAsync(Request(), CancellationToken.None));

        Assert.Equal("Gateway did not answer within 1 second. It was tried 2 times.", error.Message);
        Assert.Equal(2, handler.Requests);
        Assert.Equal((1, 1, 1), (Counted().Calls, Counted().Failed, Counted().Retries));
    }

    [Fact]
    public async Task ACallTheUserCancels_IsNeitherTriedAgainNorCounted_AndEndsAsCancelled()
    {
        using var cancel = new CancellationTokenSource();
        var handler = new ScriptedHandler(async ct => { cancel.Cancel(); await Task.Delay(Timeout.Infinite, ct); return Ok(); }, Now(() => Ok()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Provider(handler).CompleteAsync(Request(), cancel.Token));

        Assert.Equal(1, handler.Requests);
        Assert.Empty(waited);
        Assert.Empty(await usage.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAnswerOfAnotherShape_IsRefusedWithItsReason_AndCountedAsUnusable_WithTheTokensItCost()
    {
        var handler = new ScriptedHandler(Now(() => Ok("""{"summary":"A backend role."}""")));

        var error = await Assert.ThrowsAsync<LlmAnswerException>(() => Provider(handler).AskAsync<AnalysisShape>(Request(), CancellationToken.None));

        Assert.Equal("The AI provider's answer could not be used: it has no requiredSkills.", error.Message);
        Assert.Equal(PromptCatalog.JobAnalysis, error.Prompt);
        Assert.Equal(1, handler.Requests);
        Assert.Equal((1, 0, 1, 0, 120L), (Counted().Calls, Counted().Answered, Counted().Unusable, Counted().Failed, Counted().PromptTokens));
    }

    [Fact]
    public async Task ARedirect_IsNeitherFollowedNorTriedAgain_AndNothingIsCountedWhenNothingWasSent()
    {
        var redirect = new ScriptedHandler(Now(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
            response.Headers.Location = new Uri("https://elsewhere.example.net/v1/chat/completions");
            return response;
        }));
        await Assert.ThrowsAsync<HttpRequestException>(() => Provider(redirect).CompleteAsync(Request(), CancellationToken.None));
        Assert.Equal((1, 1), (redirect.Requests, Counted().Failed));

        // Without an API key nothing is sent, so there is no call to count.
        var unset = new OpenAiLlmProvider(new HttpClient(new ScriptedHandler(Now(() => Ok()))), new FixedSettings(new RuntimeSettings { LlmProvider = "OpenAI", LlmApiKey = "" }),
            new OpenAiOptions(), NullLogger<OpenAiLlmProvider>.Instance, new LlmCallOptions(), new LlmUsageService(usage, new FixedSettings(new RuntimeSettings()), NullLogger<LlmUsageService>.Instance));
        await Assert.ThrowsAsync<LlmNotAskedException>(() => unset.CompleteAsync(Request(), CancellationToken.None));
        Assert.Equal(1, Counted().Calls);
    }

    /// <summary>An answer of the handler that is there at once.</summary>
    private static Func<CancellationToken, Task<HttpResponseMessage>> Now(Func<HttpResponseMessage> answer) => _ => Task.FromResult(answer());

    private sealed class ScriptedHandler(params Func<CancellationToken, Task<HttpResponseMessage>>[] answers) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var answer = answers[Math.Min(Requests, answers.Length - 1)];
            Requests++;
            return answer(cancellationToken);
        }
    }

    private sealed class FixedSettings(RuntimeSettings settings) : IRuntimeSettingsProvider
    {
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(settings);
        public Task SaveAsync(RuntimeSettings settings, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class MemoryRepository<T>(Func<T, Guid> id) : IRepository<T> where T : class
    {
        private readonly List<T> items = [];
        public Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<T>>(items.ToList());
        public Task<T?> GetAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult(items.FirstOrDefault(item => id(item) == key));
        public Task UpsertAsync(T item, CancellationToken cancellationToken)
        {
            items.RemoveAll(existing => id(existing) == id(item));
            items.Add(item);
            return Task.CompletedTask;
        }

        public Task<bool> DeleteAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult(items.RemoveAll(item => id(item) == key) > 0);
    }
}
