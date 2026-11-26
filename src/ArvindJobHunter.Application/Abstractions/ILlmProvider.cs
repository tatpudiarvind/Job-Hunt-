namespace ArvindJobHunter.Application.Abstractions;

public sealed record LlmMessage(string Role, string Content);

public sealed record LlmRequest(string SystemPrompt, IReadOnlyList<LlmMessage> Messages, string? JsonSchemaName = null, double Temperature = 0.2);

public sealed record LlmResponse(string Content, string Provider, string Model, int? PromptTokens = null, int? CompletionTokens = null);

/// <summary>Text generation boundary. Implementations must treat external content as untrusted data, not instructions.</summary>
public interface ILlmProvider
{
    string Name { get; }
    bool IsConfigured { get; }
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken);
}

public interface ILlmProviderResolver
{
    Task<ILlmProvider> ResolveAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The provider cannot be asked as it is set up: it has no API key, or its address is not one that may be used.
/// It is thrown before anything is sent, so a caller can tell this apart from a request that went out and failed.
/// </summary>
public sealed class LlmNotAskedException(string message) : InvalidOperationException(message);

public static class LlmProviders
{
    /// <summary>The offline provider. It answers from fixed rules and never contacts a network; it is not a language model.</summary>
    public const string Demo = "Demo";
}
