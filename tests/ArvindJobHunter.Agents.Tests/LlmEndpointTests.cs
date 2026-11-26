using System.Net;
using ArvindJobHunter.Agents.Llm;
using ArvindJobHunter.Application.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Agents.Tests;

/// <summary>Job postings, resume text and the API key are sent to the provider's address, so it has rules.</summary>
public sealed class LlmEndpointTests
{
    [Theory]
    [InlineData("https://api.openai.com/v1/")]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/openai/")]
    [InlineData("http://localhost:11434/v1/")]
    [InlineData("http://192.168.1.20:8080/v1")]
    [InlineData("  https://llm.example.com/v1/  ")]
    public void AWebAddress_CanBeUsed(string address) => Assert.Null(LlmEndpoint.Problem(address));

    [Theory]
    [InlineData(null, "Base URL must be an absolute URL.")]
    [InlineData("", "Base URL must be an absolute URL.")]
    [InlineData("llm.example.com/v1/", "Base URL must be an absolute URL.")]
    [InlineData("ftp://llm.example.com/v1/", "Base URL must start with https:// or http://.")]
    [InlineData("file:///C:/models/", "Base URL must start with https:// or http://.")]
    [InlineData("localhost:11434/v1/", "Base URL must start with https:// or http://.")]
    [InlineData("https://jordan:hunter2@llm.example.com/v1/", "Base URL must not contain a user name or a password. Enter the key in the API key field.")]
    [InlineData("https://sk-0123456789@llm.example.com/v1/", "Base URL must not contain a user name or a password. Enter the key in the API key field.")]
    [InlineData("https://gateway.example.com/openai/v1?api-key=sk-0123456789", "Base URL must not contain a query (?) or a fragment (#): neither is sent to the provider. Enter the key in the API key field.")]
    [InlineData("https://gateway.example.com/v1/#sk-0123456789", "Base URL must not contain a query (?) or a fragment (#): neither is sent to the provider. Enter the key in the API key field.")]
    public void AnythingElse_IsRefused_WithTheReason(string? address, string reason) => Assert.Equal(reason, LlmEndpoint.Problem(address));

    [Theory]
    [InlineData("https://llm.example.com/v1/", "https://llm.example.com/v1/")]
    [InlineData("  http://localhost:11434/v1  ", "http://localhost:11434/v1")]
    // What an earlier version saved, or what configuration holds, was never checked. Only the address itself is repeated.
    [InlineData("https://jordan:hunter2@llm.example.com:8443/v1/", "https://llm.example.com:8443/v1/")]
    [InlineData("https://gateway.example.com/openai/v1?api-key=sk-0123456789#frag", "https://gateway.example.com/openai/v1")]
    [InlineData("ftp://jordan:hunter2@llm.example.com/v1/", "(not a web address)")]
    [InlineData("hunter2", "(not a web address)")]
    [InlineData("", "(not a web address)")]
    [InlineData(null, "(not a web address)")]
    public void WhatIsWrittenToTheAuditTrail_IsTheAddressWithoutAnythingThatCanHoldASecret(string? address, string shown) =>
        Assert.Equal(shown, LlmEndpoint.ForDisplay(address));

    [Theory]
    [InlineData("http://llm.example.com/v1/", "llm.example.com")]
    [InlineData("http://192.168.1.20:8080/v1/", "192.168.1.20")]
    public void PlainHttpToAnotherComputer_IsAllowed_WithAWarningThatNamesTheHost(string address, string host)
    {
        Assert.Null(LlmEndpoint.Problem(address));
        Assert.Equal(
            $"The provider address uses http, so the API key and everything sent to {host} travel unencrypted. Use https unless the provider runs on your own network.",
            LlmEndpoint.Warning(address));
    }

    [Theory]
    [InlineData("https://llm.example.com/v1/")]
    [InlineData("http://localhost:11434/v1/")]
    [InlineData("http://127.0.0.1:11434/v1/")]
    [InlineData("http://[::1]:11434/v1/")]
    [InlineData("ftp://llm.example.com/v1/")]
    [InlineData("")]
    [InlineData(null)]
    public void HttpsAndThisComputer_NeedNoWarning_AndARefusedAddressGetsNone(string? address) => Assert.Null(LlmEndpoint.Warning(address));

