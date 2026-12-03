namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// A review of the LinkedIn profile text the user supplied: a score of each section by fixed rules, and suggestions.
/// The application never reads LinkedIn and never changes it; the user copies what they choose. A suggestion that
/// states something rests on verified facts; one that no verified fact supports is a question to the user.
/// </summary>
public sealed record ProfileReview(
    Guid Id,
    DateTimeOffset CreatedAt,
    string Origin,
    string? OriginReference,
    LinkedInProfileText Profile,
    IReadOnlyList<string> TargetRoles,
    IReadOnlyList<SectionScore> Scores,
    IReadOnlyList<ProfileSuggestion> Suggestions,
    IReadOnlyList<string> Notes,
    int RulesVersion,
    string? LlmProvider = null,
    string? LlmModel = null,
    // The prompt the AI provider drafted with, and its version (linkedin-suggestions@1); none when no model drafted.
    string? LlmPrompt = null)
{
    /// <summary>The user pasted the sections.</summary>
    public const string Pasted = "PASTED";

    /// <summary>The sections were read from LinkedIn's data export, which the user downloaded and uploaded.</summary>
    public const string LinkedInExport = "LINKEDIN_EXPORT";

    /// <summary>The score of all sections together, out of 100. Sections that could not be scored do not count.</summary>
    public int OverallScore()
    {
        var scores = Scores ?? [];
        var max = scores.Sum(score => score.MaxPoints);
        return max == 0 ? 0 : (int)Math.Round(scores.Sum(score => score.Points) * 100.0 / max);
    }

    /// <summary>
    /// Records what the user did with a suggestion. Only a statement can be accepted, because a question asks for a
    /// fact first. Undecided (<see cref="ProfileSuggestion.Proposed"/>) takes a decision back.
    /// </summary>
    public ProfileReview Decide(string suggestionId, string status, DateTimeOffset at)
    {
        var suggestion = Suggestions.FirstOrDefault(candidate => candidate.Id == suggestionId)
            ?? throw new KeyNotFoundException($"The review has no suggestion {suggestionId}.");
        if (status is not (ProfileSuggestion.Proposed or ProfileSuggestion.Accepted or ProfileSuggestion.Dismissed))
            throw new ArgumentException($"Unknown decision '{status}'. Use ACCEPTED, DISMISSED or PROPOSED.", nameof(status));
        if (status == ProfileSuggestion.Accepted && suggestion.Kind != ProfileSuggestion.Statement)
            throw new InvalidOperationException("A question cannot be accepted. Add the fact on the Profile page and verify it, then review again.");
        var decided = suggestion with { Status = status, DecidedAt = status == ProfileSuggestion.Proposed ? null : at };
        return this with { Suggestions = Suggestions.Select(candidate => candidate.Id == suggestionId ? decided : candidate).ToList() };
    }
}

/// <summary>The LinkedIn sections as the user supplied them. Skills are names; the other sections are text.</summary>
public sealed record LinkedInProfileText(string? Headline, string? About, string? Experience, IReadOnlyList<string> Skills, string? Featured)
{
    /// <summary>LinkedIn's own limits on the length of the headline and of the About section.</summary>
    public const int MaxHeadlineLength = 220;
    public const int MaxAboutLength = 2600;

    /// <summary>What the application accepts for the other sections and for the number of skills.</summary>
    public const int MaxExperienceLength = 20000;
    public const int MaxFeaturedLength = 4000;
    public const int MaxSkills = 100;
    public const int MaxSkillLength = 80;

    public bool IsEmpty() =>
        string.IsNullOrWhiteSpace(Headline) && string.IsNullOrWhiteSpace(About) && string.IsNullOrWhiteSpace(Experience)
        && (Skills ?? []).Count == 0 && string.IsNullOrWhiteSpace(Featured);
}

/// <summary>
/// The points of one section by the fixed rules, out of <see cref="MaxPoints"/>, with a sentence for each rule it did
/// not meet. A rule that cannot be applied (nothing to compare with) does not count towards the maximum.
/// </summary>
public sealed record SectionScore(string Section, int Points, int MaxPoints, IReadOnlyList<string> Findings);

/// <summary>
/// One suggestion: the section's text as it is (<see cref="Existing"/>), the suggested text, and what supports it.
/// A <see cref="Statement"/> names the verified facts it rests on. A <see cref="Question"/> asks the user about
/// something that no verified fact supports; it is never presented as a claim and cannot be accepted.
/// </summary>
public sealed record ProfileSuggestion(
    string Id,
    string Section,
    string Kind,
    string? Existing,
    string Suggested,
    IReadOnlyList<Guid> SupportingFactIds,
    IReadOnlyList<string> SupportingText,
    string Reason,
    string DraftedBy,
    string Status,
    DateTimeOffset? DecidedAt = null)
{
    public const string Statement = "STATEMENT";
    public const string Question = "QUESTION";

    public const string Rules = "RULES";
    public const string Llm = "LLM";

    public const string Proposed = "PROPOSED";
    public const string Accepted = "ACCEPTED";
    public const string Dismissed = "DISMISSED";

    public const string Headline = "HEADLINE";
    public const string About = "ABOUT";
    public const string Experience = "EXPERIENCE";
    public const string Skills = "SKILLS";
    public const string Featured = "FEATURED";

    public static readonly IReadOnlyList<string> Sections = [Headline, About, Experience, Skills, Featured];
}
