using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// A reason for dismissing a job or for an application that closed is the user's to give, from a short list, and is
/// audited without the note. The role a job's title matched is recorded as it stood.
/// </summary>
public sealed class OutcomeReasonServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid User = Guid.NewGuid();
    private readonly ResumeImportTestKit.InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();

    private AuditService Audit => new(auditStore, NullLogger<AuditService>.Instance);
    private ApplicationService Applications() => new(applications, Audit, NullLogger<ApplicationService>.Instance);
    private JobService Jobs() => new(jobs, applications, Audit, NullLogger<JobService>.Instance);

    private async Task<JobApplication> ApplicationAtAsync(params ApplicationStatus[] path)
    {
        var application = JobApplication.Create(Guid.NewGuid(), ApplicationStatus.APPROVED);
        foreach (var status in path) application = application.TransitionTo(status, "test");
        await applications.UpsertAsync(application, None);
        return application;
    }

    [Fact]
    public async Task AClosedApplication_TakesAReason_AuditedWithoutTheNote_AndNoReasonForgetsIt()
    {
        var application = await ApplicationAtAsync(ApplicationStatus.APPLIED, ApplicationStatus.REJECTED);

        var given = (await Applications().SetClosingReasonAsync(application.Id, "no_reason_given", "  The recruiter called.  ", User, None))!;

        Assert.Equal(("NO_REASON_GIVEN", "The recruiter called.", ApplicationStatus.REJECTED), (given.ClosingReason!.Code, given.ClosingReason.Note, given.Status));
        Assert.Equal(application.History, given.History);
        var audited = Assert.Single(auditStore.Events);
        Assert.Equal(("APPLICATION_CLOSING_REASON_SET", "NO_REASON_GIVEN", "REJECTED: NO_REASON_GIVEN; note recorded"), (audited.Action, audited.Outcome, audited.Details));

        var cleared = (await Applications().SetClosingReasonAsync(application.Id, null, null, User, None))!;
        Assert.Null(cleared.ClosingReason);
        Assert.Equal("APPLICATION_CLOSING_REASON_CLEARED", auditStore.Events[^1].Action);
    }

    [Fact]
    public async Task AnOpenApplication_AnUnknownReason_OrANoteWithoutAReason_IsRefused_AndNothingIsWritten()
    {
        var open = await ApplicationAtAsync(ApplicationStatus.APPLIED);
        var closed = await ApplicationAtAsync(ApplicationStatus.WITHDRAWN);
        var writes = applications.Writes;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Applications().SetClosingReasonAsync(open.Id, "PAY", null, User, None));
        Assert.Equal("code", (await Assert.ThrowsAsync<ArgumentException>(() => Applications().SetClosingReasonAsync(closed.Id, "DUPLICATE", null, User, None))).ParamName);
        Assert.Equal("note", (await Assert.ThrowsAsync<ArgumentException>(() => Applications().SetClosingReasonAsync(closed.Id, null, "Why not", User, None))).ParamName);

        Assert.Equal(writes, applications.Writes);
        Assert.Empty(auditStore.Events);
        Assert.Null(await Applications().SetClosingReasonAsync(Guid.NewGuid(), "PAY", null, User, None));
    }

    [Fact]
    public async Task AJobDismissedWithAnUnknownReason_OrANoteWithoutAReason_StaysAsItWas()
    {
        var job = Job.Create("Engineer", "Contoso", "Berlin", "MANUAL", null, "C# role");
        await jobs.UpsertAsync(job, None);

        await Assert.ThrowsAsync<ArgumentException>(() => Jobs().DismissAsync(job.Id, User, None, "NO_RESPONSE"));
        Assert.Equal("note", (await Assert.ThrowsAsync<ArgumentException>(() => Jobs().DismissAsync(job.Id, User, None, null, "Not for me"))).ParamName);

        Assert.Equal(JobStatus.DISCOVERED, (await jobs.GetAsync(job.Id, None))!.Status);
        Assert.Empty(auditStore.Events);
        var dismissed = (await Jobs().DismissAsync(job.Id, User, None))!;
        Assert.Equal((JobStatus.DISMISSED, (OutcomeReason?)null, (string?)null), (dismissed.Status, dismissed.Dismissal, Assert.Single(auditStore.Events).Details));
    }

    [Fact]
    public void TheRoleFamily_IsTheOneWhoseNameOrAliasTheTitleMatched_AndNoneWithoutAMatch()
    {
        IReadOnlyList<RoleFamily> families =
        [
            new() { Name = "Backend Engineer", Aliases = ["API Engineer"] },
            new() { Name = ".NET Developer", Aliases = ["C# Developer"] }
        ];
        JobMatch MatchOn(string? term, int points) => new(70, [], [], "", DateTimeOffset.UtcNow, new JobFitBreakdown(2,
            [new JobFitComponent(JobFitComponents.Role, "Role", 25, points, "", term is null ? [] : [term], [])], 100, []));

        Assert.Equal(".NET Developer", RoleFamilyMatch.FamilyOf("c# developer", families));
        Assert.Equal("Backend Engineer", RoleFamilyMatch.FamilyOf(MatchOn("Backend Engineer", 25), families));
        Assert.Equal("Backend Engineer", RoleFamilyMatch.FamilyOf(MatchOn("API Engineer", 13), families));
        // The profile's current role, a title that matched nothing, and a match of an earlier version name no family.
        Assert.Null(RoleFamilyMatch.FamilyOf("Data Scientist", families));
        Assert.Null(RoleFamilyMatch.FamilyOf(MatchOn("Backend Engineer", 0), families));
        Assert.Null(RoleFamilyMatch.FamilyOf(new JobMatch(70, [], [], "", DateTimeOffset.UtcNow), families));
    }
}
