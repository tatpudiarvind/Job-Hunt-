using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>The timeline of an application is put together from the records that exist, in time order, and from nothing else.</summary>
public sealed class ApplicationTimelineServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
    private readonly ResumeImportTestKit.MutableClock clock = new() { UtcNow = T0.AddDays(20) };
    private readonly ResumeImportTestKit.InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ResumeVersion> resumes = new(r => r.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ApprovalRequest> approvals = new(a => a.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ExecutionReceipt> receipts = new(r => r.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<EmailDraft> emails = new(e => e.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ApplicationPackage> packages = new(p => p.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<SubmissionPackage> submissions = new(s => s.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<InterviewPlan> plans = new(p => p.JobId);
    private readonly ResumeImportTestKit.InMemoryRepository<OfferNote> offers = new(o => o.ApplicationId);
    private readonly ResumeImportTestKit.RecordingAuditStore auditLog = new();

    private ApplicationTimelineService Service() => new(applications, jobs, resumes, approvals, receipts, emails, packages, submissions, plans, offers, auditLog, clock);

    private static DateTimeOffset Day(int day) => T0.AddDays(day);

    private async Task<(Job Job, ResumeVersion Resume, EmailDraft Email)> JobWithItsRecordsAsync(string company)
    {
        var job = Job.Create("Backend Engineer", company, "Berlin, Germany", "Greenhouse", "https://boards.example.com/1", "C#") with { CreatedAt = Day(1), PostedAt = Day(0) };
        job = job.WithAnalysis(new JobAnalysis(["C#"], [], "Senior", "", [], Day(1).AddHours(1)))
            .WithMatch(new JobMatch(78, ["C#"], [], "", Day(1).AddHours(2)), 60);
        await jobs.UpsertAsync(job, None);
        var resume = ResumeVersion.Propose(job.Id, "master.docx", [new ResumeChange("SUMMARY", "old", "new", ["CandidateFact:C#"])]) with { CreatedAt = Day(2) };
        resume = resume.WithDecision("c1", ResumeChange.Accepted, Day(2).AddHours(1));
        await resumes.UpsertAsync(resume, None);
        var approval = ApprovalRequest.Create(ApprovalActionType.APPLY_RESUME_CHANGES, nameof(ResumeVersion), resume.Id, "payload", "Apply 1 resume change(s)\n\nChanges: …",
            ExecutionMode.DEMO, LocalUser.Id, TimeSpan.FromDays(1)) with { RequestedAt = Day(3) };
        approval = approval.Decide(true, LocalUser.Id, "Looks right", Day(3).AddHours(1)).Consume(Day(3).AddHours(2));
        await approvals.UpsertAsync(approval, None);
        await receipts.UpsertAsync(new ExecutionReceipt(Guid.NewGuid(), approval.Id, "k1", approval.ActionType, ExecutionMode.DEMO, ExecutionResult.SUCCESS, null, null,
            "DEMO mode: resume changes approved and recorded; no document was written.", Day(3).AddHours(2)), None);
        var email = EmailDraft.Create(job.Id, "FOLLOW_UP", "", "Following up: Backend Engineer application", "Hello") with { CreatedAt = Day(12) };
        await emails.UpsertAsync(email, None);
        return (job, resume, email);
    }

    [Fact]
    public async Task TheTimeline_IsInTimeOrder_EachEntryNamesItsRecord_AndNothingOfAnotherJobAppears()
    {
        var (job, resume, email) = await JobWithItsRecordsAsync("Contoso GmbH");
        var (other, otherResume, otherEmail) = await JobWithItsRecordsAsync("Fabrikam AG");
        var application = JobApplication.Create(job.Id) with { History = [new ApplicationTransition(null, ApplicationStatus.DISCOVERED, Day(1), "Created")] };
        application = application with
        {
            History = [.. application.History, new ApplicationTransition(ApplicationStatus.DISCOVERED, ApplicationStatus.MATCHED, Day(1).AddHours(2), "Match score 78."),
                new ApplicationTransition(ApplicationStatus.APPROVED, ApplicationStatus.APPLIED, Day(5), "Applied on the careers page.")],
            FollowUpDueAt = Day(12), FollowUpNote = "Ask about next steps", FollowUpProposedFor = Day(12)
        };
        await applications.UpsertAsync(application, None);
        var plan = InterviewPlan.Empty(job.Id, Day(14)).Rebuilt(1, [], null, null, [], Day(14))
            .WithInterview(ScheduledInterview.Entered(Guid.NewGuid(), "TECHNICAL", Day(25), "With the platform team", Day(14)), Day(14));
        await plans.UpsertAsync(plan, None);
        await offers.UpsertAsync(OfferNote.Entered(application.Id, job.Id, 85000, "EUR", "YEAR", null, null, null, null, null, null, null, null, Day(18)), None);

        var timeline = (await Service().GetAsync(application.Id, None))!;

        Assert.Equal(
        [
            ("POSTED", "Posted on Greenhouse"), ("FOUND", "Job found on Greenhouse"), ("MOVED", "Application created as discovered"), ("ANALYZED", "Job analysed"),
            ("MATCHED", "Matched against your verified facts"), ("MOVED", "Moved to matched"), ("RESUME_PROPOSED", "Resume changes proposed"),
            ("CHANGE_DECIDED", "Resume change c1 accepted"), ("APPROVAL_REQUESTED", "Approval asked for"), ("APPROVAL_DECIDED", "Approval given"),
            ("CARRIED_OUT", "Carried out (DEMO mode)"), ("MOVED", "Moved to applied"), ("EMAIL_DRAFTED", "Follow-up e-mail drafted"),
            ("FOLLOW_UP_DUE", "Follow-up reminder; a draft was proposed"), ("QUESTIONS_BUILT", "Interview questions built"), ("OFFER_NOTED", "Offer noted"),
            ("INTERVIEW", "Technical interview")
        ], timeline.Entries.Select(entry => (entry.Kind, entry.Title)));
        Assert.Equal(timeline.Entries.OrderBy(entry => entry.At).Select(entry => entry.At), timeline.Entries.Select(entry => entry.At));
        Assert.Equal((nameof(ResumeVersion), resume.Id.ToString()), timeline.Entries.Where(e => e.Kind == "CHANGE_DECIDED").Select(e => (e.Source, e.SourceId)).Single());
        Assert.Equal((nameof(EmailDraft), email.Id.ToString(), "Following up: Backend Engineer application"),
            timeline.Entries.Where(e => e.Kind == "EMAIL_DRAFTED").Select(e => (e.Source, e.SourceId, e.Detail)).Single());
        Assert.Equal(("Apply 1 resume change(s)", "Looks right"), (timeline.Entries.Single(e => e.Kind == "APPROVAL_REQUESTED").Detail, timeline.Entries.Single(e => e.Kind == "APPROVAL_DECIDED").Detail));
        Assert.Equal([("INTERVIEW", true)], timeline.Entries.Where(entry => entry.Upcoming).Select(entry => (entry.Kind, entry.Upcoming)));
        // No amount of the offer is repeated.
        Assert.Null(timeline.Entries.Single(entry => entry.Kind == "OFFER_NOTED").Detail);
        var ofTheOtherJob = new[] { other.Id, otherResume.Id, otherEmail.Id }.Select(id => id.ToString()).ToHashSet();
        Assert.DoesNotContain(timeline.Entries, entry => ofTheOtherJob.Contains(entry.SourceId));
        Assert.Equal(1, timeline.Entries.Count(entry => entry.Kind == "APPROVAL_REQUESTED"));
    }

    [Fact]
    public async Task ARejectedApproval_AndOneThatExpiredUnanswered_AreToldApart()
    {
        var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "C#") with { CreatedAt = Day(1) };
        await jobs.UpsertAsync(job, None);
        var resume = ResumeVersion.Propose(job.Id, "master.docx", [new ResumeChange("SUMMARY", "old", "new", ["CandidateFact:C#"])]) with { CreatedAt = Day(2) };
        await resumes.UpsertAsync(resume, None);
        var rejected = ApprovalRequest.Create(ApprovalActionType.APPLY_RESUME_CHANGES, nameof(ResumeVersion), resume.Id, "payload", "Apply 1 resume change(s)",
            ExecutionMode.DEMO, LocalUser.Id, TimeSpan.FromDays(1)) with { RequestedAt = Day(3) };
        await approvals.UpsertAsync(rejected.Decide(false, LocalUser.Id, "Not this wording", Day(3).AddHours(1)), None);
        var expired = ApprovalRequest.Create(ApprovalActionType.APPLY_RESUME_CHANGES, nameof(ResumeVersion), resume.Id, "payload", "Apply 1 resume change(s)",
            ExecutionMode.DEMO, LocalUser.Id, TimeSpan.FromDays(1)) with { RequestedAt = Day(4), ExpiresAt = Day(5), Status = ApprovalStatus.EXPIRED };
        await approvals.UpsertAsync(expired, None);
        var application = JobApplication.Create(job.Id) with { History = [new ApplicationTransition(null, ApplicationStatus.DISCOVERED, Day(1), "Created")] };
        await applications.UpsertAsync(application, None);

        var timeline = (await Service().GetAsync(application.Id, None))!;

        Assert.Equal(
            [(Day(3).AddHours(1), "APPROVAL_DECIDED", "Approval rejected", "Not this wording"), (Day(5), "APPROVAL_EXPIRED", "Approval expired unanswered", null)],
            timeline.Entries.Where(entry => entry.Kind is "APPROVAL_DECIDED" or "APPROVAL_EXPIRED").Select(entry => (entry.At, entry.Kind, entry.Title, entry.Detail)));
    }

    [Fact]
    public async Task AnInvalidatedApproval_IsNotShownAsStillGiven_AndItsInvalidationIsShownWhenTheRecordsSayWhen()
    {
        var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "C#") with { CreatedAt = Day(1) };
        await jobs.UpsertAsync(job, None);
        var resume = ResumeVersion.Propose(job.Id, "master.docx", [new ResumeChange("SUMMARY", "old", "new", ["CandidateFact:C#"])]) with { CreatedAt = Day(2) };
        await resumes.UpsertAsync(resume, None);
        ApprovalRequest Asked(int day) => ApprovalRequest.Create(ApprovalActionType.APPLY_RESUME_CHANGES, nameof(ResumeVersion), resume.Id, "payload", "Apply 1 resume change(s)",
            ExecutionMode.DEMO, LocalUser.Id, TimeSpan.FromDays(1)) with { RequestedAt = Day(day) };
        // Given, then invalidated: the audit log says when.
        var given = Asked(3).Decide(true, LocalUser.Id, "Looks right", Day(3).AddHours(1)).Invalidate("Resume changes edited.");
        await auditLog.AddAsync(AuditEvent.Create(LocalUser.Id, "APPROVAL_INVALIDATED", nameof(ApprovalRequest), given.Id.ToString(), "INVALIDATED", "Resume changes edited.") with { At = Day(4) }, None);
        // Superseded by a new request, which the audit log does not hold: the new request says when.
        var superseded = Asked(5).Invalidate(ApprovalService.SupersededReason);
        // Invalidated with no record of when: nothing is made up.
        var unrecorded = Asked(7).Invalidate("Resume changes edited.");
        foreach (var approval in new[] { given, superseded, Asked(6), unrecorded }) await approvals.UpsertAsync(approval, None);
        var application = JobApplication.Create(job.Id) with { History = [new ApplicationTransition(null, ApplicationStatus.DISCOVERED, Day(1), "Created")] };
        await applications.UpsertAsync(application, None);

        var timeline = (await Service().GetAsync(application.Id, None))!;

        Assert.Equal(
        [
            (Day(3).AddHours(1), "APPROVAL_DECIDED", "Approval given", null, given.Id),
            (Day(4), "APPROVAL_INVALIDATED", "Approval invalidated", "Resume changes edited.", given.Id),
            (Day(6), "APPROVAL_INVALIDATED", "Approval invalidated", ApprovalService.SupersededReason, superseded.Id)
        ], timeline.Entries.Where(entry => entry.Kind is "APPROVAL_DECIDED" or "APPROVAL_INVALIDATED")
            .Select(entry => (entry.At, entry.Kind, entry.Title, entry.Detail, Guid.Parse(entry.SourceId))));
        Assert.Equal(4, timeline.Entries.Count(entry => entry.Kind == "APPROVAL_REQUESTED"));
    }

    [Fact]
    public async Task AnApplicationOfAnEarlierBuild_WithItsMovesOnly_ShowsThem()
    {
        var application = JobApplication.Create(Guid.NewGuid()) with { History = [new ApplicationTransition(null, ApplicationStatus.DISCOVERED, Day(1), "Created")] };
        application = application with { History = [.. application.History, new ApplicationTransition(ApplicationStatus.DISCOVERED, ApplicationStatus.CLOSED, Day(2), "Not for me")] };
        await applications.UpsertAsync(application, None);

        var timeline = (await Service().GetAsync(application.Id, None))!;

        Assert.Equal([("Application created as discovered", "Created"), ("Moved to closed", "Not for me")], timeline.Entries.Select(entry => (entry.Title, entry.Detail!)));
        Assert.Null(await Service().GetAsync(Guid.NewGuid(), None));
    }

    [Fact]
    public async Task TheReasonTheUserGave_ForDismissingTheJob_AndForWhyTheApplicationClosed_IsShownWhenItWasGiven_WithTheirNote()
    {
        var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "C#") with { CreatedAt = Day(1) };
        await jobs.UpsertAsync(job.Dismiss(new OutcomeReason("PAY", "Below my range.", Day(2))), None);
        var application = JobApplication.Create(job.Id) with
        {
            History = [new ApplicationTransition(null, ApplicationStatus.DISCOVERED, Day(1), "Created"), new ApplicationTransition(ApplicationStatus.DISCOVERED, ApplicationStatus.CLOSED, Day(2), "Dismissed")],
            Status = ApplicationStatus.CLOSED
        };
        await applications.UpsertAsync(application.WithClosingReason(new OutcomeReason("RETIRED_CODE", null, Day(3))), None);

        var timeline = (await Service().GetAsync(application.Id, None))!;

        Assert.Equal(
            [(Day(2), "DISMISSED", "Job dismissed: Pay", "Below my range.", job.Id.ToString()), (Day(3), "REASON_GIVEN", "Reason it closed: RETIRED_CODE", null, application.Id.ToString())],
            timeline.Entries.Where(entry => entry.Kind is "DISMISSED" or "REASON_GIVEN").Select(entry => (entry.At, entry.Kind, entry.Title, entry.Detail, entry.SourceId)));

        // A job taken up again is no longer dismissed, whatever reason it still holds.
        await jobs.UpsertAsync(job with { Dismissal = new OutcomeReason("PAY", null, Day(2)) }, None);
        Assert.DoesNotContain((await Service().GetAsync(application.Id, None))!.Entries, entry => entry.Kind == "DISMISSED");
    }
}
