using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// The figures of the Insights page are counted from the records as they stand: the furthest stage an application
/// reached, shares only of enough, the range by the time a job was found, and the moves checked against the audit log.
/// </summary>
public sealed class AnalyticsServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid User = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly ApplicationStatus[] ToApplied =
    [
        ApplicationStatus.MATCHED, ApplicationStatus.SHORTLISTED, ApplicationStatus.RESUME_PREPARED, ApplicationStatus.AWAITING_APPROVAL,
        ApplicationStatus.APPROVED, ApplicationStatus.APPLIED
    ];

    private readonly ResumeImportTestKit.MutableClock clock = new() { UtcNow = T0.AddDays(30) };
    private readonly ResumeImportTestKit.InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ResumeVersion> resumes = new(r => r.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();
    private readonly RecordingDemand demand = new();

    private AnalyticsService Service() => new(jobs, applications, resumes, auditStore, demand, clock);

    private async Task<Job> JobAsync(string company, int day = 1, string source = "Greenhouse", string location = "Berlin, Germany", Func<Job, Job>? change = null)
    {
        var job = Job.Create("Backend Engineer", company, location, source, null, "C# and Azure.") with { CreatedAt = T0.AddDays(day) };
        job = change?.Invoke(job) ?? job;
        await jobs.UpsertAsync(job, None);
        return job;
    }

    /// <summary>The application of a job, moved along the path an hour a step, each move audited as the app audits it unless told otherwise.</summary>
    private async Task<JobApplication> MovedAsync(Job job, ApplicationStatus[] path, bool audited = true)
    {
        var application = JobApplication.Create(job.Id) with { CreatedAt = job.CreatedAt };
        var at = job.CreatedAt;
        var status = ApplicationStatus.DISCOVERED;
        var history = new List<ApplicationTransition> { new(null, status, at, "Created") };
        foreach (var to in path)
        {
            Assert.True(JobApplication.CanTransition(status, to), $"{status} -> {to} is no move");
            at = at.AddHours(1);
            history.Add(new ApplicationTransition(status, to, at, "test"));
            if (audited) Audit(application.Id, to, at);
            status = to;
        }

        application = application with { Status = status, History = history };
        await applications.UpsertAsync(application, None);
        return application;
    }

    private void Audit(Guid applicationId, ApplicationStatus to, DateTimeOffset at) =>
        auditStore.Events.Add(AuditEvent.Create(User, "APPLICATION_TRANSITION", nameof(JobApplication), applicationId.ToString(), to.ToString(), "test") with { At = at.AddMilliseconds(3) });

    [Fact]
    public async Task TheFunnel_CountsAnApplicationAtTheFurthestStageItsHistoryReached_NotWhereItStandsNow()
    {
        var interviewed = await JobAsync("Contoso");
        await MovedAsync(interviewed, [.. ToApplied, ApplicationStatus.INTERVIEW, ApplicationStatus.REJECTED]);
        await MovedAsync(await JobAsync("Fabrikam"), ToApplied);
        await MovedAsync(await JobAsync("Northwind"), [ApplicationStatus.MATCHED]);
        await MovedAsync(await JobAsync("Tailspin"), [ApplicationStatus.CLOSED]);

        var report = await Service().GetAsync(null, null, None);

        Assert.Equal(
            [("FOUND", 4, 2), ("SHORTLISTED", 2, 0), ("PREPARED", 2, 0), ("APPROVED", 2, 0), ("APPLIED", 2, 1), ("REPLIED", 1, 0), ("INTERVIEW", 1, 1), ("OFFER", 0, 0)],
            report.Funnel.Select(stage => (stage.Key, stage.Reached, stage.StoppedHere)));
        Assert.Equal([interviewed.Id], report.Funnel.Single(stage => stage.Key == "INTERVIEW").JobIds);
        Assert.Null(report.Funnel[0].FromPrevious);
        Assert.Equal(new Ratio(2, 4, null), report.Funnel[1].FromPrevious);
        // Each share is of the stage before, not of every job found.
        Assert.Equal(new Ratio(1, 2, null), report.Funnel.Single(stage => stage.Key == "REPLIED").FromPrevious);
        var counted = report.Jobs.Single(job => job.JobId == interviewed.Id);
        Assert.Equal((ApplicationStatus.REJECTED, "INTERVIEW"), (counted.ApplicationStatus, counted.FurthestStage));
        // The interview was the answer; the rejection came after it, and is no answer of its own.
        Assert.Equal((2, 1, 0), (report.Responses.Applied, report.Responses.Replies, report.Responses.Rejections));
        Assert.Equal([("INTERVIEW", 1)], report.RejectedAfter.Select(stage => (stage.Key, stage.Count)));
    }

    [Fact]
    public async Task ARejectionThatWasTheOnlyAnswer_IsAResponse_CountedApartFromReplies()
    {
        var rejected = await JobAsync("Contoso");
        await MovedAsync(rejected, [.. ToApplied, ApplicationStatus.REJECTED]);
        var replied = await JobAsync("Fabrikam");
        await MovedAsync(replied, [.. ToApplied, ApplicationStatus.RECRUITER_REPLIED]);
        await MovedAsync(await JobAsync("Northwind"), [.. ToApplied, ApplicationStatus.RECRUITER_CONTACTED]);

        var report = await Service().GetAsync(null, null, None);

        var responses = report.Responses;
        Assert.Equal((3, new Ratio(2, 3, null), 1, 1), (responses.Applied, responses.Responses, responses.Replies, responses.Rejections));
        Assert.Equal([replied.Id], responses.ReplyJobIds);
        Assert.Equal([rejected.Id], responses.RejectionJobIds);
        Assert.Equal(new Ratio(0, 3, null), responses.Interviews);
        Assert.Equal([("APPLIED", 1)], report.RejectedAfter.Select(stage => (stage.Key, stage.Count)));
    }

    [Fact]
    public async Task ARejectionRecordedBeforeAnythingWasSent_IsNoAnswer_InTheGroupsAsAtTheTop()
    {
        // The app's moves never reject an application that was not sent, but a restored or hand-edited file can hold one.
        var job = await JobAsync("Contoso");
        await applications.UpsertAsync(JobApplication.Create(job.Id) with
        {
            CreatedAt = job.CreatedAt,
            Status = ApplicationStatus.REJECTED,
            History = [new(null, ApplicationStatus.DISCOVERED, job.CreatedAt, "Created"), new(ApplicationStatus.DISCOVERED, ApplicationStatus.REJECTED, job.CreatedAt.AddHours(1), "test")]
        }, None);

        var report = await Service().GetAsync(null, null, None);

        Assert.Equal((0, new Ratio(0, 0, null), 0), (report.Responses.Applied, report.Responses.Responses, report.Responses.Rejections));
        Assert.Equal(new Ratio(0, 0, null), Assert.Single(report.BySource).Responses);
    }

    [Theory]
    [InlineData(20, 25)]
    [InlineData(19, null)]
    public async Task AShare_IsGivenOnlyOfAtLeastTwenty_AndBelowThatTheCountsAlone(int applied, int? percent)
    {
        for (var i = 0; i < applied; i++)
            await MovedAsync(await JobAsync($"Company {i:00}"), i < 5 ? [.. ToApplied, ApplicationStatus.RECRUITER_REPLIED] : ToApplied);

        var report = await Service().GetAsync(null, null, None);

        Assert.Equal(new Ratio(5, applied, percent), report.Responses.Responses);
        Assert.Equal(new Ratio(applied, applied, percent is null ? null : 100), report.Funnel.Single(stage => stage.Key == "APPLIED").FromPrevious);
        Assert.Equal(new Ratio(5, applied, percent), Assert.Single(report.BySource).Responses);
    }

    [Fact]
    public async Task OnlyTheJobsFoundInTheRange_Count_ItsStartIncludedAndItsEndNot_AndByDefaultTheLast90Days()
    {
        var (start, end) = (T0, T0.AddDays(10));
        foreach (var (company, at) in new[] { ("Before", start.AddTicks(-1)), ("First", start), ("Last", end.AddTicks(-1)), ("After", end) })
            await jobs.UpsertAsync(Job.Create("Backend Engineer", company, "Berlin, Germany", "Greenhouse", null, "C#") with { CreatedAt = at }, None);

        var report = await Service().GetAsync(start, end, None);

        Assert.Equal(["Last", "First"], report.Jobs.Select(job => job.Company));
        Assert.Equal((2, start, end, 20), (report.JobsFound, report.From, report.To, report.MinimumForRate));
        Assert.Equal((start, end), demand.Asked);

        clock.UtcNow = end.AddDays(90);
        var byDefault = await Service().GetAsync(null, null, None);
        Assert.Equal((end, end.AddDays(90)), (byDefault.From, byDefault.To));
        Assert.Equal(["After"], byDefault.Jobs.Select(job => job.Company));

        await Assert.ThrowsAsync<ArgumentException>(() => Service().GetAsync(end, start, None));
        await Assert.ThrowsAsync<ArgumentException>(() => Service().GetAsync(start, start, None));
    }

    [Fact]
    public async Task TheGroups_AreBySource_RoleFamily_Country_AndTheResumeFileAVersionWasMadeFrom_AndAJobOfAnEarlierBuildIsNotRecorded()
    {
        var berlin = await JobAsync("Contoso", day: 3, change: job => job with { RoleFamily = "Backend Engineer" });
        var version = ResumeVersion.Propose(berlin.Id, @"C:\Resumes\Master-DE.docx", []);
        await resumes.UpsertAsync(version, None);
        await applications.UpsertAsync((await MovedAsync(berlin, ToApplied)) with { ResumeVersionId = version.Id }, None);
        // The country the user set counts over the place the posting names.
        await JobAsync("Fabrikam", day: 2, source: "greenhouse", change: job => job with { CountryCode = "NL", RoleFamily = "backend engineer" });
        await JobAsync("Northwind", day: 1, source: "MANUAL", location: "Remote");

        var report = await Service().GetAsync(null, null, None);

        Assert.Equal([("Greenhouse", 2, 1), ("Added by hand", 1, 0)], report.BySource.Select(group => (group.Label, group.Found, group.Applied)));
        Assert.Equal([("Backend Engineer", 2), ("Not recorded", 1)], report.ByRoleFamily.Select(group => (group.Label, group.Found)));
        Assert.Equal([("Germany", 1), ("Netherlands", 1), ("Not stated", 1)], report.ByCountry.Select(group => (group.Label, group.Found)));
        Assert.Equal([("No tailored resume", 2), ("Master-DE.docx", 1)], report.ByResume.Select(group => (group.Label, group.Found)));
        Assert.Equal([berlin.Id], report.ByResume.Single(group => group.Label == "Master-DE.docx").JobIds);
    }

    [Fact]
    public async Task TheReasonsGiven_AreCounted_InTheWordsOfTheList_BesideTheJobsAndApplicationsWithNone()
    {
        DateTimeOffset at = T0.AddDays(2);
        var pay1 = await JobAsync("Contoso", change: job => job.Dismiss(new OutcomeReason("PAY", null, at)));
        var pay2 = await JobAsync("Fabrikam", change: job => job.Dismiss(new OutcomeReason("PAY", "Below my range.", at)));
        await JobAsync("Northwind", change: job => job.Dismiss());
        // Taken up again: a job no longer dismissed is not counted, whatever reason it once held.
        await JobAsync("Tailspin", change: job => job with { Dismissal = new OutcomeReason("ROLE", null, at) });
        var offered = await JobAsync("Litware");
        await applications.UpsertAsync((await MovedAsync(offered, [.. ToApplied, ApplicationStatus.REJECTED])).WithClosingReason(new OutcomeReason("ANOTHER_OFFER", null, at)), None);
        await MovedAsync(await JobAsync("Adatum"), [ApplicationStatus.CLOSED]);
        await MovedAsync(await JobAsync("Wingtip"), ToApplied);

        var report = await Service().GetAsync(null, null, None);

        Assert.Equal([("PAY", "Pay", 2), (null, "No reason given", 1)], report.DismissalReasons.Select(reason => (reason.Code, reason.Label, reason.Count)));
        Assert.Equal(new[] { pay1.Id, pay2.Id }.Order(), report.DismissalReasons[0].JobIds.Order());
        Assert.Equal([("ANOTHER_OFFER", "Took another offer", 1), (null, "No reason given", 1)], report.ClosingReasons.Select(reason => (reason.Code, reason.Label, reason.Count)));
        Assert.Equal([offered.Id], report.ClosingReasons[0].JobIds);
    }

    [Fact]
    public async Task TheReconciliation_FindsAMoveWithoutItsAuditEvent_AndAnEventWithoutItsMove_AndCountsTheEventsOfDeletedApplicationsApart()
    {
        var checkedJob = await JobAsync("Contoso");
        var application = await MovedAsync(checkedJob, [ApplicationStatus.MATCHED, ApplicationStatus.SHORTLISTED, ApplicationStatus.RESUME_PREPARED, ApplicationStatus.SHORTLISTED], audited: false);
        // Every move audited but the second move to SHORTLISTED; and an event of a move the history does not hold.
        foreach (var audited in application.History.Skip(1).Take(3)) Audit(application.Id, audited.To, audited.At);
        Audit(application.Id, ApplicationStatus.APPLIED, T0.AddDays(5));
        await MovedAsync(await JobAsync("Fabrikam"), ToApplied);
        // Out of the range: neither checked nor counted.
        await MovedAsync(await JobAsync("Northwind", day: -200), [ApplicationStatus.MATCHED], audited: false);
        Audit(Guid.NewGuid(), ApplicationStatus.MATCHED, T0);

        var reconciliation = (await Service().GetAsync(null, null, None)).Reconciliation;

        Assert.Equal((2, 4 + ToApplied.Length, 4 + ToApplied.Length), (reconciliation.Applications, reconciliation.Moves, reconciliation.Events));
        var move = Assert.Single(reconciliation.MovesWithoutEvent);
        Assert.Equal((application.Id, checkedJob.Id, "RESUME_PREPARED", "SHORTLISTED", application.History[^1].At), (move.ApplicationId, move.JobId, move.From, move.To, move.At));
        Assert.Equal(("APPLIED", T0.AddDays(5).AddMilliseconds(3)), (Assert.Single(reconciliation.EventsWithoutMove).To, reconciliation.EventsWithoutMove[0].At));
        Assert.Equal((1, 1, 1), (reconciliation.MovesWithoutEventCount, reconciliation.EventsWithoutMoveCount, reconciliation.EventsOfApplicationsNoLongerStored));
    }

    [Fact]
    public async Task TheMovesTheAppMakes_AreEachInTheAuditLog_SoThatTheyReconcile()
    {
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var created = await new JobService(jobs, applications, audit, NullLogger<JobService>.Instance)
            .CreateAsync("Backend Engineer", "Contoso", "Berlin, Germany", "Greenhouse", null, "C#", User, None);
        var service = new ApplicationService(applications, audit, NullLogger<ApplicationService>.Instance);
        var application = (await applications.ListAsync(None)).Single();
        application = await service.TryAdvanceAsync(application, ApplicationStatus.MATCHED, "Matched.", User, None);
        await service.TransitionAsync(application.Id, ApplicationStatus.SHORTLISTED, "On the board.", User, None);
        await service.TransitionAsync(application.Id, ApplicationStatus.CLOSED, "Not for me.", User, None);

        var report = await Service().GetAsync(created.CreatedAt.AddMinutes(-1), created.CreatedAt.AddMinutes(1), None);

        Assert.Equal((1, 3, 3, 0, 0), (report.Reconciliation.Applications, report.Reconciliation.Moves, report.Reconciliation.Events,
            report.Reconciliation.MovesWithoutEventCount, report.Reconciliation.EventsWithoutMoveCount));
    }

    private sealed class RecordingDemand : ISkillDemandSource
    {
        public (DateTimeOffset? From, DateTimeOffset? To) Asked { get; private set; }

        public Task<SkillDemandReport> SkillDemandAsync(CancellationToken cancellationToken, DateTimeOffset? from = null, DateTimeOffset? to = null)
        {
            Asked = (from, to);
            return Task.FromResult(new SkillDemandReport(0, 0, [], [], []));
        }
    }
}
