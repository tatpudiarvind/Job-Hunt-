using System.ComponentModel.DataAnnotations;

namespace ArvindJobHunter.Contracts.Api;

/// <summary>Where an imported fact was found. Evidence only: it does not say the fact is true.</summary>
public sealed record FactProvenanceResponse(
    string DocumentName,
    string DocumentHash,
    string? Section,
    int? Paragraph,
    string? Excerpt,
    string Method,
    string? LlmProvider,
    string? LlmModel,
    DateTimeOffset ImportedAt,
    string? LlmPrompt = null);

/// <summary>A candidate fact as returned by the API. <c>NeedsReview</c> marks a document fact the user has not verified.</summary>
public sealed record CandidateFactResponse(
    Guid Id,
    string FactType,
    string Name,
    string Value,
    string SourceType,
    string SourceReference,
    bool IsVerified,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool NeedsReview,
    IReadOnlyList<FactProvenanceResponse> Provenance);

/// <summary>Two facts of one type whose names may say the same thing. A hint for the user; nothing has been merged.</summary>
public sealed record SimilarFactsResponse(Guid FirstId, Guid SecondId);

/// <summary>
/// What a resume would add to the profile. Nothing in it has been saved.
/// <c>LlmAskedWithoutResult</c> is true when the built-in rules read the resume because the AI provider gave no
/// usable answer: the resume text was then sent to that provider, or an attempt was made, before the rules took over.
/// </summary>
public sealed record ResumeImportPreviewResponse(
    Guid PreviewId,
    string DocumentName,
    string DocumentHash,
    string Method,
    string? LlmProvider,
    string? LlmModel,
    DateTimeOffset ExtractedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<ResumeImportProfileField> Profile,
    ResumeImportLinkedInUrl LinkedIn,
    IReadOnlyList<ResumeImportItem> Items,
    IReadOnlyList<ResumeImportUnsupportedItem> Unsupported,
    IReadOnlyList<CandidateFactResponse> ImportedEarlierNotInDocument,
    IReadOnlyList<string> Warnings,
    bool LlmAskedWithoutResult = false);

/// <summary>
/// One proposed fact, always in the resume's own words. Status is NEW (not on the profile), DUPLICATE (already there
/// with the same value) or CONFLICT (already there with a different value).
/// </summary>
public sealed record ResumeImportItem(
    string Id,
    string FactType,
    string Name,
    string Value,
    string Status,
    string? Section,
    int Paragraph,
    string Excerpt,
    Guid? ExistingFactId,
    string? ExistingValue,
    bool? ExistingIsVerified,
    string? ExistingSourceType,
    bool SourceAlreadyRecorded);

/// <summary>A profile field beside what the document says. Status is NONE, SAME, NEW or CONFLICT.</summary>
public sealed record ResumeImportProfileField(
    string Field,
    string? Current,
    string? Proposed,
    string Status,
    string? Section,
    int? Paragraph,
    string? Excerpt);

/// <summary>The LinkedIn URL written in the document beside the saved ones. Status is NONE, SAME, NEW or CONFLICT.</summary>
public sealed record ResumeImportLinkedInUrl(
    string? Detected,
    string? Manual,
    string? Stored,
    string Status,
    int? Paragraph,
    string? Excerpt);

/// <summary>Something the model returned that the resume does not say. It cannot be imported.</summary>
public sealed record ResumeImportUnsupportedItem(string FactType, string Text, string Reason);

/// <summary>
/// The user's choices. Only what is listed here is saved, and every saved fact stays unverified.
/// <c>EditedItems</c> holds the user's own wording for accepted facts; the evidence keeps the resume's text.
/// </summary>
public sealed record ConfirmResumeImportRequest(
    [property: Required] Guid PreviewId,
    IReadOnlyList<string>? AcceptedItemIds,
    IReadOnlyList<string>? ReplaceValueItemIds,
    IReadOnlyList<string>? AcceptedProfileFields,
    bool AcceptLinkedInUrl = false,
    IReadOnlyList<EditedResumeImportItem>? EditedItems = null);

/// <summary>A proposed fact in the user's words. Only an accepted fact can be reworded, and it is stored unverified.</summary>
public sealed record EditedResumeImportItem(
    [property: Required] string ItemId,
    [property: Required] string Name,
    [property: Required] string Value);

public sealed record ResumeImportResultResponse(
    IReadOnlyList<CandidateFactResponse> Created,
    IReadOnlyList<CandidateFactResponse> SourceAdded,
    IReadOnlyList<CandidateFactResponse> ValueReplaced,
    IReadOnlyList<string> UpdatedProfileFields,
    bool LinkedInUrlAccepted,
    IReadOnlyList<string> Skipped);
