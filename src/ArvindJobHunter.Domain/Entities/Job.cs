namespace ArvindJobHunter.Domain.Entities;

public sealed record Job(
    Guid Id,
    string Title,
    string Company,
    string Location,
    string Source,
    string? Url,
    string Description,
    JobStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    JobAnalysis? Analysis = null,
    JobMatch? Match = null,
    SponsorshipEvidence? Sponsorship = null,
    RecruiterContact? Recruiter = null,
    string? CountryCode = null,
    // Where the posting stands at its source, for a job that a search found: the name it has there, when the source
    // says it was published, when a search last found it listed, and when a search last read all of the board it
    // stands on. A job that was added by hand has none of these. When a job was first seen is CreatedAt.
    string? ExternalId = null,
    DateTimeOffset? PostedAt = null,
    DateTimeOffset? LastSeenAt = null,
    DateTimeOffset? LastCheckedAt = null,
    // Why the user dismissed the job, if the user said; it stands only while the job is dismissed.
    OutcomeReason? Dismissal = null,
    // The role family the title matched when a search found the job or the job was last analysed: the name of one of
    // the user's roles at that time. A job of an earlier version, and one whose title matched no role, has none.
    string? RoleFamily = null)
{
    public const string InvalidUrlMessage = "The address of a posting is a whole web address that begins with http:// or https://. Leave it empty when there is none.";

    public static Job Create(string title, string company, string location, string source, string? url, string description)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Job title is required.", nameof(title));
        if (string.IsNullOrWhiteSpace(company)) throw new ArgumentException("Company is required.", nameof(company));
        if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException("Description is required.", nameof(description));
        // The address is shown as a link, so nothing but a web address is stored as one. None at all is allowed.
        var address = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (address is not null && !JobUrl.IsWebAddress(address)) throw new ArgumentException(InvalidUrlMessage, nameof(url));
        var now = DateTimeOffset.UtcNow;
        return new Job(Guid.NewGuid(), title.Trim(), company.Trim(), location.Trim(), string.IsNullOrWhiteSpace(source) ? "MANUAL" : source.Trim(), address, description.Trim(), JobStatus.DISCOVERED, now, now,
            CountryCode: CountryProfiles.Detect(location));
    }

    /// <summary>
    /// The country used for resume conventions: the stored code, else what the location says, else a sentence of the
    /// description that says where the role is. A country that is only named somewhere in the description, such as
    /// the one the company has its head office in, is not taken for the country of the job.
    /// </summary>
    public string? ResolveCountryCode() => CountryCode ?? CountryProfiles.Detect(Location, Description);

    public Job WithCountry(string? countryCode) =>
        this with { CountryCode = CountryProfiles.Normalize(countryCode), UpdatedAt = DateTimeOffset.UtcNow };

    public Job WithAnalysis(JobAnalysis analysis) =>
        this with { Analysis = analysis, Status = JobStatus.ANALYZED, CountryCode = ResolveCountryCode(), UpdatedAt = DateTimeOffset.UtcNow };

    /// <summary>
    /// Stores the fit. The job is marked as qualified when the score reaches the threshold and rests on the skills
    /// the posting requires: a posting whose analysis names no required skill is not qualified by its title and its
    /// place alone.
    /// </summary>
    public Job WithMatch(JobMatch match, int qualificationThreshold) =>
        this with
        {
            Match = match,
            Status = match.Score >= qualificationThreshold && (match.Fit is null || match.Fit.RestsOnRequiredSkills()) ? JobStatus.QUALIFIED : Status,
            UpdatedAt = DateTimeOffset.UtcNow
        };

    /// <summary>Hides the job from the active list, with the reason the user gave, or none. Dismissing again replaces the reason.</summary>
    public Job Dismiss(OutcomeReason? reason = null) => this with { Status = JobStatus.DISMISSED, Dismissal = reason, UpdatedAt = DateTimeOffset.UtcNow };

    /// <summary>
    /// Whether the posting was gone from its source when the source was last read: a search listed it there before,
    /// and a later search that read all of that board did not. That is all it says. The role may be filled or the
    /// posting withdrawn; the job is marked, not hidden, and the posting is the place to check. Not known for a job
    /// that was added by hand, or whose board has not been read in full since the posting was last listed. A method,
    /// so that it is not written to the data file.
    /// </summary>
    public bool NoLongerListed() => LastSeenAt is { } seen && LastCheckedAt is { } read && read > seen;

    /// <summary>
    /// Records what a search found out about the posting at its source: that it is listed (<paramref name="seenAt"/>),
    /// that all of its board was read (<paramref name="checkedAt"/>), the name it has there and when it was
    /// published. A time never goes back, and what is known is not replaced by nothing. This is no change of the job
    /// itself: UpdatedAt stays. Returns the same job when nothing new was found out.
    /// </summary>
    public Job Sighted(DateTimeOffset? seenAt, DateTimeOffset? checkedAt, string? externalId = null, DateTimeOffset? postedAt = null)
    {
        static DateTimeOffset? Later(DateTimeOffset? known, DateTimeOffset? found) => found is { } time && (known is null || time > known) ? time : known;
        var seen = Later(LastSeenAt, seenAt);
        var read = Later(LastCheckedAt, checkedAt);
        var id = string.IsNullOrWhiteSpace(ExternalId) ? (string.IsNullOrWhiteSpace(externalId) ? ExternalId : externalId.Trim()) : ExternalId;
        var posted = postedAt ?? PostedAt;
        return seen == LastSeenAt && read == LastCheckedAt && id == ExternalId && posted == PostedAt
            ? this
            : this with { LastSeenAt = seen, LastCheckedAt = read, ExternalId = id, PostedAt = posted };
    }
}

