using System.Security.Cryptography;
using System.Text;

namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// What to prepare for the interviews of a job: questions the posting may lead to, each with an outline of an answer
/// made only of the user's verified facts, or marked as a gap; the user's notes on them; and the interviews the user
/// has. The job's id is the plan's key.
/// </summary>
/// <param name="RulesVersion">The version of the rules the questions were built by; 0 while none were built.</param>
/// <param name="BuiltAt">When the questions were last built; null while none were.</param>
/// <param name="WordedBy">The AI provider that worded outlines at the last build, if any.</param>
/// <param name="BuildNotes">What the last build has to say, such as why the AI provider was not asked.</param>
public sealed record InterviewPlan(
    Guid JobId,
    int RulesVersion,
    IReadOnlyList<InterviewQuestion> Questions,
    IReadOnlyList<ScheduledInterview> Interviews,
    DateTimeOffset? BuiltAt,
    DateTimeOffset UpdatedAt,
    string? WordedBy = null,
    string? WordedByModel = null,
    IReadOnlyList<string>? BuildNotes = null,
    // The prompt the outlines were worded with, and its version (interview-outlines@1); none when no model worded them.
    string? WordedWithPrompt = null)
{
    public const int MaxNotesLength = 2000;

    public static InterviewPlan Empty(Guid jobId, DateTimeOffset now) => new(jobId, 0, [], [], null, now);

    /// <summary>
    /// The questions of a new build, with the user's notes kept: a question that is built again keeps its notes, and
    /// one that is no longer built but has notes stays, marked as no longer in the posting.
    /// </summary>
    public InterviewPlan Rebuilt(int rulesVersion, IReadOnlyList<InterviewQuestion> questions, string? wordedBy, string? wordedByModel, IReadOnlyList<string> notes, DateTimeOffset now,
        string? wordedWithPrompt = null)
    {
        var earlier = Questions.ToDictionary(question => question.Id, StringComparer.Ordinal);
        var built = questions.Select(question => earlier.TryGetValue(question.Id, out var before) ? question with { UserNotes = before.UserNotes } : question).ToList();
        var kept = Questions.Where(question => question.UserNotes is not null && built.All(other => other.Id != question.Id))
            .Select(question => question with { NoLongerInPosting = true });
        return this with
        {
            RulesVersion = rulesVersion, Questions = [.. built, .. kept], BuiltAt = now, UpdatedAt = now,
            WordedBy = wordedBy, WordedByModel = wordedByModel, BuildNotes = notes, WordedWithPrompt = wordedWithPrompt
        };
    }

    /// <summary>
    /// The plan with only the outline points whose facts are all verified now and still say what they said when the
    /// point was made; a question left without any is a gap. <paramref name="trusted"/> maps each verified fact to
    /// <see cref="OutlinePoint.VersionOf"/>.
    /// </summary>
    public InterviewPlan OnlyCiting(IReadOnlyDictionary<Guid, string> trusted) => this with
    {
        Questions = Questions.Select(question => question with { Outline = question.Outline.Where(point => point.RestsOn(trusted)).ToList() }).ToList()
    };

    /// <exception cref="KeyNotFoundException">No question has this id.</exception>
    /// <exception cref="ArgumentException">The notes are too long.</exception>
    public InterviewPlan WithNotes(string questionId, string? notes, DateTimeOffset now)
    {
        var text = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (text?.Length > MaxNotesLength) throw new ArgumentException($"Keep the notes to {MaxNotesLength:N0} characters; they have {text.Length:N0}.", nameof(notes));
        if (Questions.All(question => question.Id != questionId)) throw new KeyNotFoundException($"The plan has no question {questionId}.");
        return this with { Questions = Questions.Select(question => question.Id == questionId ? question with { UserNotes = text } : question).ToList(), UpdatedAt = now };
    }

    public InterviewPlan WithInterview(ScheduledInterview interview, DateTimeOffset now) =>
        this with { Interviews = [.. Interviews.Where(existing => existing.Id != interview.Id), interview], UpdatedAt = now };

    public InterviewPlan WithoutInterview(Guid interviewId, DateTimeOffset now) =>
        this with { Interviews = Interviews.Where(existing => existing.Id != interviewId).ToList(), UpdatedAt = now };
}

