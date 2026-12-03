using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Agents.Llm;

public sealed class OpenAiOptions
{
    public string ApiKey { get; init; } = "";
    public string Model { get; init; } = "gpt-4o-mini";
    public string BaseUrl { get; init; } = "https://api.openai.com/v1/";
    public string DisplayName { get; init; } = "OpenAI";
}

/// <summary>
/// How long a call to the AI provider may take, and how often it is tried again after a failure that may pass: a 429,
/// a 5xx other than 501 and 505, no answer in time, or no connection. Configuration: <c>Llm:MaxRetries</c>,
/// <c>Llm:AttemptTimeoutSeconds</c> and <c>Llm:CallTimeoutSeconds</c>.
/// </summary>
public sealed class LlmCallOptions
{
    /// <summary>The most attempts made again after the first.</summary>
    public int MaxRetries { get; init; } = 2;

    /// <summary>How long one attempt may take.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(100);

    /// <summary>How long the call may take with its attempts and the waits between them.</summary>
    public TimeSpan CallTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>Waits before an attempt made again. Tests replace it.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
}

/// <summary>
/// Optional OpenAI-compatible chat-completions adapter. Can target OpenAI, proxies, and local/self-hosted endpoints
/// with the same API shape. A failure that may pass is tried again within <see cref="LlmCallOptions"/>, honouring the
/// provider's <c>Retry-After</c>; an answer is checked against the shape the caller asked for; and every call that went
/// out is counted in the AI usage (<see cref="LlmUsageService"/>).
/// </summary>
public sealed class OpenAiLlmProvider(HttpClient httpClient, IRuntimeSettingsProvider settings, OpenAiOptions options, ILogger<OpenAiLlmProvider> logger,
    LlmCallOptions? calls = null, LlmUsageService? usage = null) : ILlmProvider
{
    private const int MaxErrorDetailLength = 500;
    private static readonly JsonSerializerOptions RequestJson = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly LlmCallOptions limits = calls ?? new LlmCallOptions();

    public string Name => "OpenAI";
    public bool IsConfigured => true;

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var resolved = Resolve(current);
        if (string.IsNullOrWhiteSpace(resolved.ApiKey)) throw new LlmNotAskedException("The selected LLM is not configured. Set an API key in Settings.");
        // The address can also come from configuration, which Settings never checked. Nothing is sent to one that is not a web address.
        if (LlmEndpoint.Problem(resolved.BaseUrl) is { } problem) throw new LlmNotAskedException($"The AI provider address cannot be used. {problem} Correct it in Settings.");

        var messages = new List<object> { new { role = "system", content = request.SystemPrompt } };
        messages.AddRange(request.Messages.Select(m => new { role = m.Role, content = m.Content }));
        var body = JsonSerializer.Serialize(new
        {
            model = resolved.Model,
            temperature = request.Temperature,
            response_format = request.JsonSchemaName is null ? null : new { type = "json_object" },
            messages
        }, RequestJson);

        var endpoint = new Uri(new Uri(resolved.BaseUrl), "chat/completions");
        var schema = request.Prompt?.ToString() ?? request.JsonSchemaName ?? "text";
        logger.LogDebug("LLM request to {Endpoint}: model {Model}, prompt {Prompt}, {PromptCharacters} prompt characters",
            endpoint, resolved.Model, schema, request.SystemPrompt.Length + request.Messages.Sum(m => m.Content.Length));

        var watch = Stopwatch.StartNew();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(limits.CallTimeout);
        TimeSpan Left() => limits.CallTimeout - watch.Elapsed;
        var retries = 0;
        Task CountAsync(LlmCallOutcome outcome, int? promptTokens = null, int? completionTokens = null) =>
            usage?.RecordAsync(new LlmCall(resolved.DisplayName, resolved.Model, request.Prompt, outcome, retries, promptTokens, completionTokens)) ?? Task.CompletedTask;

        while (true)
        {
            Exception failure;
            TimeSpan? retryAfter = null;
            using (var attempt = CancellationTokenSource.CreateLinkedTokenSource(budget.Token))
            {
                // An attempt has its own time, or what is left of the call's when that is less.
                var attemptLimit = Shortest(limits.AttemptTimeout, Left());
                attempt.CancelAfter(attemptLimit);
                try
                {
                    using var message = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
                    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", resolved.ApiKey);
                    using var response = await httpClient.SendAsync(message, attempt.Token);
                    if ((int)response.StatusCode is >= 300 and < 400)
                    {
                        await CountAsync(LlmCallOutcome.FAILED);
                        throw Redirected(response, endpoint, resolved, schema);
                    }

                    if (response.IsSuccessStatusCode)
                    {
                        var payload = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(attempt.Token);
                        if (payload is null)
                        {
                            await CountAsync(LlmCallOutcome.FAILED);
                            throw new InvalidOperationException("Empty response from the configured LLM provider.");
                        }

                        return await AnsweredAsync(payload, request, resolved, schema, watch, CountAsync);
                    }

                    var detail = ErrorDetail(await response.Content.ReadAsStringAsync(attempt.Token));
                    logger.LogError("LLM call to {Endpoint} (model {Model}, prompt {Prompt}) failed with {StatusCode} {Reason} after {ElapsedMs} ms: {Detail}",
                        endpoint, resolved.Model, schema, (int)response.StatusCode, response.ReasonPhrase, watch.ElapsedMilliseconds, detail);
                    failure = new HttpRequestException($"{resolved.DisplayName} returned {(int)response.StatusCode} {response.ReasonPhrase}: {detail}", null, response.StatusCode);
                    if (!MayPass(response.StatusCode))
                    {
                        await CountAsync(LlmCallOutcome.FAILED);
                        throw failure;
                    }

                    retryAfter = RetryAfter(response);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // No answer within the attempt's time, or within what was left of the call's: the provider is slow, or
                    // does not answer. An attempt that had less than its own time was ended by the call's limit.
                    var limit = budget.IsCancellationRequested || attemptLimit < limits.AttemptTimeout ? limits.CallTimeout : limits.AttemptTimeout;
                    logger.LogWarning("LLM call to {Endpoint} (model {Model}, prompt {Prompt}) got no answer within {Limit}", endpoint, resolved.Model, schema, Seconds(limit));
                    failure = new HttpRequestException($"{resolved.DisplayName} did not answer within {Seconds(limit)}.");
                }
                catch (HttpRequestException ex) when (ex.StatusCode is null)
                {
                    // No connection, or the connection broke: the provider may be starting or briefly away.
                    logger.LogWarning(ex, "LLM call to {Endpoint} (model {Model}, prompt {Prompt}) could not reach the provider", endpoint, resolved.Model, schema);
                    failure = new HttpRequestException($"{resolved.DisplayName} could not be reached: {ex.Message}", ex);
                }
                catch (JsonException ex)
                {
                    await CountAsync(LlmCallOutcome.FAILED);
                    throw new InvalidOperationException($"{resolved.DisplayName} answered with something that is not a chat completion.", ex);
                }
            }

            var wait = retryAfter ?? TimeSpan.FromSeconds(Math.Pow(2, retries));
            if (retries >= limits.MaxRetries || budget.IsCancellationRequested || wait >= Left())
            {
                await CountAsync(LlmCallOutcome.FAILED);
                var tried = retries == 0 ? "" : $" It was tried {retries + 1} times.";
                var waitTooLong = retryAfter is { } asked && asked >= Left() && retries < limits.MaxRetries && !budget.IsCancellationRequested
                    ? $" It asked to wait {Seconds(asked)} before trying again, longer than what is left of the {Seconds(limits.CallTimeout)} a call may take."
                    : "";
                throw new HttpRequestException(Sentence(failure.Message) + waitTooLong + tried, failure.InnerException ?? failure, (failure as HttpRequestException)?.StatusCode);
            }

            retries++;
            logger.LogWarning("LLM call to {Endpoint} (model {Model}, prompt {Prompt}) is tried again in {Wait} ms (retry {Retry} of {MaxRetries}): {Failure}",
                endpoint, resolved.Model, schema, (int)wait.TotalMilliseconds, retries, limits.MaxRetries, failure.Message);
            try
            {
                await limits.Delay(wait, budget.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                await CountAsync(LlmCallOutcome.FAILED);
                throw new HttpRequestException($"{resolved.DisplayName} did not answer within {Seconds(limits.CallTimeout)}. It was tried {retries} times.", failure);
            }
        }
    }

    /// <summary>The answer, checked against the shape the caller asked for, and counted.</summary>
    private async Task<LlmResponse> AnsweredAsync(ChatCompletionResponse payload, LlmRequest request, OpenAiOptions resolved, string schema, Stopwatch watch,
        Func<LlmCallOutcome, int?, int?, Task> countAsync)
    {
        var content = payload.Choices.FirstOrDefault()?.Message.Content ?? "";
        var (promptTokens, completionTokens) = (payload.Usage?.PromptTokens, payload.Usage?.CompletionTokens);
        logger.LogInformation("LLM {Provider} ({Model}) answered {Prompt} in {ElapsedMs} ms · tokens {PromptTokens} prompt + {CompletionTokens} completion",
            resolved.DisplayName, payload.Model ?? resolved.Model, schema, watch.ElapsedMilliseconds,
            promptTokens?.ToString() ?? "?", completionTokens?.ToString() ?? "?");
        if (content.Length == 0) logger.LogWarning("LLM {Provider} returned an empty message for {Prompt}", resolved.DisplayName, schema);
        if (request.Answer is { } shape)
        {
            try
            {
                LlmAnswer.Read(content, shape, request.Prompt);
            }
            catch (LlmAnswerException ex)
            {
                // What the answer said is not logged: it may repeat the resume or the profile.
                logger.LogWarning("LLM {Provider} ({Model}) answered {Prompt} in a shape that cannot be used: {Reason}", resolved.DisplayName, resolved.Model, schema, ex.Reason);
                await countAsync(LlmCallOutcome.UNUSABLE, promptTokens, completionTokens);
                throw;
            }
        }

        await countAsync(LlmCallOutcome.ANSWERED, promptTokens, completionTokens);
        return new LlmResponse(content, resolved.DisplayName, payload.Model ?? resolved.Model, promptTokens, completionTokens);
    }

    private HttpRequestException Redirected(HttpResponseMessage response, Uri endpoint, OpenAiOptions resolved, string schema)
    {
        // The client does not follow redirects, so the prompt went to the saved address only. Say where the
        // provider pointed, without the query: the user decides whether that address is to be trusted.
        var location = response.Headers.Location;
        var target = "another address";
        if (location is not null)
        {
            var absolute = location.IsAbsoluteUri ? location : new Uri(endpoint, location);
            target = $"{absolute.Scheme}://{absolute.Authority}{absolute.AbsolutePath}";
        }

        logger.LogError("LLM call to {Endpoint} (model {Model}, prompt {Prompt}) was answered with a redirect ({StatusCode}) to {Target}; it was not followed",
            endpoint, resolved.Model, schema, (int)response.StatusCode, target);
        return new HttpRequestException(
            $"{resolved.DisplayName} answered with a redirect ({(int)response.StatusCode}) to {target}. Redirects are not followed, so nothing was sent there. If that is the provider's address, save it as the Base URL in Settings.",
            null, response.StatusCode);
    }

    /// <summary>A refusal that may pass when asked again: too many requests, or a fault of the provider that is not lasting.</summary>
    private static bool MayPass(System.Net.HttpStatusCode status) =>
        (int)status is 408 or 429 || ((int)status is >= 500 and < 600 && (int)status is not 501 and not 505);

    /// <summary>How long the provider asked to wait, as seconds or as a date; null when it did not say.</summary>
    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta < TimeSpan.Zero ? TimeSpan.Zero : delta,
            { Date: { } date } => date - DateTimeOffset.UtcNow is var wait && wait > TimeSpan.Zero ? wait : TimeSpan.Zero,
            _ => null
        };

    private static TimeSpan Shortest(TimeSpan left, TimeSpan right) => left < right ? (left > TimeSpan.Zero ? left : TimeSpan.Zero) : (right > TimeSpan.Zero ? right : TimeSpan.Zero);

    /// <summary>A time in whole seconds, rounded up: "1 second", "120 seconds".</summary>
    private static string Seconds(TimeSpan time) => (int)Math.Ceiling(time.TotalSeconds) is var n && n == 1 ? "1 second" : $"{n} seconds";

    private static string Sentence(string text) => text.TrimEnd() is var trimmed && (trimmed.EndsWith('.') || trimmed.EndsWith('…')) ? trimmed : trimmed + ".";
    /// <summary>Provider values served by this OpenAI-compatible adapter (Gemini exposes an OpenAI-compatible endpoint).</summary>
    public static bool Handles(string? provider) =>
        string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "Gemini", StringComparison.OrdinalIgnoreCase);

    public bool CanResolve(RuntimeSettings settings) =>
        Handles(settings.LlmProvider)
        && !string.IsNullOrWhiteSpace(Resolve(settings).ApiKey);

    public string DisplayName(RuntimeSettings settings) => Resolve(settings).DisplayName;

    /// <summary>OpenAI-style APIs explain failures in <c>{"error":{"message":…}}</c>; keep that text so the user sees why a run failed.</summary>
    private static string ErrorDetail(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var text) && text.ValueKind == JsonValueKind.String) return Truncate(text.GetString()!);
                if (error.ValueKind == JsonValueKind.String) return Truncate(error.GetString()!);
            }
        }
        catch (JsonException)
        {
            // not JSON; fall through to the raw body
        }

        return string.IsNullOrWhiteSpace(body) ? "(empty response body)" : Truncate(body.Trim());
    }

    private static string Truncate(string value) => value.Length <= MaxErrorDetailLength ? value : value[..MaxErrorDetailLength] + "…";

    private OpenAiOptions Resolve(RuntimeSettings settings) => new()
    {
        ApiKey = string.IsNullOrWhiteSpace(settings.LlmApiKey) ? options.ApiKey : settings.LlmApiKey,
        Model = string.IsNullOrWhiteSpace(settings.LlmModel) ? options.Model : settings.LlmModel,
        BaseUrl = string.IsNullOrWhiteSpace(settings.LlmBaseUrl) ? options.BaseUrl : EnsureTrailingSlash(settings.LlmBaseUrl),
        DisplayName = string.IsNullOrWhiteSpace(settings.LlmDisplayName) ? options.DisplayName : settings.LlmDisplayName
    };

    private static string EnsureTrailingSlash(string value) => value.EndsWith('/') ? value : value + "/";

    private sealed record ChatCompletionResponse(
        [property: JsonPropertyName("model")] string? Model,
        [property: JsonPropertyName("choices")] List<Choice> Choices,
        [property: JsonPropertyName("usage")] Usage? Usage);

    private sealed record Choice([property: JsonPropertyName("message")] ChoiceMessage Message);

    private sealed record ChoiceMessage([property: JsonPropertyName("content")] string? Content);

    private sealed record Usage(
        [property: JsonPropertyName("prompt_tokens")] int PromptTokens,
        [property: JsonPropertyName("completion_tokens")] int CompletionTokens);
}
