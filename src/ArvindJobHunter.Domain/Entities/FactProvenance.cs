namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// Where an imported fact was found: the document, the place in it and the text itself. It records evidence only;
/// it never says whether the fact is true. That is the user's decision (<see cref="CandidateFact.IsVerified"/>).
/// </summary>
/// <param name="DocumentName">File name of the document the fact was read from.</param>
/// <param name="DocumentHash">SHA-256 of that file, in lower-case hexadecimal.</param>
/// <param name="Section">Heading the text stands under, when the document has one.</param>
/// <param name="Paragraph">Position of the paragraph in the document, counted from zero. For a PDF it is the text line.</param>
/// <param name="Excerpt">The source text, at most <see cref="MaxExcerptLength"/> characters.</param>
/// <param name="Method"><see cref="Heuristic"/> or <see cref="Llm"/>.</param>
/// <param name="LlmProvider">The provider that read the document, when a model was used.</param>
/// <param name="LlmModel">The model that read the document, when a model was used.</param>
/// <param name="ImportedAt">When the user confirmed the import.</param>
/// <param name="LlmPrompt">The prompt the model read the document with, and its version (resume-import@1); none for earlier imports.</param>
public sealed record FactProvenance(
    string DocumentName,
    string DocumentHash,
    string? Section,
    int? Paragraph,
    string? Excerpt,
    string Method,
    string? LlmProvider,
    string? LlmModel,
    DateTimeOffset ImportedAt,
    string? LlmPrompt = null)
{
    public const int MaxExcerptLength = 300;

    /// <summary>Found by the built-in rules; no model was involved.</summary>
    public const string Heuristic = "HEURISTIC";

    /// <summary>Returned by the configured LLM provider and then located in the document.</summary>
    public const string Llm = "LLM";

    private readonly string? excerpt = Cap(Excerpt);

    /// <summary>The source text, never longer than <see cref="MaxExcerptLength"/> characters whichever way the record is built.</summary>
    public string? Excerpt
    {
        get => excerpt;
        init => excerpt = Cap(value);
    }

    public static FactProvenance Create(
        string documentName,
        string documentHash,
        string? section,
        int? paragraph,
        string? excerpt,
        string method,
        string? llmProvider,
        string? llmModel,
        DateTimeOffset importedAt,
        string? llmPrompt = null)
    {
        if (string.IsNullOrWhiteSpace(documentName)) throw new ArgumentException("The source document name is required.", nameof(documentName));
        if (!IsSha256(documentHash)) throw new ArgumentException("The document hash must be a SHA-256 value in hexadecimal.", nameof(documentHash));
        if (method is not (Heuristic or Llm)) throw new ArgumentException($"Unknown extraction method '{method}'.", nameof(method));
        if (paragraph is < 0) throw new ArgumentOutOfRangeException(nameof(paragraph), "A paragraph position cannot be negative.");

        var byModel = method == Llm;
        if (byModel && string.IsNullOrWhiteSpace(llmProvider)) throw new ArgumentException("The LLM provider is required for a fact extracted by a model.", nameof(llmProvider));

        return new FactProvenance(
            documentName.Trim(),
            documentHash.Trim().ToLowerInvariant(),
            Clean(section),
            paragraph,
            excerpt,
            method,
            byModel ? Clean(llmProvider) : null,
            byModel ? Clean(llmModel) : null,
            importedAt,
            byModel ? Clean(llmPrompt) : null);
    }

    public static bool IsSha256(string? value) =>
        value is not null && value.Trim() is { Length: 64 } hex && hex.All(Uri.IsHexDigit);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Cap(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length <= MaxExcerptLength ? text : text[..(MaxExcerptLength - 1)].TrimEnd() + "…";
    }
}