/// <param name="Id">Stable from one build to the next: made of the kind and of what in the posting the question rests on.</param>
/// <param name="Kind"><see cref="Skill"/>, <see cref="Responsibility"/> or <see cref="Seniority"/>.</param>
/// <param name="RestsOn">What in the posting the question comes from: a required skill, a responsibility or the seniority.</param>
/// <param name="Outline">Points of an answer, each made of the verified facts it cites. Empty for a gap: nothing is suggested.</param>
/// <param name="NoLongerInPosting">Kept for the user's notes, although the posting no longer leads to it.</param>
public sealed record InterviewQuestion(
    string Id,
    string Kind,
    string Text,
    string RestsOn,
    IReadOnlyList<OutlinePoint> Outline,
    string? UserNotes = null,
    bool NoLongerInPosting = false)
{
    public const string Skill = "SKILL";
    public const string Responsibility = "RESPONSIBILITY";
    public const string Seniority = "SENIORITY";

    public bool IsGap => Outline.Count == 0;

    public static string IdFor(string kind, string restsOn)
    {
        var key = $"{kind}|{string.Join(' ', restsOn.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant()}";
        return "q-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..12];
    }
}

/// <param name="Text">The point: the fact's own words, or the AI provider's wording of the facts it cites.</param>
/// <param name="FactIds">The verified facts the point is made of.</param>
/// <param name="Source"><see cref="Rules"/> or <see cref="Ai"/>.</param>
/// <param name="FactVersions">
/// What each cited fact said when the point was made (<see cref="VersionOf"/>), in the order of <paramref name="FactIds"/>.
/// A fact reworded since supports the point no longer, also once it is verified again.
/// </param>
public sealed record OutlinePoint(string Text, IReadOnlyList<Guid> FactIds, string Source, IReadOnlyList<string>? FactVersions = null)
{
    public const string Rules = "RULES";
    public const string Ai = "AI";

    /// <summary>A short fingerprint of what a fact says: its type, its name and its value.</summary>
    public static string VersionOf(CandidateFact fact) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{fact.FactType}\n{fact.Name}\n{fact.Value}")))[..16];

    /// <summary>Whether every fact the point cites is among <paramref name="trusted"/> and says what it said when the point was made.</summary>
    public bool RestsOn(IReadOnlyDictionary<Guid, string> trusted) =>
        FactIds.Count > 0 && FactVersions is { } versions && versions.Count == FactIds.Count
        && FactIds.Select((id, index) => trusted.TryGetValue(id, out var now) && now == versions[index]).All(same => same);
}

/// <summary>An interview the user has for the job, as the user enters it.</summary>
public sealed record ScheduledInterview(Guid Id, string Kind, DateTimeOffset? At, string? Notes, DateTimeOffset CreatedAt)
{
    public static readonly IReadOnlyList<string> Kinds = ["SCREENING", "TECHNICAL", "HR", "ONSITE", "OTHER"];
    public const int MaxNotesLength = 1000;

    /// <exception cref="ArgumentException">The kind is not one of <see cref="Kinds"/>, or the notes are too long.</exception>
    public static ScheduledInterview Entered(Guid id, string? kind, DateTimeOffset? at, string? notes, DateTimeOffset createdAt)
    {
        var code = string.IsNullOrWhiteSpace(kind) ? "OTHER" : kind.Trim().ToUpperInvariant();
        if (!Kinds.Contains(code)) throw new ArgumentException($"The kind of interview is one of {string.Join(", ", Kinds)}.", nameof(kind));
        var text = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (text?.Length > MaxNotesLength) throw new ArgumentException($"Keep the notes to {MaxNotesLength:N0} characters; they have {text.Length:N0}.", nameof(notes));
        return new ScheduledInterview(id, code, at, text, createdAt);
    }
}
