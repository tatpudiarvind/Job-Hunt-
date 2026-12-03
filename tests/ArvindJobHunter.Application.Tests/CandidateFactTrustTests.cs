using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

public sealed class AutoVerifiedFactMigrationTests
{
    private static readonly Guid User = Guid.Parse("7b0f6f0e-2a55-4c6b-9d59-0d6f1f4b9a10");
    private static readonly DateTimeOffset Earlier = new(2026, 10, 20, 8, 0, 0, TimeSpan.Zero);

    private readonly ResumeImportTestKit.InMemoryRepository<CandidateFact> facts = new(f => f.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();
    private readonly RecordingBackup backup = new();
    private readonly AutoVerifiedFactMigration migration;

    public AutoVerifiedFactMigrationTests()
    {
        migration = new AutoVerifiedFactMigration(facts, auditStore, backup, new AuditService(auditStore, NullLogger<AuditService>.Instance), NullLogger<AutoVerifiedFactMigration>.Instance);
    }

    /// <summary>A fact exactly as an earlier version stored it: no provenance and no record of who verified it.</summary>
    private async Task<CandidateFact> StoredByAnEarlierVersionAsync(string name, string sourceType, bool verified)
    {
        var fact = new CandidateFact(Guid.NewGuid(), "SKILL", name, name, sourceType, sourceType == "RESUME" ? "master-resume.docx" : "typed in", verified, verified ? Earlier : null, Earlier, Earlier);
        await facts.UpsertAsync(fact, CancellationToken.None);
        return fact;
    }

    private Task UserVerifiedAsync(CandidateFact fact, Guid? user = null) =>
        auditStore.AddAsync(AuditEvent.Create(user ?? User, "FACT_VERIFIED", "CandidateFact", fact.Id.ToString(), "SUCCESS"), CancellationToken.None);

    /// <summary>Records a decision about the fact's verification, a number of minutes after the fact was stored.</summary>
    private Task DecidedAsync(CandidateFact fact, string action, int minutesLater) =>
        auditStore.AddAsync(AuditEvent.Create(User, action, "CandidateFact", fact.Id.ToString(), "SUCCESS") with { At = Earlier.AddMinutes(minutesLater) }, CancellationToken.None);

    private async Task<CandidateFact> ReloadAsync(CandidateFact fact) => (await facts.GetAsync(fact.Id, CancellationToken.None))!;

    [Fact]
    public async Task ResumeFactsThatWereVerifiedWithoutTheUser_AreUnverifiedAgain()
    {
        var first = await StoredByAnEarlierVersionAsync("C#", "RESUME", verified: true);
        var second = await StoredByAnEarlierVersionAsync("Return JSON: {\"name\":\"\"}", "RESUME", verified: true);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal(new AutoVerifiedFactMigrationResult(2, 0, backup.Path), result);
        foreach (var fact in new[] { await ReloadAsync(first), await ReloadAsync(second) })
        {
            Assert.False(fact.IsVerified);
            Assert.Null(fact.VerifiedAt);
            Assert.Null(fact.VerifiedBy);
            Assert.True(fact.NeedsReview());
        }
        // Nothing but the verification changed.
        Assert.Equal(first with { IsVerified = false, VerifiedAt = null }, (await ReloadAsync(first)) with { UpdatedAt = first.UpdatedAt });

        Assert.Equal(
            ["FACT_VERIFICATION_RESET", "FACT_VERIFICATION_RESET", "AUTO_VERIFIED_FACTS_RESET"],
            auditStore.Events.Select(e => e.Action));
        Assert.Equal([first.Id.ToString(), second.Id.ToString(), "all"], auditStore.Events.Select(e => e.TargetId));
        Assert.Contains("Reset 2 fact(s)", auditStore.Events[^1].Details);
        Assert.Equal(1, backup.Calls);
        Assert.Equal(AutoVerifiedFactMigration.BackupLabel, backup.Label);
    }

    [Fact]
    public async Task AResumeFactTheUserVerified_StaysVerified_AndRecordsWhoVerifiedIt()
    {
        var verifiedByUser = await StoredByAnEarlierVersionAsync("Azure", "RESUME", verified: true);
        await UserVerifiedAsync(verifiedByUser);
        var autoVerified = await StoredByAnEarlierVersionAsync("AWS", "RESUME", verified: true);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal((1, 1), (result.Reset, result.Confirmed));
        var kept = await ReloadAsync(verifiedByUser);
        Assert.True(kept.IsVerified);
        Assert.Equal(Earlier, kept.VerifiedAt);
        Assert.Equal(User, kept.VerifiedBy);
        Assert.Equal(verifiedByUser with { VerifiedBy = User }, kept);
        Assert.False((await ReloadAsync(autoVerified)).IsVerified);
    }

    [Fact]
    public async Task OnlyASuccessfulVerificationOfThatVeryFact_CountsAsTheUsersDecision()
    {
        // Events that look similar but are not the user verifying this fact: another fact was unverified, an event
        // for a different kind of target carries the same id, and a verification attempt did not succeed.
        var other = await StoredByAnEarlierVersionAsync("Kafka", "RESUME", verified: false);
        await auditStore.AddAsync(AuditEvent.Create(User, "FACT_INVALIDATED", "CandidateFact", other.Id.ToString(), "SUCCESS"), CancellationToken.None);
        var autoVerified = await StoredByAnEarlierVersionAsync("Kafka", "RESUME", verified: true);
        await auditStore.AddAsync(AuditEvent.Create(User, "FACT_VERIFIED", "Job", autoVerified.Id.ToString(), "SUCCESS"), CancellationToken.None);
        await auditStore.AddAsync(AuditEvent.Create(User, "FACT_VERIFIED", "CandidateFact", autoVerified.Id.ToString(), "BLOCKED"), CancellationToken.None);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal((1, 0), (result.Reset, result.Confirmed));
        Assert.False((await ReloadAsync(autoVerified)).IsVerified);
        Assert.Equal(other, await ReloadAsync(other));
    }

    [Theory]
    [InlineData("FACT_INVALIDATED")]
    [InlineData("FACT_VALUE_REPLACED")]
    [InlineData("FACT_EDITED")]
    [InlineData("FACT_VERIFICATION_RESET")]
    public async Task AVerificationThatWasWithdrawnLater_IsNotTheUsersDecisionAnyMore(string withdrawnBy)
    {
        // The user verified the fact and the verification was withdrawn afterwards. Reading the resume again, an
        // earlier version then marked the fact verified on its own.
        var fact = await StoredByAnEarlierVersionAsync("Azure", "RESUME", verified: true);
        await DecidedAsync(fact, "FACT_VERIFIED", minutesLater: 1);
        await DecidedAsync(fact, withdrawnBy, minutesLater: 2);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal((1, 0), (result.Reset, result.Confirmed));
        var reset = await ReloadAsync(fact);
        Assert.False(reset.IsVerified);
        Assert.Null(reset.VerifiedBy);
    }

    [Fact]
    public async Task TheLatestDecisionCounts_InWhateverOrderTheAuditTrailHoldsThem()
    {
        var fact = await StoredByAnEarlierVersionAsync("Azure", "RESUME", verified: true);
        // Out of order, as an audit trail put together from two exports can be.
        await DecidedAsync(fact, "FACT_VERIFIED", minutesLater: 3);
        await DecidedAsync(fact, "FACT_INVALIDATED", minutesLater: 2);
        await DecidedAsync(fact, "FACT_VERIFIED", minutesLater: 1);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal((0, 1), (result.Reset, result.Confirmed));
        var kept = await ReloadAsync(fact);
        Assert.True(kept.IsTrusted());
        Assert.Equal(User, kept.VerifiedBy);
        // Nothing was decided here, so nothing is added to the audit trail.
        Assert.Equal(3, auditStore.Events.Count);
    }

    [Fact]
    public async Task FactsTheUserTypedIn_AndUnverifiedFacts_AreNeverTouched()
    {
        var manualVerified = await StoredByAnEarlierVersionAsync("Leadership", "MANUAL", verified: true);
        var manualUnverified = await StoredByAnEarlierVersionAsync("Negotiation", "MANUAL", verified: false);
        var resumeUnverified = await StoredByAnEarlierVersionAsync("Docker", "RESUME", verified: false);
        var writesBefore = facts.Writes;

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal(new AutoVerifiedFactMigrationResult(0, 0, null), result);
        Assert.Equal(writesBefore, facts.Writes);
        Assert.Equal([manualVerified, manualUnverified, resumeUnverified], await facts.ListAsync(CancellationToken.None));
        Assert.Empty(auditStore.Events);
        Assert.Equal(0, backup.Calls);
    }

    [Fact]
    public async Task RunningItAgain_ChangesNothing()
    {
        var autoVerified = await StoredByAnEarlierVersionAsync("C#", "RESUME", verified: true);
        var verifiedByUser = await StoredByAnEarlierVersionAsync("Azure", "RESUME", verified: true);
        await UserVerifiedAsync(verifiedByUser);
        await migration.RunAsync(LocalUser.Id, CancellationToken.None);
        var afterFirst = await facts.ListAsync(CancellationToken.None);
        var eventsAfterFirst = auditStore.Events.Count;
        var writesAfterFirst = facts.Writes;

        var second = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal(new AutoVerifiedFactMigrationResult(0, 0, null), second);
        Assert.Equal(afterFirst, await facts.ListAsync(CancellationToken.None));
        Assert.Equal(eventsAfterFirst, auditStore.Events.Count);
        Assert.Equal(writesAfterFirst, facts.Writes);
        Assert.Equal(1, backup.Calls);
        Assert.False((await ReloadAsync(autoVerified)).IsVerified);
    }

    [Fact]
    public async Task AFactVerifiedThroughTheUsersAction_SurvivesEvenWithoutAnAuditTrail()
    {
        // Verified in this version: the fact names its verifier, so a lost or trimmed audit trail cannot undo it.
        var service = new CandidateFactService(facts, new AuditService(new ResumeImportTestKit.RecordingAuditStore(), NullLogger<AuditService>.Instance), NullLogger<CandidateFactService>.Instance);
        var imported = await service.AddImportedAsync("SKILL", "Terraform", "Terraform", CandidateFact.ResumeSource,
            FactProvenance.Create("resume.docx", new string('a', 64), "Skills", 3, "Terraform", FactProvenance.Heuristic, null, null, Earlier), User, CancellationToken.None);
        await service.SetVerificationAsync(imported.Id, true, User, CancellationToken.None);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal(new AutoVerifiedFactMigrationResult(0, 0, null), result);
        Assert.True((await ReloadAsync(imported)).IsVerified);
        Assert.Empty(auditStore.Events);
    }

    [Fact]
    public async Task ADocumentFactVerifiedWithoutNamingAUser_IsReset_WhicheverVersionWroteIt()
    {
        // What a future defect would produce: an imported fact switched to verified with no user behind it.
        var source = FactProvenance.Create("resume.docx", new string('b', 64), "Skills", 3, "Rust", FactProvenance.Llm, "OpenAI", "gpt-4o-mini", Earlier);
        var fact = CandidateFact.CreateImported("SKILL", "Rust", "Rust", CandidateFact.ResumeSource, source).SetVerification(true);
        await facts.UpsertAsync(fact, CancellationToken.None);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal(1, result.Reset);
        var reset = await ReloadAsync(fact);
        Assert.False(reset.IsVerified);
        Assert.Equal(fact.Provenance, reset.Provenance);
    }

    [Fact]
    public async Task WithNoFactsAtAll_NothingHappens()
    {
        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal(new AutoVerifiedFactMigrationResult(0, 0, null), result);
        Assert.Equal(0, backup.Calls);
        Assert.Empty(auditStore.Events);
    }

    private sealed class RecordingBackup : ICandidateFactBackup
    {
        public int Calls { get; private set; }
        public string? Label { get; private set; }
        public string Path => "backups/pre-fact-review/candidate-facts.json";

        public Task<string?> CreateAsync(string label, CancellationToken cancellationToken)
        {
            Calls++;
            Label = label;
            return Task.FromResult<string?>(Path);
        }
    }
}

public sealed class CandidateFactServiceTests
{
    private static readonly Guid User = Guid.Parse("7b0f6f0e-2a55-4c6b-9d59-0d6f1f4b9a10");
    private static readonly FactProvenance Source =
        FactProvenance.Create("resume.docx", new string('c', 64), "Skills", 3, "C#, Azure", FactProvenance.Heuristic, null, null, new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));

