using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>A reminder that falls due proposes one follow-up draft; nothing is sent and no approval is asked for.</summary>
public sealed class FollowUpProposalServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly ResumeImportTestKit.MutableClock clock = new();
    private readonly ResumeImportTestKit.InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<EmailDraft> drafts = new(d => d.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ApprovalRequest> approvals = new(a => a.Id);
    private readonly FailingAuditStore auditStore = new();

    private FollowUpProposalService Service(IRepository<JobApplication>? listed = null)
    {
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var evidence = new ResumeEvidenceCheck(new ResumeImportTestKit.InMemoryRepository<ResumeVersion>(r => r.Id),
            new CandidateFactService(new ResumeImportTestKit.InMemoryRepository<CandidateFact>(f => f.Id), audit, NullLogger<CandidateFactService>.Instance));
        var approvalService = new ApprovalService(approvals, new FixedSettings(), audit, NullLogger<ApprovalService>.Instance, evidence);
        var emails = new EmailDraftService(drafts, approvalService, audit, NullLogger<EmailDraftService>.Instance);
        var profiles = new CandidateProfileService(new ResumeImportTestKit.InMemoryProfiles(), audit, NullLogger<CandidateProfileService>.Instance);
        return new FollowUpProposalService(listed ?? applications, new FollowUpDraftService(applications, jobs, profiles, emails), audit,
            NullLogger<FollowUpProposalService>.Instance, clock);
    }

    /// <summary>An application of a job on file, moved to <paramref name="status"/>, with a reminder due at <paramref name="dueAt"/>.</summary>
    private async Task<(Job Job, JobApplication Application)> WithReminderAsync(DateTimeOffset dueAt, params ApplicationStatus[] status)
    {
        var job = Job.Create("Backend Engineer", "Contoso", "Berlin, Germany", "MANUAL", null, "C# role");
        await jobs.UpsertAsync(job, None);
        var application = JobApplication.Create(job.Id, ApplicationStatus.APPROVED);
        foreach (var next in status.Length == 0 ? new[] { ApplicationStatus.APPLIED } : status) application = application.TransitionTo(next, "test");
        application = application.ScheduleFollowUp(dueAt, "Ask about next steps");
        await applications.UpsertAsync(application, None);
        return (job, application);
    }

    private async Task<JobApplication> StoredAsync(JobApplication application) => (await applications.GetAsync(application.Id, None))!;

    [Fact]
    public async Task ADueReminder_ProposesOneDraftFromTheTemplate_AndNeitherAsksForApprovalNorSends()
    {
        var dueAt = clock.UtcNow.AddHours(-1);
        var (job, application) = await WithReminderAsync(dueAt);

        var proposed = await Service().ProposeDueAsync(None);

        var draft = Assert.Single(proposed);
        Assert.Equal(draft, Assert.Single(await drafts.ListAsync(None)));
        var (subject, body) = FollowUpDraftService.Compose(job, application, null);
        Assert.Equal((job.Id, "FOLLOW_UP", subject, body), (draft.JobId!.Value, draft.Kind, draft.Subject, draft.Body));
        Assert.Null(draft.ApprovalId);
        Assert.Empty(await approvals.ListAsync(None));
        Assert.Equal(dueAt, (await StoredAsync(application)).FollowUpProposedFor);
        var audited = Assert.Single(auditStore.Events, e => e.Action == "FOLLOW_UP_PROPOSED");
        Assert.Equal((LocalUser.Id, application.Id.ToString()), (audited.UserId, audited.TargetId));
        Assert.Contains(draft.Id.ToString(), audited.Details);
        Assert.DoesNotContain(auditStore.Events, e => e.Action.StartsWith("APPROVAL_", StringComparison.Ordinal) || e.Action.StartsWith("EXECUTION_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OneDueTime_IsProposedOnce_AndAReminderMovedToAnotherTimeIsProposedAgain()
    {
        var (_, application) = await WithReminderAsync(clock.UtcNow.AddHours(-1));
        Assert.Single(await Service().ProposeDueAsync(None));

        Assert.Empty(await Service().ProposeDueAsync(None));

        await applications.UpsertAsync((await StoredAsync(application)).ScheduleFollowUp(clock.UtcNow.AddDays(3), null), None);
        Assert.Empty(await Service().ProposeDueAsync(None));
        clock.UtcNow = clock.UtcNow.AddDays(4);
        Assert.Single(await Service().ProposeDueAsync(None));
        Assert.Equal(2, (await drafts.ListAsync(None)).Count);
    }

    [Theory]
    [InlineData(ApplicationStatus.APPLIED, ApplicationStatus.REJECTED)]
    [InlineData(ApplicationStatus.APPLIED, ApplicationStatus.WITHDRAWN)]
    [InlineData(ApplicationStatus.APPLIED, ApplicationStatus.REJECTED, ApplicationStatus.CLOSED)]
    public async Task NoDraftIsProposed_ForAnApplicationThatWasClosedRejectedOrWithdrawn(params ApplicationStatus[] path)
    {
        await WithReminderAsync(clock.UtcNow.AddHours(-1), path);

        Assert.Empty(await Service().ProposeDueAsync(None));
        Assert.Empty(await drafts.ListAsync(None));
    }

    [Fact]
    public async Task NoDraftIsProposed_BeforeTheReminderIsDue()
    {
        await WithReminderAsync(clock.UtcNow.AddMinutes(5));

        Assert.Empty(await Service().ProposeDueAsync(None));
    }

    [Fact]
    public async Task ADraftThatCannotBeWritten_DoesNotStopTheOthers_AndIsProposedAtTheNextCheck()
    {
        var (job, failing) = await WithReminderAsync(clock.UtcNow.AddHours(-2));
        await jobs.DeleteAsync(job.Id, None);
        var (_, working) = await WithReminderAsync(clock.UtcNow.AddHours(-1));

        var proposed = await Service().ProposeDueAsync(None);

        Assert.Equal(working.JobId, Assert.Single(proposed).JobId);
        Assert.Null((await StoredAsync(failing)).FollowUpProposedFor);
        Assert.DoesNotContain(auditStore.Events, e => e.Action == "FOLLOW_UP_PROPOSED" && e.TargetId == failing.Id.ToString());

        await jobs.UpsertAsync(job, None);
        Assert.Equal(job.Id, Assert.Single(await Service().ProposeDueAsync(None)).JobId);
    }

    [Fact]
    public async Task AReminderClaimedByAnotherCheck_OrMovedMeanwhile_GetsNoDraft()
    {
        var (_, claimed) = await WithReminderAsync(clock.UtcNow.AddHours(-2));
        var (_, moved) = await WithReminderAsync(clock.UtcNow.AddHours(-1));
        var listed = await applications.ListAsync(None);
        // After this check listed them, another check proposed a draft for the first, and the user moved the second to next week.
        await applications.UpsertAsync(claimed.MarkFollowUpProposed(), None);
        await applications.UpsertAsync(moved.ScheduleFollowUp(clock.UtcNow.AddDays(7), null), None);

        Assert.Empty(await Service(new ListedEarlier(applications, listed)).ProposeDueAsync(None));

        Assert.Empty(await drafts.ListAsync(None));
        Assert.Null((await StoredAsync(moved)).FollowUpProposedFor);
    }

    [Fact]
    public async Task ADraftWrittenWhoseAuditFails_KeepsTheClaim_SoTheNextCheckWritesNoSecondDraft()
    {
        var dueAt = clock.UtcNow.AddHours(-1);
        var (_, application) = await WithReminderAsync(dueAt);
        auditStore.FailOn = "EMAIL_DRAFT_CREATED";

        Assert.Empty(await Service().ProposeDueAsync(None));
        var written = Assert.Single(await drafts.ListAsync(None));
        Assert.Equal(dueAt, (await StoredAsync(application)).FollowUpProposedFor);

        auditStore.FailOn = null;
        Assert.Empty(await Service().ProposeDueAsync(None));
        Assert.Equal(written, Assert.Single(await drafts.ListAsync(None)));
    }

    [Fact]
    public async Task AProposalTheAuditLogCannotRecord_IsStillReturned_AndDoesNotStopTheOthers()
    {
        await WithReminderAsync(clock.UtcNow.AddHours(-2));
        await WithReminderAsync(clock.UtcNow.AddHours(-1));
        auditStore.FailOn = "FOLLOW_UP_PROPOSED";

        Assert.Equal(2, (await Service().ProposeDueAsync(None)).Count);

        Assert.Equal(2, (await drafts.ListAsync(None)).Count);
        Assert.Empty(await Service().ProposeDueAsync(None));
    }

    [Fact]
    public async Task AStopRequestedWhileTheDraftIsWritten_DoesNotCutTheDraftFromItsAuditRecord()
    {
        await WithReminderAsync(clock.UtcNow.AddHours(-1));
        using var stop = new CancellationTokenSource();
        drafts.BeforeWrite = () => { stop.Cancel(); return Task.CompletedTask; };

        var draft = Assert.Single(await Service().ProposeDueAsync(stop.Token));

        Assert.Equal(draft, Assert.Single(await drafts.ListAsync(None)));
        Assert.Contains(auditStore.Events, e => e.Action == "EMAIL_DRAFT_CREATED" && e.TargetId == draft.Id.ToString());
        Assert.Contains(auditStore.Events, e => e.Action == "FOLLOW_UP_PROPOSED" && e.Details!.Contains(draft.Id.ToString()));
    }

    /// <summary>Records audit events, and fails to write those of the action <see cref="FailOn"/>, as a full disk would.</summary>
    private sealed class FailingAuditStore : IAuditStore
    {
        public List<AuditEvent> Events { get; } = [];
        public string? FailOn { get; set; }

        public Task AddAsync(AuditEvent entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Action == FailOn) throw new IOException("The audit log could not be written.");
            Events.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditEvent>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AuditEvent>>(Events.ToList());
    }

    /// <summary>Lists the applications as they were when a check began; reads and writes them as they are now.</summary>
    private sealed class ListedEarlier(IRepository<JobApplication> stored, IReadOnlyList<JobApplication> listed) : IRepository<JobApplication>
    {
        public Task<IReadOnlyList<JobApplication>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(listed);
        public Task<JobApplication?> GetAsync(Guid id, CancellationToken cancellationToken) => stored.GetAsync(id, cancellationToken);
        public Task UpsertAsync(JobApplication item, CancellationToken cancellationToken) => stored.UpsertAsync(item, cancellationToken);
        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => stored.DeleteAsync(id, cancellationToken);
    }

    private sealed class FixedSettings : IRuntimeSettingsProvider
    {
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new RuntimeSettings { Mode = ExecutionMode.DEMO });

        public Task SaveAsync(RuntimeSettings value, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
