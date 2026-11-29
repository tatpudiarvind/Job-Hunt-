using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Abstractions;

/// <summary>
/// What one search looks for. <c>PreferredRoles</c> holds the name and the aliases of every role family, and
/// <c>TargetRegions</c> the countries searched: the user's own, or the starting values while none is saved.
/// </summary>
public sealed record JobDiscoveryRequest(
    string? CurrentRole,
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Preferences,
    IReadOnlyList<string> PreferredRoles,
    IReadOnlyList<string> TargetRegions,
    IReadOnlyList<string> WorkModes,
    string? LinkedInProfileUrl,
    SponsorshipFilterMode SponsorshipMode,
    int MaxResults,
    IReadOnlyList<string> PriorityRegions,
    int MinimumSkillCoveragePercent,
    bool IncludeRemoteWithoutArea = true,
    IReadOnlyList<string>? LocationKeywords = null);

public sealed record DiscoveredJobPosting(
    string ExternalId,
    string Title,
    string Company,
    string Location,
    string Source,
    string Url,
    string Description,
    IReadOnlyList<string> Tags,
    DateTimeOffset? PostedAt = null);

public sealed record RankedDiscoveredJob(
    DiscoveredJobPosting Posting,
    int Score,
    IReadOnlyList<string> MatchedSkills,
    IReadOnlyList<string> Reasons);

/// <summary>
/// A posting that was in scope and was not imported, because too few of the skills it names are verified skills.
/// It is shown so that the user can look at it; it is not stored. <c>SkillCoveragePercent</c> is null when the
/// posting names too few skills the application knows for a share to be worked out.
/// </summary>
public sealed record BorderlinePosting(string Title, string Company, string Location, string Source, string Url, int? SkillCoveragePercent);

public sealed record JobDiscoveryResult(
    IReadOnlyList<Job> Jobs,
    int Imported,
    int Updated,
    int Skipped,
    IReadOnlyList<string> Sources,
    IReadOnlyList<string> Notes,
    SponsorshipFilterMode SponsorshipMode = SponsorshipFilterMode.RELAXED)
{
    /// <summary>The share of a posting's skills that had to be verified skills in this run.</summary>
    public int MinimumSkillCoveragePercent { get; init; }

    /// <summary>How many postings in scope were below that share.</summary>
    public int BelowSkillThreshold { get; init; }

    /// <summary>The closest of them, best first. At most <see cref="MaxBorderline"/>.</summary>
    public IReadOnlyList<BorderlinePosting> Borderline { get; init; } = [];

    public const int MaxBorderline = 10;
}

public interface IJobDiscoverySource
{
    string Name { get; }
    Task<IReadOnlyList<DiscoveredJobPosting>> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken);
}

public sealed record SkillDemand(string Skill, int Postings, int PercentOfPostings, bool OnResume);

public sealed record CountrySkillDemand(string Country, int Postings, IReadOnlyList<SkillDemand> TopSkills);

/// <summary>
/// The skills that the stored postings in scope ask for. A posting is in scope when it is in a target country and
/// the user's sponsorship setting lets it through.
/// </summary>
public sealed record SkillDemandReport(
    int Postings,
    int PostingsMatchingResume,
    IReadOnlyList<string> ResumeSkills,
    IReadOnlyList<SkillDemand> Skills,
    IReadOnlyList<CountrySkillDemand> Countries,
    SponsorshipFilterMode SponsorshipMode = SponsorshipFilterMode.RELAXED)
{
    /// <summary>The share of a posting's skills that must be verified skills for it to count as matching the resume.</summary>
    public int MinimumSkillCoveragePercent { get; init; }
}
