namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// What a posting says about visa sponsorship. It describes the posting and never the reader: no status says that
/// the candidate is eligible for a visa.
/// </summary>
public enum SponsorshipStatus
{
    /// <summary>The posting touches on visas or sponsorship, but does not say whether sponsorship is offered.</summary>
    UNKNOWN,

    /// <summary>Written by versions before the sentence classifier, for a matched keyword. Never written now.</summary>
    MENTIONED,

    /// <summary>Written by versions before the sentence classifier, for a matched refusal. Never written now.</summary>
    EXCLUDED,

    EXPLICITLY_AVAILABLE,
    POSSIBLE_OR_CONSIDERED,
    EXPLICITLY_NOT_AVAILABLE,

    /// <summary>The posting says nothing about visas or sponsorship.</summary>
    NOT_MENTIONED
}

/// <summary>How the user wants sponsorship to count when jobs are discovered and listed.</summary>
public enum SponsorshipFilterMode
{
    /// <summary>Everything except a posting that says sponsorship is not available. The default.</summary>
    RELAXED,

    /// <summary>Only postings that say sponsorship is available.</summary>
    STRICT,

    /// <summary>Sponsorship is not considered.</summary>
    OFF
}

public static class SponsorshipRules
{
    /// <summary>The statuses the classifier writes and the user can choose. The two earlier names are not among them.</summary>
    public static bool IsCurrent(this SponsorshipStatus status) =>
        status is not (SponsorshipStatus.MENTIONED or SponsorshipStatus.EXCLUDED);

    public static bool Accepts(this SponsorshipFilterMode mode, SponsorshipStatus status) => mode switch
    {
        SponsorshipFilterMode.STRICT => status == SponsorshipStatus.EXPLICITLY_AVAILABLE,
        SponsorshipFilterMode.RELAXED => status is not (SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE or SponsorshipStatus.EXCLUDED),
        _ => true
    };
}

/// <summary>The user's own reading of a posting. It replaces the status and is kept when the posting is read again.</summary>
public sealed record SponsorshipCorrection(
    SponsorshipStatus ReadFromPosting,
    Guid CorrectedBy,
    DateTimeOffset CorrectedAt,
    string? Note);

/// <summary>
/// The sentence a sponsorship status rests on, and where and when it was read. A status read from text is a reading
/// of that text, never a guarantee; the user can replace it.
/// </summary>
public sealed record SponsorshipEvidence(
    SponsorshipStatus Status,
    string? MatchedPhrase,
    string Source,
    DateTimeOffset CheckedAt,
    string? Snippet = null,
    string? SourceUrl = null,
    int ClassifierVersion = 0,
    string? RelocationSnippet = null,
    string? ConflictingSnippet = null,
    SponsorshipCorrection? Correction = null)
{
    public const int MaxSnippetLength = 300;
    public const int MaxNoteLength = 300;

    /// <summary>
    /// True when the posting, or the user, says that sponsorship is not available. A method, so that it is not written
    /// to the data file: it follows from the status.
    /// </summary>
    public bool SaysNotAvailable() => Status is SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE or SponsorshipStatus.EXCLUDED;

    /// <summary>The user's status in place of the one that was read. What was read is kept beside it.</summary>
    public SponsorshipEvidence CorrectedTo(SponsorshipStatus status, Guid userId, string? note, DateTimeOffset now)
    {
        if (!status.IsCurrent()) throw new ArgumentException($"'{status}' is not a status that can be chosen.", nameof(status));
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > MaxNoteLength }) throw new ArgumentException($"A note has at most {MaxNoteLength} characters.", nameof(note));
        return this with { Status = status, Correction = new SponsorshipCorrection(Correction?.ReadFromPosting ?? Status, userId, now, trimmed) };
    }
}

public enum RecruiterContactStatus
{
    NOT_FOUND,
    USER_PROVIDED,
    VERIFIED
}

/// <summary>A recruiter contact is only ever recorded from a user-supplied source; it is never guessed.</summary>
public sealed record RecruiterContact(
    RecruiterContactStatus Status,
    string? Name,
    string? Email,
    string? Source,
    DateTimeOffset RecordedAt)
{
    public static RecruiterContact Create(RecruiterContactStatus status, string? name, string? email, string? source)
    {
        var trimmedEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (status != RecruiterContactStatus.NOT_FOUND)
        {
            if (trimmedEmail is null || !trimmedEmail.Contains('@') || trimmedEmail.StartsWith('@') || trimmedEmail.EndsWith('@'))
                throw new ArgumentException("A valid recruiter email is required.", nameof(email));
            if (string.IsNullOrWhiteSpace(source))
                throw new ArgumentException("Record where the contact came from.", nameof(source));
        }
        else
        {
            trimmedEmail = null;
        }

        return new RecruiterContact(status, string.IsNullOrWhiteSpace(name) ? null : name.Trim(), trimmedEmail,
            string.IsNullOrWhiteSpace(source) ? null : source.Trim(), DateTimeOffset.UtcNow);
    }

    public bool IsUsable => Status != RecruiterContactStatus.NOT_FOUND && Email is not null;
}

/// <summary>An immutable snapshot of what is about to be submitted, bound by content hashes.</summary>
public sealed record ApplicationPackage(
    Guid Id,
    Guid ApplicationId,
    Guid JobId,
    int Version,
    string JobSnapshotHash,
    Guid? ResumeVersionId,
    string? ResumeHash,
    Guid? CoverLetterDraftId,
    string? CoverLetterHash,
    string PackageHash,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    string? ResumeFilePath = null,
    string? ResumeFileSha256 = null,
    string? CoverLetterFilePath = null,
    string? CoverLetterFileSha256 = null);
