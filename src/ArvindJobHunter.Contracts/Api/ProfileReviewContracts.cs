using System.ComponentModel.DataAnnotations;

namespace ArvindJobHunter.Contracts.Api;

/// <summary>
/// The LinkedIn sections to review, as the user pasted them or checked them after loading LinkedIn's export. Skills
/// are one per line or separated by commas. <c>DraftWithAi</c> sends the sections, the verified facts and the target
/// roles to the configured AI provider; without it nothing leaves the computer.
/// </summary>
public sealed record LinkedInReviewRequest(
    string? Headline,
    string? About,
    string? Experience,
    string? Skills,
    string? Featured,
    IReadOnlyList<string>? TargetRoles,
    bool DraftWithAi = false,
    string? ExportFileName = null);

/// <summary>What was read from LinkedIn's export, for the user to check before the review. Nothing was stored.</summary>
public sealed record LinkedInExportResponse(
    string FileName,
    string? Headline,
    string? About,
    string? Experience,
    string? Skills,
    string? Featured,
    IReadOnlyList<string> Notes);

public sealed record LinkedInSectionsResponse(string? Headline, string? About, string? Experience, IReadOnlyList<string> Skills, string? Featured);

public sealed record SectionScoreResponse(string Section, int Points, int MaxPoints, IReadOnlyList<string> Findings);

/// <summary>A verified fact a suggestion rests on, as it is now: its name, or null when it was deleted, and whether it is still verified.</summary>
public sealed record SupportingFactResponse(Guid Id, string? Name, bool StillVerified);

/// <summary>
/// <c>Kind</c> is STATEMENT (rests on the verified facts listed) or QUESTION (nothing verified supports it; never a
/// claim). <c>Status</c> is PROPOSED, ACCEPTED (the user used it) or DISMISSED. <c>DraftedBy</c> is RULES or LLM.
/// </summary>
public sealed record ProfileSuggestionResponse(
    string Id,
    string Section,
    string Kind,
    string? Existing,
    string Suggested,
    IReadOnlyList<SupportingFactResponse> SupportingFacts,
    IReadOnlyList<string> SupportingText,
    string Reason,
    string DraftedBy,
    string Status,
    DateTimeOffset? DecidedAt);

public sealed record ProfileReviewResponse(
    Guid Id,
    DateTimeOffset CreatedAt,
    string Origin,
    string? OriginReference,
    int OverallScore,
    LinkedInSectionsResponse Profile,
    IReadOnlyList<string> TargetRoles,
    IReadOnlyList<SectionScoreResponse> Scores,
    IReadOnlyList<ProfileSuggestionResponse> Suggestions,
    IReadOnlyList<string> Notes,
    int RulesVersion,
    string? LlmProvider,
    string? LlmModel);

public sealed record ProfileReviewSummaryResponse(Guid Id, DateTimeOffset CreatedAt, string Origin, int OverallScore, int Suggestions, int Accepted);

/// <summary>ACCEPTED (the user used the suggestion), DISMISSED, or PROPOSED to take a decision back.</summary>
public sealed record ProfileSuggestionDecisionRequest([property: Required] string Status);
