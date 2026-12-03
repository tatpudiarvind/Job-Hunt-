using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>Data files written by earlier versions, read and migrated through the real JSON stores.</summary>
public sealed class CandidateFactStoreCompatibilityTests : IDisposable
{
    private const string UserId = "21d571da-d871-4a06-8e14-ac5018560c25";
    private const string AutoVerified = "0b7c1f5e-6a43-4a0e-9a53-1d2b5b8f6c11";
    private const string FalseCertification = "3d0d3f4a-8f0e-4f0b-b1a5-6b7c0b0f7a22";
    private const string VerifiedByUser = "5a1e2c3d-4b5f-4a6b-8c7d-9e0f1a2b3c33";
    private const string UnverifiedByUser = "7c8d9e0f-1a2b-4c3d-9e4f-5a6b7c8d9e44";
    private const string ManualVerified = "9e0f1a2b-3c4d-4e5f-8a6b-7c8d9e0f1a55";

    // Exactly the shape earlier versions wrote: an envelope, camel-case names, no "verifiedBy" and no "provenance".
    private static readonly string EarlierFacts = $$"""
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-10-21T09:00:00+00:00",
          "data": [
            { "id": "{{AutoVerified}}", "factType": "SKILL", "name": "C#", "value": "C#", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": true, "verifiedAt": "2026-10-20T08:15:30.1234567+00:00", "createdAt": "2026-10-20T08:15:30.1234567+00:00", "updatedAt": "2026-10-20T08:15:30.1234567+00:00" },
            { "id": "{{FalseCertification}}", "factType": "CERTIFICATION", "name": "C#, Azure, Kubernetes", "value": "C#, Azure, Kubernetes", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": true, "verifiedAt": "2026-10-20T08:15:30.1234567+00:00", "createdAt": "2026-10-20T08:15:30.1234567+00:00", "updatedAt": "2026-10-20T08:15:30.1234567+00:00" },
            { "id": "{{VerifiedByUser}}", "factType": "SKILL", "name": "Azure", "value": "Azure", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": true, "verifiedAt": "2026-10-21T08:00:00+00:00", "createdAt": "2026-10-20T08:15:30.1234567+00:00", "updatedAt": "2026-10-21T08:00:00+00:00" },
            { "id": "{{UnverifiedByUser}}", "factType": "PREFERENCE", "name": "Relocation", "value": "Relocation", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": false, "verifiedAt": null, "createdAt": "2026-10-20T08:15:30.1234567+00:00", "updatedAt": "2026-10-21T08:05:00+00:00" },
            { "id": "{{ManualVerified}}", "factType": "SKILL", "name": "Leadership", "value": "Led a team of five", "sourceType": "MANUAL", "sourceReference": "Performance review 2025", "isVerified": true, "verifiedAt": "2026-10-19T10:00:00+00:00", "createdAt": "2026-10-19T09:59:00+00:00", "updatedAt": "2026-10-19T10:00:00+00:00" }
          ]
        }
        """;

    private static readonly string EarlierAudit = $$"""
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-10-21T09:00:00+00:00",
          "data": [
            { "id": "11111111-1111-4111-8111-111111111111", "userId": "{{UserId}}", "action": "FACT_CREATED", "targetType": "CandidateFact", "targetId": "{{ManualVerified}}", "outcome": "SUCCESS", "details": "SKILL:Leadership", "correlationId": "4bf92f3577b34da6a3ce929d0e0e4736", "at": "2026-10-19T09:59:00+00:00" },
            { "id": "22222222-2222-4222-8222-222222222222", "userId": "{{UserId}}", "action": "FACT_VERIFIED", "targetType": "CandidateFact", "targetId": "{{ManualVerified}}", "outcome": "SUCCESS", "details": null, "correlationId": "4bf92f3577b34da6a3ce929d0e0e4737", "at": "2026-10-19T10:00:00+00:00" },
            { "id": "33333333-3333-4333-8333-333333333333", "userId": "{{UserId}}", "action": "MASTER_RESUME_ANALYZED", "targetType": "RuntimeSettings", "targetId": "local", "outcome": "SUCCESS", "details": "master-resume.docx => facts:4", "correlationId": null, "at": "2026-10-20T08:15:31+00:00" },
            { "id": "44444444-4444-4444-8444-444444444444", "userId": "{{UserId}}", "action": "FACT_INVALIDATED", "targetType": "CandidateFact", "targetId": "{{VerifiedByUser}}", "outcome": "SUCCESS", "details": null, "correlationId": null, "at": "2026-10-21T07:59:00+00:00" },
            { "id": "55555555-5555-4555-8555-555555555555", "userId": "{{UserId}}", "action": "FACT_VERIFIED", "targetType": "CandidateFact", "targetId": "{{VerifiedByUser}}", "outcome": "SUCCESS", "details": null, "correlationId": null, "at": "2026-10-21T08:00:00+00:00" },
            { "id": "66666666-6666-4666-8666-666666666666", "userId": "{{UserId}}", "action": "FACT_INVALIDATED", "targetType": "CandidateFact", "targetId": "{{UnverifiedByUser}}", "outcome": "SUCCESS", "details": null, "correlationId": null, "at": "2026-10-21T08:05:00+00:00" }
          ]
        }
        """;

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-fact-compat-{Guid.NewGuid():N}");

    public CandidateFactStoreCompatibilityTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private string FactsPath => Path.Combine(directory, JsonCandidateFactBackup.FactsFileName);

    private JsonListRepository<CandidateFact> Facts() =>
        new(new JsonFileStore<List<CandidateFact>>(directory, JsonCandidateFactBackup.FactsFileName), f => f.Id);

    private JsonAuditStore Audit() => new(new JsonFileStore<List<AuditEvent>>(directory, "audit.json"));

    private void WriteEarlierData()
    {
        File.WriteAllText(FactsPath, EarlierFacts);
        File.WriteAllText(Path.Combine(directory, "audit.json"), EarlierAudit);
    }

    [Fact]
    public async Task FactsWrittenByAnEarlierVersion_Load_AndStayReadableAfterANewFactIsStoredBesideThem()
    {
        WriteEarlierData();
        var repository = Facts();

        var loaded = await repository.ListAsync(CancellationToken.None);

        Assert.Equal(5, loaded.Count);
        Assert.All(loaded, fact => { Assert.Empty(fact.Provenance); Assert.Null(fact.VerifiedBy); });
        var manual = loaded.Single(f => f.Id == Guid.Parse(ManualVerified));
        Assert.Equal(("SKILL", "Leadership", "Led a team of five", "MANUAL", "Performance review 2025", true),
            (manual.FactType, manual.Name, manual.Value, manual.SourceType, manual.SourceReference, manual.IsVerified));

        var source = FactProvenance.Create("master-resume.docx", new string('a', 64), "Skills", 3, "C#, Azure, Terraform", FactProvenance.Llm, "OpenAI", "gpt-4o-mini", new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
        var imported = CandidateFact.CreateImported("SKILL", "Terraform", "Terraform", CandidateFact.ResumeSource, source);
        await repository.UpsertAsync(imported, CancellationToken.None);

        var reloaded = await Facts().ListAsync(CancellationToken.None);
        Assert.Equal(6, reloaded.Count);
        Assert.Equal(loaded.Select(StoredState), reloaded.Take(5).Select(StoredState));
        var stored = reloaded.Single(f => f.Id == imported.Id);
        Assert.False(stored.IsVerified);
        Assert.Equal(source, Assert.Single(stored.Provenance));

        // The file is still the envelope earlier versions read, with the same property names.
        var json = await File.ReadAllTextAsync(FactsPath);
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"sourceReference\": \"Performance review 2025\"", json);
        Assert.Contains("\"isVerified\": true", json);
        Assert.Contains("\"documentHash\": \"" + new string('a', 64) + "\"", json);
    }