    private readonly ResumeImportTestKit.InMemoryRepository<CandidateFact> facts = new(f => f.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();
    private readonly CandidateFactService service;

    public CandidateFactServiceTests()
    {
        service = new CandidateFactService(facts, new AuditService(auditStore, NullLogger<AuditService>.Instance), NullLogger<CandidateFactService>.Instance);
    }

    private IEnumerable<string> Actions => auditStore.Events.Select(e => e.Action);

    [Fact]
    public async Task AddAsync_AndAddImportedAsync_StoreUnverifiedFacts()
    {
        var manual = await service.AddAsync("SKILL", "Leadership", "Led a team", "typed in", User, CancellationToken.None);
        var imported = await service.AddImportedAsync("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source, User, CancellationToken.None);

        Assert.False(manual.IsVerified);
        Assert.False(imported.IsVerified);
        Assert.Empty(await service.ListVerifiedAsync(CancellationToken.None));
        Assert.Equal(1, await service.CountNeedingReviewAsync(CancellationToken.None));
        Assert.Equal(["FACT_CREATED", "FACT_CREATED"], Actions);
        Assert.Contains("imported from resume.docx; unverified", auditStore.Events[1].Details);
        Assert.Equal(User, auditStore.Events[1].UserId);
    }

    [Fact]
    public async Task ADocumentFactMarkedVerifiedWithoutAUser_IsNotUsed_WhetherOrNotTheMigrationHasRun()
    {
        // Exactly what an earlier version stored: a fact it read from a resume, and one the user typed in and verified.
        var at = new DateTimeOffset(2026, 10, 20, 8, 0, 0, TimeSpan.Zero);
        var autoVerified = new CandidateFact(Guid.NewGuid(), "SKILL", "Azure", "Azure", "RESUME", "master-resume.docx", true, at, at, at);
        var typedIn = new CandidateFact(Guid.NewGuid(), "SKILL", "Leadership", "Led a team", "MANUAL", "typed in", true, at, at, at);
        await facts.UpsertAsync(autoVerified, CancellationToken.None);
        await facts.UpsertAsync(typedIn, CancellationToken.None);

        Assert.Equal([typedIn.Id], (await service.ListVerifiedAsync(CancellationToken.None)).Select(f => f.Id));
        Assert.Equal(1, await service.CountNeedingReviewAsync(CancellationToken.None));

        // The API shows the fact as the application treats it.
        var shown = autoVerified.ToResponse();
        Assert.False(shown.IsVerified);
        Assert.Null(shown.VerifiedAt);
        Assert.True(shown.NeedsReview);
        Assert.True(typedIn.ToResponse().IsVerified);
        Assert.Equal(at, typedIn.ToResponse().VerifiedAt);

        // Only the user's own verification makes it usable.
        await service.SetVerificationAsync(autoVerified.Id, true, User, CancellationToken.None);

        Assert.Equal([autoVerified.Id, typedIn.Id], (await service.ListVerifiedAsync(CancellationToken.None)).Select(f => f.Id));
        Assert.Equal(0, await service.CountNeedingReviewAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SetVerificationAsync_IsTheUsersDecision_RecordedOnTheFactAndInTheAuditTrail()
    {
        var imported = await service.AddImportedAsync("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source, User, CancellationToken.None);

        var verified = await service.SetVerificationAsync(imported.Id, true, User, CancellationToken.None);

        Assert.True(verified!.IsVerified);
        Assert.Equal(User, verified.VerifiedBy);
        Assert.Equal([imported.Id], (await service.ListVerifiedAsync(CancellationToken.None)).Select(f => f.Id));
        Assert.Equal(0, await service.CountNeedingReviewAsync(CancellationToken.None));
        var entry = auditStore.Events[^1];
        Assert.Equal(("FACT_VERIFIED", "CandidateFact", imported.Id.ToString(), User), (entry.Action, entry.TargetType, entry.TargetId, entry.UserId));

        var withdrawn = await service.SetVerificationAsync(imported.Id, false, User, CancellationToken.None);

        Assert.False(withdrawn!.IsVerified);
        Assert.Null(withdrawn.VerifiedBy);
        Assert.Equal("FACT_INVALIDATED", auditStore.Events[^1].Action);
        Assert.Null(await service.SetVerificationAsync(Guid.NewGuid(), true, User, CancellationToken.None));
    }

    [Fact]
    public async Task AddSourceAsync_RecordsEvidenceOnce_WithoutTouchingVerification()
    {
        var manual = await service.AddAsync("SKILL", "C#", "C#", "typed in", User, CancellationToken.None);
        await service.SetVerificationAsync(manual.Id, true, User, CancellationToken.None);

        var first = await service.AddSourceAsync(manual.Id, Source, User, CancellationToken.None);
        var writes = facts.Writes;
        var again = await service.AddSourceAsync(manual.Id, Source, User, CancellationToken.None);

        Assert.True(first!.IsVerified);
        Assert.Single(first.Provenance);
        Assert.Equal(first, again);
        Assert.Equal(writes, facts.Writes);
        Assert.Single(Actions, action => action == "FACT_SOURCE_ADDED");
        Assert.Null(await service.AddSourceAsync(Guid.NewGuid(), Source, User, CancellationToken.None));
    }

    [Fact]
    public async Task ReplaceValueFromSourceAsync_WithdrawsVerification_AndLeavesTheFactWaitingForReview()
    {
        var manual = await service.AddAsync("SKILL", "Kubernetes", "3 years in production", "typed in", User, CancellationToken.None);
        await service.SetVerificationAsync(manual.Id, true, User, CancellationToken.None);

        var replaced = await service.ReplaceValueFromSourceAsync(manual.Id, "Kubernetes", CandidateFact.ResumeSource, Source, User, CancellationToken.None);

        Assert.Equal("Kubernetes", replaced!.Value);
        Assert.False(replaced.IsVerified);
        Assert.Empty(await service.ListVerifiedAsync(CancellationToken.None));
        Assert.Equal(1, await service.CountNeedingReviewAsync(CancellationToken.None));
        Assert.Equal("FACT_VALUE_REPLACED", auditStore.Events[^1].Action);
        Assert.Contains("verification withdrawn", auditStore.Events[^1].Details);
    }

    [Fact]
    public async Task EditAsync_RewordsTheFact_WithdrawsItsVerification_AndRecordsWhoDidIt()
    {
        var imported = await service.AddImportedAsync("EXPERIENCE", "Engineer at Contoso", "Engineer at Contoso", CandidateFact.ResumeSource, Source, User, CancellationToken.None);
        await service.SetVerificationAsync(imported.Id, true, User, CancellationToken.None);

        var edited = await service.EditAsync(imported.Id, "Senior Engineer at Contoso", "Senior Engineer at Contoso", User, CancellationToken.None);

        Assert.Equal("Senior Engineer at Contoso", edited!.Name);
        Assert.False(edited.IsVerified);
        Assert.Null(edited.VerifiedBy);
        Assert.Equal(edited, await facts.GetAsync(imported.Id, CancellationToken.None));
        // The reworded fact is used nowhere until the user verifies the new wording.
        Assert.Empty(await service.ListVerifiedAsync(CancellationToken.None));
        Assert.Equal(1, await service.CountNeedingReviewAsync(CancellationToken.None));
        var entry = auditStore.Events[^1];
        Assert.Equal(("FACT_EDITED", "CandidateFact", imported.Id.ToString(), User), (entry.Action, entry.TargetType, entry.TargetId, entry.UserId));
        Assert.Equal("EXPERIENCE:Engineer at Contoso -> Senior Engineer at Contoso; verification withdrawn", entry.Details);

        var verifiedAgain = await service.SetVerificationAsync(imported.Id, true, User, CancellationToken.None);
        Assert.True(verifiedAgain!.IsTrusted());
        Assert.Equal("Senior Engineer at Contoso", Assert.Single(await service.ListVerifiedAsync(CancellationToken.None)).Name);
    }

    [Fact]
    public async Task EditAsync_WithTheSameWording_WritesNothing_AndAnUnknownFactIsNotFound()
    {
        var manual = await service.AddAsync("SKILL", "C#", "C#", "typed in", User, CancellationToken.None);
        var verified = await service.SetVerificationAsync(manual.Id, true, User, CancellationToken.None);
        var (writes, events) = (facts.Writes, auditStore.Events.Count);

        var same = await service.EditAsync(manual.Id, " C# ", "C#", User, CancellationToken.None);

        Assert.Equal(verified, same);
        Assert.True(same!.IsTrusted());
        Assert.Equal((writes, events), (facts.Writes, auditStore.Events.Count));
        Assert.Null(await service.EditAsync(Guid.NewGuid(), "C#", "C#", User, CancellationToken.None));
    }

    [Fact]
    public async Task EditAsync_OfAnUnverifiedFact_SaysThatItWasUnverified()
    {
        var manual = await service.AddAsync("SKILL", "Kubernets", "Kubernets", "typed in", User, CancellationToken.None);

        var edited = await service.EditAsync(manual.Id, "Kubernetes", "Kubernetes", User, CancellationToken.None);

        Assert.False(edited!.IsVerified);
        Assert.Equal("SKILL:Kubernets -> Kubernetes; unverified", auditStore.Events[^1].Details);
    }

    [Fact]
    public async Task MergeAsync_KeepsOneFact_WithTheOthersDocuments_AndItsOwnWordingAndVerification()
    {
        var kept = await service.AddAsync("SKILL", "REST APIs", "Designed REST APIs", "Performance review 2025", User, CancellationToken.None);
        await service.SetVerificationAsync(kept.Id, true, User, CancellationToken.None);
        var other = await service.AddImportedAsync("SKILL", "REST API", "REST API", CandidateFact.ResumeSource, Source, User, CancellationToken.None);

        var merged = await service.MergeAsync(kept.Id, other.Id, User, CancellationToken.None);

        Assert.Equal((kept.Id, "REST APIs", "Designed REST APIs"), (merged!.Id, merged.Name, merged.Value));
        Assert.True(merged.IsTrusted());
        Assert.Equal(Source, Assert.Single(merged.Provenance));
        Assert.Equal(merged, Assert.Single(await facts.ListAsync(CancellationToken.None)));
        var entry = auditStore.Events[^1];
        Assert.Equal(("FACT_MERGED", "CandidateFact", kept.Id.ToString(), User), (entry.Action, entry.TargetType, entry.TargetId, entry.UserId));
        Assert.Equal("SKILL:REST API; unverified; read from resume.docx, paragraph 4 -> merged into SKILL:REST APIs, which stays verified; 1 source(s) added", entry.Details);
    }

    [Fact]
    public async Task MergeAsync_NeverVerifies_EvenWhenTheRemovedFactWasVerified()
    {
        var kept = await service.AddImportedAsync("SKILL", "Angular", "Angular", CandidateFact.ResumeSource, Source, User, CancellationToken.None);
        var other = await service.AddAsync("SKILL", "Angular 17", "Angular 17", "Performance review 2025", User, CancellationToken.None);
        await service.SetVerificationAsync(other.Id, true, User, CancellationToken.None);

        var merged = await service.MergeAsync(kept.Id, other.Id, User, CancellationToken.None);

        Assert.False(merged!.IsVerified);
        Assert.Null(merged.VerifiedBy);
        Assert.Empty(await service.ListVerifiedAsync(CancellationToken.None));
        Assert.Equal(1, await service.CountNeedingReviewAsync(CancellationToken.None));
        Assert.Single(Actions, action => action == "FACT_VERIFIED");
        Assert.Equal("SKILL:Angular 17; verified; typed in; source: Performance review 2025 -> merged into SKILL:Angular, which stays unverified; 0 source(s) added",
            auditStore.Events[^1].Details);
    }

    [Fact]
    public async Task MergeAsync_RefusesTheFactItselfAndAnotherType_WithoutChangingAnything_AndAnUnknownFactIsNotFound()
    {
        var skill = await service.AddAsync("SKILL", "Azure", "Azure", "typed in", User, CancellationToken.None);
        var certification = await service.AddAsync("CERTIFICATION", "Azure", "AZ-204", "typed in", User, CancellationToken.None);
        var (writes, events) = (facts.Writes, auditStore.Events.Count);

        await Assert.ThrowsAsync<FactMergeException>(() => service.MergeAsync(skill.Id, skill.Id, User, CancellationToken.None));
        var refused = await Assert.ThrowsAsync<FactMergeException>(() => service.MergeAsync(skill.Id, certification.Id, User, CancellationToken.None));
        Assert.Equal("Only facts of one type can be merged: “Azure” is SKILL and “Azure” is CERTIFICATION.", refused.Message);
        Assert.Null(await service.MergeAsync(skill.Id, Guid.NewGuid(), User, CancellationToken.None));
        Assert.Null(await service.MergeAsync(Guid.NewGuid(), skill.Id, User, CancellationToken.None));

        Assert.Equal((writes, events), (facts.Writes, auditStore.Events.Count));
        Assert.Equal(2, (await facts.ListAsync(CancellationToken.None)).Count);
    }

    [Fact]
    public async Task DeleteAsync_KeepsInTheAuditTrailWhatTheFactSaid_WhetherItWasVerified_AndWhereItCameFrom()
    {
        var imported = await service.AddImportedAsync("SKILL", "C#", "C#", CandidateFact.ResumeSource, Source, User, CancellationToken.None);
        await service.SetVerificationAsync(imported.Id, true, User, CancellationToken.None);
        var longName = new string('x', 1000);
        var typedIn = await service.AddAsync("ACHIEVEMENT", longName, longName, "typed in", User, CancellationToken.None);

        Assert.True(await service.DeleteAsync(imported.Id, User, CancellationToken.None));
        var entry = auditStore.Events[^1];
        Assert.Equal(("FACT_DELETED", imported.Id.ToString(), User), (entry.Action, entry.TargetId, entry.UserId));
        Assert.Equal("SKILL:C#; verified; read from resume.docx, paragraph 4", entry.Details);

        Assert.True(await service.DeleteAsync(typedIn.Id, User, CancellationToken.None));
        Assert.Equal(600, auditStore.Events[^1].Details!.Length);
        Assert.EndsWith("…", auditStore.Events[^1].Details);

        var count = auditStore.Events.Count;
        Assert.False(await service.DeleteAsync(imported.Id, User, CancellationToken.None));
        Assert.Equal(count, auditStore.Events.Count);
    }
}

public sealed class SimilarFactsTests
{
    [Theory]
    [InlineData("Angular", "Angular 17")]
    [InlineData("Angular", "Angular 17 (LTS)")]
    [InlineData("Java 8", "Java 17")]
    [InlineData("Python", "Python 3.12")]
    [InlineData("Terraform", "Terraform v1.5")]
    [InlineData("C#", "C# (.NET)")]
    [InlineData("REST API", "REST APIs")]
    [InlineData("Kubernetes", "kubernetes.")]
    [InlineData("Azure  DevOps", "azure devops")]
    [InlineData("Led a team of five engineers at Contoso", "Led a team of five engineers at Contoso.")]
    public void TheSameWords_OnceCaseSpacingAPluralAndAVersionOrANoteAtTheEndAreSetAside_MaySayTheSame(string first, string second)
    {
        Assert.True(SimilarFacts.Similar(first, second));
        Assert.True(SimilarFacts.Similar(second, first));
    }

    [Theory]
    [InlineData("Azure", "Azure DevOps")]
    [InlineData("SQL", "SQL Server")]
    [InlineData("GitHub", "GitHub Actions")]
    [InlineData("ASP.NET", "ASP.NET Core")]
    [InlineData("Java", "JavaScript")]
    [InlineData("C", "C#")]
    [InlineData("C", "C++")]
    [InlineData("Go", "Google")]
    [InlineData("17", "Angular 17")]
    // A name of more than four words is a sentence: a number at its end is part of what it says.
    [InlineData("Engineer at Contoso from 2019 to 2021", "Engineer at Contoso from 2019 to 2023")]
    [InlineData("", "C#")]
    [InlineData("   ", " ")]
    public void OtherWords_AreAnotherClaim(string first, string second)
    {
        Assert.False(SimilarFacts.Similar(first, second));
        Assert.False(SimilarFacts.Similar(second, first));
    }

    [Fact]
    public void Find_PairsFactsOfOneTypeOnly_EachPairOnce()
    {
        var angular = CandidateFact.Create("SKILL", "Angular", "Angular", "typed in");
        var angular17 = CandidateFact.Create("SKILL", "Angular 17", "Angular 17", "resume.docx", CandidateFact.ResumeSource);
        var course = CandidateFact.Create("CERTIFICATION", "Angular", "Angular course", "typed in");
        var azure = CandidateFact.Create("SKILL", "Azure", "Azure", "typed in");
        var azureDevOps = CandidateFact.Create("SKILL", "Azure DevOps", "Azure DevOps", "typed in");

        var pair = Assert.Single(SimilarFacts.Find([angular, angular17, course, azure, azureDevOps]));

        Assert.Equal((angular.Id, angular17.Id), (pair.First.Id, pair.Second.Id));
    }
}
