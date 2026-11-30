namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// An estimate of how much of a posting's wording a resume covers, with checks of the resume's structure. It is worked
/// out by fixed rules (<see cref="RulesVersion"/>) from the skills the job's analysis read in the posting, and it says
/// nothing about how any employer's system reads or ranks resumes: it is shown as an estimate wherever it is shown.
/// </summary>
/// <param name="Source">MASTER for the master resume as it is, TAILORED for a version with its accepted changes applied.</param>
/// <param name="Score">Required terms count for 75%, preferred ones for 25%; the one share alone when the posting names only one kind; null when it names none.</param>
public sealed record AtsEstimate(
    string RulesVersion,
    string Source,
    Guid? ResumeVersionId,
    string ResumeFile,
    AtsCoverage Required,
    AtsCoverage Preferred,
    int? Score,
    IReadOnlyList<AtsTerm> Terms,
    IReadOnlyList<AtsCheck> Checks,
    DateTimeOffset EstimatedAt)
{
    public const string Master = "MASTER";
    public const string Tailored = "TAILORED";

    /// <summary>What the estimate is, in words, for every place that shows it.</summary>
    public string Disclaimer =>
        "An estimate by fixed rules of how much of the posting's wording your resume covers. It is not how any employer's system reads or ranks resumes.";
}

/// <summary>How many terms of one kind the resume has, of how many the posting names.</summary>
public sealed record AtsCoverage(int Found, int Total)
{
    public int? Percent => Total == 0 ? null : (int)Math.Round(100.0 * Found / Total, MidpointRounding.AwayFromZero);
}

/// <param name="Importance">REQUIRED or PREFERRED, as the analysis read the posting.</param>
/// <param name="FoundAs">The forms the resume writes it in ("CI CD" for "CI/CD").</param>
/// <param name="Sections">The headings it stands under.</param>
/// <param name="Occurrences">How often the resume has it. It counts once for the estimate however often it stands.</param>
/// <param name="Repeated">Whether it stands so often that repeating it is worth a look; repeating raises nothing.</param>
/// <param name="Evidence">The verified facts that state it.</param>
/// <param name="Advice">For a missing term: whether a verified fact states it, or "do not add unless true".</param>
public sealed record AtsTerm(
    string Term,
    string Importance,
    bool Found,
    IReadOnlyList<string> FoundAs,
    IReadOnlyList<string> Sections,
    int Occurrences,
    bool Repeated,
    IReadOnlyList<string> Evidence,
    string? Advice)
{
    public const string RequiredImportance = "REQUIRED";
    public const string PreferredImportance = "PREFERRED";
}

/// <param name="Outcome">OK, WARN, or INFO for what was not checked or is worth knowing.</param>
/// <param name="RestsOn">What the check reads and compares with.</param>
public sealed record AtsCheck(string Key, string Label, string Outcome, string Detail, string RestsOn)
{
    public const string Ok = "OK";
    public const string Warn = "WARN";
    public const string Info = "INFO";
}
