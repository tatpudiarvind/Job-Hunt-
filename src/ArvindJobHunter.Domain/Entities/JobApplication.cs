namespace ArvindJobHunter.Domain.Entities;

public sealed record JobApplication(
    Guid Id,
    Guid JobId,
    ApplicationStatus Status,
    Guid? ResumeVersionId,
    Guid? CoverLetterDraftId,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ApplicationTransition> History,
    DateTimeOffset? FollowUpDueAt = null,
    string? FollowUpNote = null,
    DateTimeOffset? FollowUpProposedFor = null,
    // Why the application closed, if the user said; only an application that is closed has one.
    OutcomeReason? ClosingReason = null)
{
    /// <summary>The statuses that end an application: the employer said no, the user withdrew, or it was closed.</summary>
    public static readonly IReadOnlySet<ApplicationStatus> ClosedStatuses = new HashSet<ApplicationStatus>
    {
        ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN, ApplicationStatus.CLOSED
    };

    /// <summary>Whether the application has ended. A method, so that it is not written to the data file.</summary>
    public bool IsClosed() => ClosedStatuses.Contains(Status);

    /// <summary>Records why the application closed, or with none, forgets it. It is the user's word, not a move.</summary>
    /// <exception cref="InvalidOperationException">The application is not closed.</exception>
    public JobApplication WithClosingReason(OutcomeReason? reason)
    {
        if (!IsClosed()) throw new InvalidOperationException($"Only a closed application has a reason; this one is {Status}.");
        return this with { ClosingReason = reason, UpdatedAt = DateTimeOffset.UtcNow };
    }

    private static readonly Dictionary<ApplicationStatus, ApplicationStatus[]> Allowed = new()
    {
        [ApplicationStatus.DISCOVERED] = [ApplicationStatus.MATCHED, ApplicationStatus.CLOSED],
        [ApplicationStatus.MATCHED] = [ApplicationStatus.SHORTLISTED, ApplicationStatus.CLOSED],
        [ApplicationStatus.SHORTLISTED] = [ApplicationStatus.RESUME_PREPARED, ApplicationStatus.WITHDRAWN, ApplicationStatus.CLOSED],
        [ApplicationStatus.RESUME_PREPARED] = [ApplicationStatus.AWAITING_APPROVAL, ApplicationStatus.SHORTLISTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.AWAITING_APPROVAL] = [ApplicationStatus.APPROVED, ApplicationStatus.RESUME_PREPARED, ApplicationStatus.WITHDRAWN],
        // Back to preparing as well: when the accepted resume changes change after they were approved, the approval no
        // longer covers them, and the application waits for a new one.
        [ApplicationStatus.APPROVED] = [ApplicationStatus.APPLIED, ApplicationStatus.AWAITING_APPROVAL, ApplicationStatus.RESUME_PREPARED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.APPLIED] = [ApplicationStatus.RECRUITER_CONTACTED, ApplicationStatus.RECRUITER_REPLIED, ApplicationStatus.INTERVIEW, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.RECRUITER_CONTACTED] = [ApplicationStatus.RECRUITER_REPLIED, ApplicationStatus.INTERVIEW, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.RECRUITER_REPLIED] = [ApplicationStatus.INTERVIEW, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.INTERVIEW] = [ApplicationStatus.TECHNICAL_INTERVIEW, ApplicationStatus.HR_INTERVIEW, ApplicationStatus.OFFER, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.TECHNICAL_INTERVIEW] = [ApplicationStatus.HR_INTERVIEW, ApplicationStatus.OFFER, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.HR_INTERVIEW] = [ApplicationStatus.OFFER, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.OFFER] = [ApplicationStatus.CLOSED, ApplicationStatus.REJECTED, ApplicationStatus.WITHDRAWN],
        [ApplicationStatus.REJECTED] = [ApplicationStatus.CLOSED],
        [ApplicationStatus.WITHDRAWN] = [ApplicationStatus.CLOSED],
        [ApplicationStatus.CLOSED] = []
    };

    public static JobApplication Create(Guid jobId, ApplicationStatus initial = ApplicationStatus.DISCOVERED)
    {
        var now = DateTimeOffset.UtcNow;
        return new JobApplication(Guid.NewGuid(), jobId, initial, null, null, null, now, now,
            [new ApplicationTransition(null, initial, now, "Created")]);
    }

    public static bool CanTransition(ApplicationStatus from, ApplicationStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    /// <summary>The statuses an application in <paramref name="status"/> may move to, in the order of the table.</summary>
    public static IReadOnlyList<ApplicationStatus> NextStatuses(ApplicationStatus status) =>
        Allowed.TryGetValue(status, out var targets) ? targets : [];

    public JobApplication TransitionTo(ApplicationStatus to, string reason)
    {
        if (!CanTransition(Status, to))
        {
            throw new InvalidOperationException($"Application cannot move from {Status} to {to}.");
        }

        var now = DateTimeOffset.UtcNow;
        var (dueAt, note) = (FollowUpDueAt, FollowUpNote);
        if (to == ApplicationStatus.APPLIED && dueAt is null)
        {
            (dueAt, note) = (now.AddDays(DefaultFollowUpDays), AutoFollowUpNote);
        }
        else if (to == ApplicationStatus.RECRUITER_REPLIED && note == AutoFollowUpNote)
        {
            (dueAt, note) = (null, null);
        }

        return this with
        {
            Status = to,
            UpdatedAt = now,
            FollowUpDueAt = dueAt,
            FollowUpNote = note,
            History = [.. History, new ApplicationTransition(Status, to, now, reason)]
        };
    }

    public const int DefaultFollowUpDays = 7;
    public const string AutoFollowUpNote = "No reply after 7 days - consider a follow-up email";

    public JobApplication WithResume(Guid resumeVersionId) =>
        this with { ResumeVersionId = resumeVersionId, UpdatedAt = DateTimeOffset.UtcNow };

    /// <summary>
    /// Whether the application goes ahead with this resume version: the one on it, or any while none is on it yet.
    /// Preparing a job again puts the newly proposed version on its application, so an older one no longer counts.
    /// </summary>
    public bool UsesResume(Guid resumeVersionId) => ResumeVersionId is null || ResumeVersionId == resumeVersionId;

    public JobApplication WithCoverLetter(Guid draftId) =>
        this with { CoverLetterDraftId = draftId, UpdatedAt = DateTimeOffset.UtcNow };

    /// <summary>Statuses where a polite follow-up is appropriate and a reminder is suggested by default.</summary>
    public static readonly IReadOnlySet<ApplicationStatus> FollowUpEligible = new HashSet<ApplicationStatus>
    {
        ApplicationStatus.APPLIED, ApplicationStatus.RECRUITER_CONTACTED, ApplicationStatus.RECRUITER_REPLIED,
        ApplicationStatus.INTERVIEW, ApplicationStatus.TECHNICAL_INTERVIEW, ApplicationStatus.HR_INTERVIEW
    };

    public bool IsFollowUpDue(DateTimeOffset now) => FollowUpDueAt is { } due && due <= now && FollowUpEligible.Contains(Status);

    /// <summary>
    /// Whether the app is to propose a follow-up draft now: the reminder is due, and no draft was proposed for this due
    /// time yet. Moving the reminder to another time allows one new proposal.
    /// </summary>
    public bool NeedsFollowUpProposal(DateTimeOffset now) => IsFollowUpDue(now) && FollowUpProposedFor != FollowUpDueAt;

    /// <summary>Records that a draft was proposed for the reminder's due time. It is the app's bookkeeping, not a change the user made.</summary>
    public JobApplication MarkFollowUpProposed() => this with { FollowUpProposedFor = FollowUpDueAt };

    public JobApplication ScheduleFollowUp(DateTimeOffset dueAt, string? note) =>
        this with { FollowUpDueAt = dueAt, FollowUpNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), UpdatedAt = DateTimeOffset.UtcNow };

    public JobApplication ClearFollowUp() =>
        this with { FollowUpDueAt = null, FollowUpNote = null, UpdatedAt = DateTimeOffset.UtcNow };
}

public sealed record ApplicationTransition(ApplicationStatus? From, ApplicationStatus To, DateTimeOffset At, string Reason);
