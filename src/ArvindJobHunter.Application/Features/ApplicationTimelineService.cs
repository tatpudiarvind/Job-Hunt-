using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>One thing that happened to an application, or is still to come, as a record of the app holds it.</summary>
/// <param name="Kind">What it is, such as MOVED or APPROVAL_REQUESTED.</param>
/// <param name="Source">The kind of record it comes from, such as ResumeVersion.</param>
/// <param name="SourceId">The id of that record.</param>
/// <param name="Upcoming">Later than now: a reminder or an interview still to come.</param>
public sealed record TimelineEntry(DateTimeOffset At, string Kind, string Title, string? Detail, string Source, string SourceId, bool Upcoming);

public sealed record ApplicationTimeline(Guid ApplicationId, Guid JobId, IReadOnlyList<TimelineEntry> Entries);

/// <summary>
/// The timeline of an application, put together on request from the records that exist: the job, its analysis and
/// match, the resume versions and the decisions on their changes, the approvals and what was carried out, e-mails,
/// packages and forms, the moves of the application, its reminder, the interviews and the offer note. Nothing is
/// stored for it, and nothing is shown that no record holds. Amounts of an offer are not repeated here.
/// </summary>
public sealed class ApplicationTimelineService(
    IRepository<JobApplication> applications,
    IRepository<Job> jobs,
    IRepository<ResumeVersion> resumes,
    IRepository<ApprovalRequest> approvals,
    IRepository<ExecutionReceipt> receipts,
    IRepository<EmailDraft> emails,
    IRepository<ApplicationPackage> packages,
    IRepository<SubmissionPackage> submissions,
    IRepository<InterviewPlan> interviewPlans,
    IRepository<OfferNote> offers,
    IAuditStore auditLog,
    TimeProvider? clock = null)
{
    /// <summary>The entries of an application in time order; null when there is no such application.</summary>
    public async Task<ApplicationTimeline?> GetAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await applications.GetAsync(applicationId, cancellationToken);
        if (application is null) return null;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var entries = new List<TimelineEntry>();
        void Add(DateTimeOffset at, string kind, string title, string? detail, string source, Guid sourceId) =>
            entries.Add(new TimelineEntry(at, kind, title, string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(), source, sourceId.ToString(), at > now));

        if (await jobs.GetAsync(application.JobId, cancellationToken) is { } job)
        {
            if (job.PostedAt is { } posted) Add(posted, "POSTED", $"Posted on {job.Source}", null, nameof(Job), job.Id);
            Add(job.CreatedAt, "FOUND", string.Equals(job.Source, "MANUAL", StringComparison.OrdinalIgnoreCase) ? "Job added" : $"Job found on {job.Source}",
                $"{job.Title} at {job.Company}", nameof(Job), job.Id);
            if (job.Analysis is { } analysis) Add(analysis.AnalyzedAt, "ANALYZED", "Job analysed", $"{analysis.RequiredSkills.Count} required skill(s)", nameof(Job), job.Id);
            if (job.Match is { } match) Add(match.MatchedAt, "MATCHED", "Matched against your verified facts", $"Score {match.Score}", nameof(Job), job.Id);
            // A dismissal is shown when it has a reason, which records when it was given; without one, no record says when.
            if (job.Status == JobStatus.DISMISSED && job.Dismissal is { } dismissal)
                Add(dismissal.At, "DISMISSED", $"Job dismissed: {OutcomeReasons.LabelOf(OutcomeReasons.Dismissal, dismissal.Code)}", dismissal.Note, nameof(Job), job.Id);
        }

        var versions = (await resumes.ListAsync(cancellationToken)).Where(version => version.JobId == application.JobId).Select(version => version.WithChangeIds()).ToList();
        foreach (var version in versions)
        {
            Add(version.CreatedAt, "RESUME_PROPOSED", "Resume changes proposed", $"{version.Changes.Count} change(s)", nameof(ResumeVersion), version.Id);
            foreach (var change in version.Changes.Where(change => change.DecidedAt is not null && change.Decision is ResumeChange.Accepted or ResumeChange.Rejected))
                Add(change.DecidedAt!.Value, "CHANGE_DECIDED", $"Resume change {change.Id} {(change.Decision == ResumeChange.Accepted ? "accepted" : "rejected")}",
                    change.Section, nameof(ResumeVersion), version.Id);
        }

        var drafts = (await emails.ListAsync(cancellationToken)).Where(draft => draft.JobId == application.JobId).ToList();
        foreach (var draft in drafts) Add(draft.CreatedAt, "EMAIL_DRAFTED", $"{EmailKind(draft.Kind)} drafted", draft.Subject, nameof(EmailDraft), draft.Id);

        foreach (var package in (await packages.ListAsync(cancellationToken)).Where(package => package.ApplicationId == application.Id))
            Add(package.CreatedAt, "PACKAGE_FROZEN", $"Package v{package.Version} frozen", null, nameof(ApplicationPackage), package.Id);

        var forms = (await submissions.ListAsync(cancellationToken)).Where(form => form.ApplicationId == application.Id).ToList();
        foreach (var form in forms) Add(form.CreatedAt, "FORM_FILLED", $"Application form filled on {form.Adapter}", "Stopped before Submit.", nameof(SubmissionPackage), form.Id);

        // Approvals of what belongs to this application: its resume versions, its e-mails and its forms.
        var targets = versions.Select(version => version.Id).Concat(drafts.Select(draft => draft.Id)).Concat(forms.Select(form => form.Id)).ToHashSet();
        var asked = (await approvals.ListAsync(cancellationToken)).Where(approval => targets.Contains(approval.TargetId)).ToList();
        var carriedOut = (await receipts.ListAsync(cancellationToken)).Where(receipt => asked.Any(approval => approval.Id == receipt.ApprovalId)).ToList();
        var invalidations = asked.Any(approval => approval.Status == ApprovalStatus.INVALIDATED)
            ? (await auditLog.ListAsync(cancellationToken)).Where(e => e.Action == "APPROVAL_INVALIDATED").GroupBy(e => e.TargetId).ToDictionary(g => g.Key, g => g.Min(e => e.At))
            : [];
        // When an approval was invalidated: as the audit log has it, or, for one superseded by a new request (which is
        // not audited), when that request was made. Null when neither record holds it.
        DateTimeOffset? InvalidatedAt(ApprovalRequest approval) =>
            invalidations.TryGetValue(approval.Id.ToString(), out var at) ? at
            : approval.DecisionNote == ApprovalService.SupersededReason
                ? asked.Where(next => next.TargetId == approval.TargetId && next.ActionType == approval.ActionType && next.RequestedAt > approval.RequestedAt)
                    .Select(next => (DateTimeOffset?)next.RequestedAt).Min()
                : null;

        foreach (var approval in asked)
        {
            var invalidated = approval.Status == ApprovalStatus.INVALIDATED;
            Add(approval.RequestedAt, "APPROVAL_REQUESTED", "Approval asked for", FirstLine(approval.Summary), nameof(ApprovalRequest), approval.Id);
            // An invalidated approval that was decided had been given; its note now says why it was invalidated.
            if (approval.DecidedAt is { } decided)
                Add(decided, "APPROVAL_DECIDED", approval.Status == ApprovalStatus.REJECTED ? "Approval rejected" : "Approval given", invalidated ? null : approval.DecisionNote,
                    nameof(ApprovalRequest), approval.Id);
            // An approval that ran out was never decided; when it ran out is on record.
            if (approval.Status == ApprovalStatus.EXPIRED) Add(approval.ExpiresAt, "APPROVAL_EXPIRED", "Approval expired unanswered", null, nameof(ApprovalRequest), approval.Id);
            if (invalidated && InvalidatedAt(approval) is { } invalidatedAt)
                Add(invalidatedAt, "APPROVAL_INVALIDATED", "Approval invalidated", approval.DecisionNote, nameof(ApprovalRequest), approval.Id);
            if (approval.ConsumedAt is { } consumed && carriedOut.All(receipt => receipt.ApprovalId != approval.Id))
                Add(consumed, "CARRIED_OUT", "Approved action carried out", null, nameof(ApprovalRequest), approval.Id);
        }

        foreach (var receipt in carriedOut)
            Add(receipt.ExecutedAt, "CARRIED_OUT", receipt.Result switch
            {
                ExecutionResult.SUCCESS => $"Carried out ({receipt.Mode} mode)",
                ExecutionResult.FAILED => $"Could not be carried out ({receipt.Mode} mode)",
                _ => $"Outcome unknown; check before trying again ({receipt.Mode} mode)"
            }, receipt.Message, nameof(ExecutionReceipt), receipt.Id);

        foreach (var move in application.History)
            Add(move.At, "MOVED", move.From is null ? $"Application created as {Words(move.To)}" : $"Moved to {Words(move.To)}", move.Reason, nameof(JobApplication), application.Id);
        if (application.ClosingReason is { } closing)
            Add(closing.At, "REASON_GIVEN", $"Reason it closed: {OutcomeReasons.LabelOf(OutcomeReasons.Closing, closing.Code)}", closing.Note, nameof(JobApplication), application.Id);
        if (application.FollowUpDueAt is { } due)
            Add(due, "FOLLOW_UP_DUE", application.FollowUpProposedFor == due ? "Follow-up reminder; a draft was proposed" : "Follow-up reminder", application.FollowUpNote,
                nameof(JobApplication), application.Id);

        if (await interviewPlans.GetAsync(application.JobId, cancellationToken) is { } plan)
        {
            if (plan.BuiltAt is { } built) Add(built, "QUESTIONS_BUILT", "Interview questions built", $"{plan.Questions.Count(q => !q.NoLongerInPosting)} question(s)", nameof(InterviewPlan), plan.JobId);
            foreach (var interview in plan.Interviews)
                Add(interview.At ?? interview.CreatedAt, "INTERVIEW", interview.At is null ? $"{InterviewKind(interview.Kind)} interview noted, no time set" : $"{InterviewKind(interview.Kind)} interview",
                    interview.Notes, nameof(InterviewPlan), plan.JobId);
        }

        if (await offers.GetAsync(application.Id, cancellationToken) is { } offer)
        {
            Add(offer.CreatedAt, "OFFER_NOTED", "Offer noted", null, nameof(OfferNote), offer.ApplicationId);
            if (offer.UpdatedAt > offer.CreatedAt) Add(offer.UpdatedAt, "OFFER_NOTED", "Offer notes changed", null, nameof(OfferNote), offer.ApplicationId);
        }

        // In time order; what happened at the same moment keeps the order of the list above.
        var ordered = entries.Select((entry, index) => (entry, index)).OrderBy(pair => pair.entry.At).ThenBy(pair => pair.index).Select(pair => pair.entry).ToList();
        return new ApplicationTimeline(application.Id, application.JobId, ordered);
    }

    private static string EmailKind(string kind) => kind.ToUpperInvariant() switch
    {
        "COVER_LETTER" => "Cover letter",
        "FOLLOW_UP" => "Follow-up e-mail",
        var k when k.StartsWith("RECRUITER", StringComparison.Ordinal) => "Recruiter e-mail",
        _ => "E-mail"
    };

    private static string InterviewKind(string kind) => kind switch
    {
        "SCREENING" => "Screening", "TECHNICAL" => "Technical", "HR" => "HR", "ONSITE" => "On-site", _ => "Other"
    };

    /// <summary>A status in words: AWAITING_APPROVAL is “awaiting approval”, HR_INTERVIEW is “HR interview”.</summary>
    public static string Words(ApplicationStatus status) =>
        string.Join(' ', status.ToString().Split('_').Select(word => word == "HR" ? word : word.ToLowerInvariant()));

    private static string FirstLine(string text) => text.Split('\n', 2)[0].Trim();
}
