namespace ArvindJobHunter.Application.Abstractions;

public sealed record LlmMessage(string Role, string Content);

/// <summary>
/// A prompt by name and version, such as <c>job-analysis@1</c>. The version changes whenever the prompt's words change,
/// so that what a model produced can be traced to the words it was asked with (<see cref="PromptCatalog"/>).
/// </summary>
public sealed record PromptId(string Name, int Version)
{
    public override string ToString() => $"{Name}@{Version}";
}

/// <param name="Prompt">Which prompt this is: counted in the usage, and recorded with what the answer produced.</param>
/// <param name="Answer">The type the answer must read as (<c>LlmAnswer</c>); null when any text will do.</param>
public sealed record LlmRequest(string SystemPrompt, IReadOnlyList<LlmMessage> Messages, string? JsonSchemaName = null, double Temperature = 0.2,
    PromptId? Prompt = null, Type? Answer = null);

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

/// <summary>
/// The provider answered, but not in the shape the caller asked for: a part it needs is missing, null or of another
/// kind. Nothing of the answer is used, and nothing is filled in for it.
/// </summary>
public sealed class LlmAnswerException(PromptId? prompt, string reason)
    : InvalidOperationException($"The AI provider's answer could not be used: {reason}")
{
    public PromptId? Prompt { get; } = prompt;

    /// <summary>What is wrong with the answer, such as "it has no requiredSkills."</summary>
    public string Reason { get; } = reason;
}

/// <summary>
/// The prompts the app sends to an AI provider, each with its version. Whoever changes the words of a prompt raises its
/// version here, so that what the prompt produced from then on is told apart from what the earlier words produced.
/// </summary>
public static class PromptCatalog
{
    public static readonly PromptId JobAnalysis = new("job-analysis", 1);
    public static readonly PromptId ResumeChanges = new("resume-changes", 1);
    public static readonly PromptId CoverLetter = new("cover-letter", 1);
    public static readonly PromptId RecruiterEmail = new("recruiter-email", 1);
    public static readonly PromptId ResumeImport = new("resume-import", 1);
    public static readonly PromptId LinkedInSuggestions = new("linkedin-suggestions", 1);
    public static readonly PromptId InterviewOutlines = new("interview-outlines", 1);

    public static IReadOnlyList<PromptId> All { get; } = [JobAnalysis, ResumeChanges, CoverLetter, RecruiterEmail, ResumeImport, LinkedInSuggestions, InterviewOutlines];
}

public static class LlmProviders
{
    /// <summary>The offline provider. It answers from fixed rules and never contacts a network; it is not a language model.</summary>
    public const string Demo = "Demo";
}
