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

    /// <summary>How each source answered, in the order the sources are registered. <c>Sources</c> names those that gave postings.</summary>
    public IReadOnlyList<JobSourceStatus> SourceStatuses { get; init; } = [];

    public const int MaxBorderline = 10;
}

/// <summary>What became of asking a source for postings.</summary>
public enum JobSourceState
{
    /// <summary>Everything that was asked answered.</summary>
    OK,

    /// <summary>Some of what was asked answered. The postings of the rest are missing.</summary>
    PARTIAL,

    /// <summary>Nothing that was asked answered.</summary>
    FAILED,

    /// <summary>The source was not asked: the user switched it off, or it has nothing to ask.</summary>
    DISABLED
}

/// <summary>A board, an account or a page that gave no postings, and why, in words that can be shown: "Board contoso" "was not found (404)".</summary>
public sealed record JobSourceProblem(string Where, string Reason)
{
    public override string ToString() => $"{Where} {Reason}";
}

/// <summary>
/// Everything one board of a source lists, by the names the postings have there, when the board was read to its end.
/// A posting of that board that is not among them is no longer listed. <c>Scope</c> is the beginning of the names
/// of the board's postings ("contoso" for "contoso/4012345"); it is empty for a source that is one board.
/// </summary>
public sealed record JobSourceListing(string Scope, IReadOnlySet<string> ExternalIds)
{
    /// <summary>Whether a posting with that name stands on this board, listed or not.</summary>
    public bool Covers(string? externalId) =>
        !string.IsNullOrEmpty(externalId) && (Scope.Length == 0 || externalId.StartsWith($"{Scope}/", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// What a source found: the postings worth reading further, and how complete that is. <c>Asked</c> counts the boards,
/// accounts or pages that were asked and <c>Answered</c> those that answered. <c>PostingsRead</c> counts every posting
/// they listed, before the ones that are not worth reading further were left out.
/// </summary>
public sealed record JobSourceResult(
    IReadOnlyList<DiscoveredJobPosting> Postings,
    IReadOnlyList<JobSourceProblem> Problems,
    int Asked,
    int Answered,
    int PostingsRead)
{
    /// <summary>Complete only when everything answered and nothing went wrong. A source with nothing to ask is not asked.</summary>
    public JobSourceState State =>
        Asked <= 0 ? JobSourceState.DISABLED
        : Answered >= Asked && Problems.Count == 0 ? JobSourceState.OK
        : Answered <= 0 ? JobSourceState.FAILED
        : JobSourceState.PARTIAL;

    /// <summary>
    /// The boards that were read to their end, each with every posting it lists, also those that were not worth
    /// reading further. A board that failed, or of which only the first pages were read, is not among them: of its
    /// postings it is not known whether they are still listed.
    /// </summary>
    public IReadOnlyList<JobSourceListing> Listings { get; init; } = [];

    /// <summary>The complete answer of a source that is asked in one go.</summary>
    public static JobSourceResult Complete(IReadOnlyList<DiscoveredJobPosting> postings) => new(postings, [], 1, 1, postings.Count);
}

/// <summary>
/// How one source answered in a discovery run, for the user to see. <c>Problems</c> holds the first
/// <see cref="MaxProblemsShown"/> of <c>ProblemCount</c>. <c>ReadAt</c> is when the source was read; for an answer
/// from memory (<c>FromMemory</c>) that is earlier than the run.
/// </summary>
public sealed record JobSourceStatus(
    string Source,
    JobSourceState Status,
    int Asked,
    int Answered,
    int PostingsRead,
    int PostingsKept,
    IReadOnlyList<string> Problems,
    long ElapsedMilliseconds)
{
    public const int MaxProblemsShown = 10;

    public int ProblemCount { get; init; }
    public DateTimeOffset? ReadAt { get; init; }
    public bool FromMemory { get; init; }
}

/// <summary>
/// A place postings are read from. A source says how complete its answer is and never throws for a board that is
/// gone or an answer it cannot read; it throws only when the caller cancels.
/// </summary>
public interface IJobDiscoverySource
{
    string Name { get; }
    Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken);
}

/// <summary>Which skills the stored postings in scope ask for. <c>JobDiscoveryService</c> answers it.</summary>
public interface ISkillDemandSource
{
    /// <param name="from">When set, only jobs found from then on.</param>
    /// <param name="to">When set, only jobs found before then.</param>
    Task<SkillDemandReport> SkillDemandAsync(CancellationToken cancellationToken, DateTimeOffset? from = null, DateTimeOffset? to = null);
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