    [Theory]
    [InlineData("ftp://llm.example.com/v1/")]
    [InlineData("file:///C:/models/")]
    [InlineData("https://jordan:hunter2@llm.example.com/v1/")]
    [InlineData("https://gateway.example.com/v1?api-key=hunter2")]
    public async Task TheProvider_SendsNothing_ToAnAddressThatIsNotAllowed(string address)
    {
        // Settings refuses such an address, but it can also come from configuration, which nothing checked.
        var handler = new RecordingHandler();
        var provider = new OpenAiLlmProvider(
            new HttpClient(handler),
            new FixedSettings(new RuntimeSettings { LlmProvider = "OpenAI", LlmBaseUrl = address, LlmApiKey = "sk-test", LlmModel = "test-model" }),
            new OpenAiOptions(),
            NullLogger<OpenAiLlmProvider>.Instance);

        // The exception says that the provider was not asked, which a caller needs in order to say what was sent.
        var error = await Assert.ThrowsAsync<LlmNotAskedException>(() =>
            provider.CompleteAsync(new LlmRequest("system", [new LlmMessage("user", "the text of a resume")], "JobAnalysis"), CancellationToken.None));

        Assert.StartsWith("The AI provider address cannot be used.", error.Message);
        Assert.EndsWith("Correct it in Settings.", error.Message);
        // The reason is the rule that was broken; what stands in the address is not repeated.
        Assert.DoesNotContain("hunter2", error.Message);
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task TheProvider_SendsNothing_WithoutAnApiKey()
    {
        var handler = new RecordingHandler();
        var provider = new OpenAiLlmProvider(
            new HttpClient(handler),
            new FixedSettings(new RuntimeSettings { LlmProvider = "OpenAI", LlmBaseUrl = "https://llm.example.com/v1/", LlmApiKey = "", LlmModel = "test-model" }),
            new OpenAiOptions(),
            NullLogger<OpenAiLlmProvider>.Instance);

        var error = await Assert.ThrowsAsync<LlmNotAskedException>(() =>
            provider.CompleteAsync(new LlmRequest("system", [new LlmMessage("user", "the text of a resume")], "JobAnalysis"), CancellationToken.None));

        Assert.Equal("The selected LLM is not configured. Set an API key in Settings.", error.Message);
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task TheProvider_SendsToTheSavedAddress_WhenItIsAllowed()
    {
        var handler = new RecordingHandler();
        var provider = new OpenAiLlmProvider(
            new HttpClient(handler),
            new FixedSettings(new RuntimeSettings { LlmProvider = "OpenAI", LlmBaseUrl = "http://localhost:11434/v1", LlmApiKey = "sk-test", LlmModel = "test-model" }),
            new OpenAiOptions(),
            NullLogger<OpenAiLlmProvider>.Instance);

        var response = await provider.CompleteAsync(new LlmRequest("system", [new LlmMessage("user", "hello")], "JobAnalysis"), CancellationToken.None);

        Assert.Equal("{}", response.Content);
        Assert.Equal(1, handler.Requests);
        Assert.Equal("http://localhost:11434/v1/chat/completions", handler.LastUri);
    }

    [Fact]
    public async Task ARedirectFromTheProvider_IsReported_WithTheAddressItPointsTo_AndWithoutItsQuery()
    {
        var handler = new RecordingHandler
        {
            Answer = () =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
                response.Headers.Location = new Uri("https://elsewhere.example.net/v1/chat/completions?token=abc123");
                return response;
            }
        };
        var provider = new OpenAiLlmProvider(
            new HttpClient(handler),
            new FixedSettings(new RuntimeSettings { LlmProvider = "OpenAI", LlmDisplayName = "Gateway", LlmBaseUrl = "https://llm.example.com/v1/", LlmApiKey = "sk-test", LlmModel = "test-model" }),
            new OpenAiOptions(),
            NullLogger<OpenAiLlmProvider>.Instance);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.CompleteAsync(new LlmRequest("system", [new LlmMessage("user", "the text of a resume")], "JobAnalysis"), CancellationToken.None));

        Assert.Equal(
            "Gateway answered with a redirect (307) to https://elsewhere.example.net/v1/chat/completions. Redirects are not followed, so nothing was sent there. " +
            "If that is the provider's address, save it as the Base URL in Settings.",
            error.Message);
        Assert.Equal(1, handler.Requests);
    }

    private sealed class FixedSettings(RuntimeSettings settings) : IRuntimeSettingsProvider
    {
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(settings);
        public Task SaveAsync(RuntimeSettings settings, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public string? LastUri { get; private set; }
        public Func<HttpResponseMessage> Answer { get; init; } = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"model":"test-model","choices":[{"message":{"content":"{}"}}]}""", System.Text.Encoding.UTF8, "application/json")
        };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            LastUri = request.RequestUri?.ToString();
            return Task.FromResult(Answer());
        }
    }
}