    [Fact]
    public async Task Migration_OnDataFromAnEarlierVersion_ResetsOnlyTheFactsTheUserNeverVerified_AndKeepsACopy()
    {
        WriteEarlierData();
        var original = await File.ReadAllBytesAsync(FactsPath);
        var auditStore = Audit();
        var migration = new AutoVerifiedFactMigration(Facts(), auditStore, new JsonCandidateFactBackup(directory),
            new AuditService(auditStore, NullLogger<AuditService>.Instance), NullLogger<AutoVerifiedFactMigration>.Instance);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal((2, 1), (result.Reset, result.Confirmed));
        var facts = (await Facts().ListAsync(CancellationToken.None)).ToDictionary(f => f.Id.ToString());
        Assert.False(facts[AutoVerified].IsVerified);
        Assert.Null(facts[AutoVerified].VerifiedAt);
        Assert.False(facts[FalseCertification].IsVerified);
        Assert.True(facts[VerifiedByUser].IsVerified);
        Assert.Equal(Guid.Parse(UserId), facts[VerifiedByUser].VerifiedBy);
        Assert.Equal(DateTimeOffset.Parse("2026-10-21T08:00:00+00:00"), facts[VerifiedByUser].VerifiedAt);
        Assert.False(facts[UnverifiedByUser].IsVerified);
        Assert.Equal(DateTimeOffset.Parse("2026-10-21T08:05:00+00:00"), facts[UnverifiedByUser].UpdatedAt);
        // A fact the user typed in and verified is exactly as it was.
        var manual = facts[ManualVerified];
        Assert.True(manual.IsVerified);
        Assert.Equal(DateTimeOffset.Parse("2026-10-19T10:00:00+00:00"), manual.VerifiedAt);
        Assert.Equal(DateTimeOffset.Parse("2026-10-19T10:00:00+00:00"), manual.UpdatedAt);
        Assert.Equal("Led a team of five", manual.Value);

        // The copy taken before the change is the earlier file, byte for byte.
        Assert.NotNull(result.BackupPath);
        Assert.StartsWith(Path.Combine(directory, "backups", "pre-fact-review-"), result.BackupPath);
        Assert.Equal(original, await File.ReadAllBytesAsync(result.BackupPath));

        var events = await Audit().ListAsync(CancellationToken.None);
        Assert.Equal(6 + 3, events.Count);
        Assert.Equal(["FACT_VERIFICATION_RESET", "FACT_VERIFICATION_RESET", "AUTO_VERIFIED_FACTS_RESET"], events.Skip(6).Select(e => e.Action));

        // A second start finds nothing left to do and takes no second copy.
        var again = await new AutoVerifiedFactMigration(Facts(), Audit(), new JsonCandidateFactBackup(directory),
            new AuditService(Audit(), NullLogger<AuditService>.Instance), NullLogger<AutoVerifiedFactMigration>.Instance).RunAsync(LocalUser.Id, CancellationToken.None);
        Assert.Equal(new AutoVerifiedFactMigrationResult(0, 0, null), again);
        Assert.Single(Directory.GetDirectories(Path.Combine(directory, "backups")));
    }

    [Fact]
    public async Task Backup_CopiesTheFactsFile_AndReportsNothingWhenThereIsNoFileYet()
    {
        var backup = new JsonCandidateFactBackup(directory);

        Assert.Null(await backup.CreateAsync("pre-fact-review", CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(directory, "backups")));

        WriteEarlierData();
        var copy = await backup.CreateAsync("label with / and ..", CancellationToken.None);

        Assert.NotNull(copy);
        Assert.Equal(Path.Combine(directory, "backups"), Path.GetDirectoryName(Path.GetDirectoryName(copy)));
        Assert.Equal(await File.ReadAllBytesAsync(FactsPath), await File.ReadAllBytesAsync(copy));
    }

    [Fact]
    public async Task Migration_WhenTheFactsFileWasDamagedAndTheStoreReadItsLastGoodCopy_KeepsACopyOfThatOne()
    {
        // The store sets a damaged file aside and reads its own last good copy. That copy is then what the facts
        // are, and the first save replaces it, so it is the one a backup has to keep.
        await File.WriteAllTextAsync(FactsPath, "{ \"schemaVersion\": 1, \"data\": [ { \"id\": ");
        await File.WriteAllTextAsync(FactsPath + ".bak", EarlierFacts);
        await File.WriteAllTextAsync(Path.Combine(directory, "audit.json"), EarlierAudit);
        var lastGoodCopy = await File.ReadAllBytesAsync(FactsPath + ".bak");
        var auditStore = Audit();
        var migration = new AutoVerifiedFactMigration(Facts(), auditStore, new JsonCandidateFactBackup(directory),
            new AuditService(auditStore, NullLogger<AuditService>.Instance), NullLogger<AutoVerifiedFactMigration>.Instance);

        var result = await migration.RunAsync(LocalUser.Id, CancellationToken.None);

        Assert.Equal((2, 1), (result.Reset, result.Confirmed));
        Assert.NotNull(result.BackupPath);
        Assert.Equal(lastGoodCopy, await File.ReadAllBytesAsync(result.BackupPath));
        Assert.Single(Directory.GetFiles(directory, "candidate-facts.corrupt.*.json"));

        var facts = (await Facts().ListAsync(CancellationToken.None)).ToDictionary(f => f.Id.ToString());
        Assert.Equal(5, facts.Count);
        Assert.False(facts[AutoVerified].IsVerified);
        Assert.True(facts[VerifiedByUser].IsTrusted());
        Assert.True(facts[ManualVerified].IsTrusted());
    }

    /// <summary>Everything the store keeps for a fact, so two loads of the same fact can be compared.</summary>
    private static object StoredState(CandidateFact fact) =>
        (fact.Id, fact.FactType, fact.Name, fact.Value, fact.SourceType, fact.SourceReference, fact.IsVerified, fact.VerifiedAt, fact.CreatedAt, fact.UpdatedAt, fact.VerifiedBy, fact.Provenance.Count);
}
