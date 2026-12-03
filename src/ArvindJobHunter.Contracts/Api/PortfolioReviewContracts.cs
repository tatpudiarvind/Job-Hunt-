namespace ArvindJobHunter.Contracts.Api;

/// <summary>A GitHub account, repositories (owner/name or their github.com address), or both. Only public data is read.</summary>
public sealed record PortfolioReviewRequest(string? Username, IReadOnlyList<string>? Repositories);

public sealed record RepositoryCheckResponse(string Key, string Label, bool? Passed, string? Evidence);

public sealed record LanguageShareResponse(string Language, int Percent);

public sealed record RepositoryReviewResponse(
    string FullName,
    string Url,
    string? DefaultBranch,
    string? Description,
    string? Homepage,
    IReadOnlyList<string> Topics,
    bool IsFork,
    bool IsArchived,
    DateTimeOffset? PushedAt,
    IReadOnlyList<LanguageShareResponse> Languages,
    IReadOnlyList<RepositoryCheckResponse> Checks,
    int Score,
    IReadOnlyList<string> Gaps);

public sealed record SkillEvidenceResponse(string Repository, string Url, string What, string? Path);

/// <summary><c>Status</c> is PROPOSED, ADDED (an unverified fact now), VERIFIED or ON_PROFILE (already a fact).</summary>
public sealed record SkillProposalResponse(string Id, string Name, IReadOnlyList<SkillEvidenceResponse> Evidence, string Status, Guid? FactId);

public sealed record PortfolioReviewResponse(
    Guid Id,
    DateTimeOffset CreatedAt,
    string? Username,
    IReadOnlyList<RepositoryReviewResponse> Repositories,
    IReadOnlyList<SkillProposalResponse> Skills,
    IReadOnlyList<string> PinOrder,
    IReadOnlyList<string> Notes,
    int RulesVersion);

public sealed record PortfolioReviewSummaryResponse(Guid Id, DateTimeOffset CreatedAt, string? Username, int Repositories, int SkillsProposed);