public sealed record JobAnalysis(
    IReadOnlyList<string> RequiredSkills,
    IReadOnlyList<string> NiceToHaveSkills,
    string SeniorityLevel,
    string Summary,
    IReadOnlyList<string> Responsibilities,
    DateTimeOffset AnalyzedAt);

/// <summary>
/// How well a job fits. <c>MatchedSkills</c> are verified skills of the user, <c>MissingSkills</c> requirements of
/// the posting that none of them covers. <c>Fit</c> says how the score was worked out; a match stored by an earlier
/// version, whose score a model gave, has none.
/// </summary>
public sealed record JobMatch(
    int Score,
    IReadOnlyList<string> MatchedSkills,
    IReadOnlyList<string> MissingSkills,
    string Reason,
    DateTimeOffset MatchedAt,
    JobFitBreakdown? Fit = null);

/// <summary>The parts a fit score is made of. The keys are stored with a job and read by the pages.</summary>
public static class JobFitComponents
{
    public const string RequiredSkills = "REQUIRED_SKILLS";
    public const string PreferredSkills = "PREFERRED_SKILLS";
    public const string Role = "ROLE";
    public const string Location = "LOCATION";
    public const string WorkMode = "WORK_MODE";
    public const string Sponsorship = "SPONSORSHIP";
    public const string Freshness = "FRESHNESS";
}

/// <summary>
/// One part of a fit score: what it can earn, what it earned, and what that rests on. <c>Points</c> is null for a
/// part that could not be evaluated; such a part is left out of the total.
/// </summary>
public sealed record JobFitComponent(
    string Key,
    string Label,
    int Weight,
    int? Points,
    string Detail,
    IReadOnlyList<string> Matched,
    IReadOnlyList<string> Missing);

/// <summary>
/// How a fit score was worked out: by which version of the rules, from which parts, out of how many of the 100
/// points, and with which reservations.
/// </summary>
public sealed record JobFitBreakdown(
    int RulesVersion,
    IReadOnlyList<JobFitComponent> Components,
    int EvaluatedWeight,
    IReadOnlyList<string> Warnings)
{
    /// <summary>
    /// Whether the skills the posting requires were compared with the verified skills. A score that does not rest on
    /// them marks no job as qualified. A method, so that it is not written to the data file.
    /// </summary>
    public bool RestsOnRequiredSkills() =>
        (Components ?? []).Any(part => part.Key == JobFitComponents.RequiredSkills && part.Points is not null);
}
