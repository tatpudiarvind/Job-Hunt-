using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>Asking for approval of resume changes while the user decides on them in another window.</summary>
public sealed class ResumeServiceTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly string master = Path.Combine(Path.GetTempPath(), $"ajh-master-{Guid.NewGuid():N}.docx");
    private readonly IRepository<ResumeVersion> resumes = new ResumeImportTestKit.InMemoryRepository<ResumeVersion>(r => r.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<ApprovalRequest> approvals = new(a => a.Id);
    private readonly ListedFacts facts = new();
    private readonly ResumeImportTestKit.InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();
    private readonly CopyingDocuments documents = new();

    public ResumeServiceTests() => File.WriteAllBytes(master, [1, 2, 3]);

    public void Dispose() => File.Delete(master);

    private ResumeService Service()
    {
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var evidence = new ResumeEvidenceCheck(resumes, new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance));
        var settings = new FixedSettings(new RuntimeSettings { Mode = ExecutionMode.DEMO });
        return new ResumeService(resumes, new ApprovalService(approvals, settings, audit, NullLogger<ApprovalService>.Instance, evidence), settings, documents,
            audit, evidence, new ApplicationService(applications, audit, NullLogger<ApplicationService>.Instance), NullLogger<ResumeService>.Instance,
            new KeptTemplate());
    }

    private async Task<ResumeVersion> TwoAcceptedChangesAsync()
    {
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "C#", "C#", "test").SetVerification(true, LocalUser.Id), None);
        var version = ResumeVersion.Propose(Guid.NewGuid(), master,
            [new ResumeChange("SUMMARY", "alpha", "first", ["CandidateFact:C#"]), new ResumeChange("SUMMARY", "beta", "second", ["CandidateFact:C#"])])
            .WithDecision("c1", ResumeChange.Accepted, DateTimeOffset.UtcNow)
            .WithDecision("c2", ResumeChange.Accepted, DateTimeOffset.UtcNow);
        await resumes.UpsertAsync(version, None);
        return version;
    }

    [Fact]
    public async Task AChangeRejectedWhileApprovalIsAskedFor_StaysRejected_AndNoApprovalCoversIt()
    {
        var version = await TwoAcceptedChangesAsync();
        // Another window rejects c2 while this one makes the copy that the template check compares with the master.
        documents.WhileCopying = () => resumes.UpdateAsync(version.Id, stored => stored.WithDecision("c2", ResumeChange.Rejected, DateTimeOffset.UtcNow), None);

        var refused = await Assert.ThrowsAsync<ApprovalViolationException>(() => Service().RequestApprovalAsync(version.Id, LocalUser.Id, None));

        var stored = (await resumes.GetAsync(version.Id, None))!;
        Assert.Equal([ResumeChange.Accepted, ResumeChange.Rejected], stored.Changes.Select(change => change.Decision));
        Assert.Null(stored.ApprovalId);
        Assert.Equal(ApprovalStatus.INVALIDATED, Assert.Single(await approvals.ListAsync(None)).Status);
        Assert.Equal("The accepted changes changed while approval was being asked for. Look at them again, then ask for approval.", refused.Message);
    }

    [Fact]
    public async Task WithoutADecisionMeanwhile_TheVersionHoldsTheApproval()
    {
        var version = await TwoAcceptedChangesAsync();

        var approval = await Service().RequestApprovalAsync(version.Id, LocalUser.Id, None);

        Assert.Equal(ApprovalStatus.PENDING, approval!.Status);
        Assert.Equal(approval.Id, (await resumes.GetAsync(version.Id, None))!.ApprovalId);
        Assert.Equal(ApprovalRequest.ComputeHash(version.PayloadForApproval()), approval.PayloadHash);
    }

    [Fact]
    public async Task ADecision_IsRecordedOntoTheVersionAsStoredNow_SoThatADecisionMadeMeanwhileStays()
    {
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "C#", "C#", "test").SetVerification(true, LocalUser.Id), None);
        var version = ResumeVersion.Propose(Guid.NewGuid(), master,
            [new ResumeChange("SUMMARY", "alpha", "first", ["CandidateFact:C#"]), new ResumeChange("SUMMARY", "beta", "second", ["CandidateFact:C#"])]);
        await resumes.UpsertAsync(version, None);
        // Another window rejects c2 while this one checks the evidence of c1 against the verified facts.
        facts.WhileListing = () => resumes.UpdateAsync(version.Id, stored => stored.WithDecision("c2", ResumeChange.Rejected, DateTimeOffset.UtcNow), None);

        var decided = await Service().DecideAsync(version.Id, "c1", ResumeChange.Accepted, LocalUser.Id, None);

        Assert.Equal([ResumeChange.Accepted, ResumeChange.Rejected], decided!.Changes.Select(change => change.Decision));
        Assert.Equal([ResumeChange.Accepted, ResumeChange.Rejected], (await resumes.GetAsync(version.Id, None))!.Changes.Select(change => change.Decision));
    }

    [Fact]
    public async Task OnceTheResumeIsWritten_NoDecisionIsTaken_AndThatIsTheReasonGiven_EvenWhereItsEvidenceIsWithdrawnSince()
    {
        // C# is not verified now, so the evidence check would refuse the change too; the resume being written comes first.
        var version = ResumeVersion.Propose(Guid.NewGuid(), master, [new ResumeChange("SUMMARY", "alpha", "first", ["CandidateFact:C#"])])
            .MarkGenerated("tailored.docx");
        await resumes.UpsertAsync(version, None);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().DecideAsync(version.Id, "c1", ResumeChange.Accepted, LocalUser.Id, None));

        Assert.StartsWith("This tailored resume was already written.", refused.Message);
        Assert.Equal(ResumeChange.Proposed, (await resumes.GetAsync(version.Id, None))!.Changes[0].Decision);
    }

    /// <summary>The candidate facts, with a step a test runs while they are listed.</summary>
    private sealed class ListedFacts : IRepository<CandidateFact>
    {
        private readonly ResumeImportTestKit.InMemoryRepository<CandidateFact> inner = new(fact => fact.Id);

        public Func<Task>? WhileListing { get; set; }

        public async Task<IReadOnlyList<CandidateFact>> ListAsync(CancellationToken cancellationToken)
        {
            if (WhileListing is { } step)
            {
                WhileListing = null;
                await step();
            }

            return await inner.ListAsync(cancellationToken);
        }

        public Task<CandidateFact?> GetAsync(Guid id, CancellationToken cancellationToken) => inner.GetAsync(id, cancellationToken);

        public Task UpsertAsync(CandidateFact item, CancellationToken cancellationToken) => inner.UpsertAsync(item, cancellationToken);

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) => inner.DeleteAsync(id, cancellationToken);
    }

    private sealed class CopyingDocuments : IResumeDocumentService
    {
        public Func<Task>? WhileCopying { get; set; }

        public Task<ResumeDocument> ReadAsync(string path, CancellationToken cancellationToken) => Task.FromResult(new ResumeDocument([]));

        public async Task<ResumeChangeReport> ApplyChangesAsync(string masterPath, string outputPath, IReadOnlyList<ResumeChange> changes, CancellationToken cancellationToken)
        {
            if (WhileCopying is not null) await WhileCopying();
            return new ResumeChangeReport(outputPath, changes, []);
        }
    }

    private sealed class KeptTemplate : ITemplateFidelityChecker
    {
        public TemplateFidelityReport Compare(string masterPath, string tailoredPath) => new(true, [], 1, 1, 1, 1, [], []);
    }

    private sealed class FixedSettings(RuntimeSettings settings) : IRuntimeSettingsProvider
    {
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(settings);

        public Task SaveAsync(RuntimeSettings value, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
