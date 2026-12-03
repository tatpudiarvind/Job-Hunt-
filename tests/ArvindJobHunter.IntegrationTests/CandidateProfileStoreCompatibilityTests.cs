using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Persistence;

namespace ArvindJobHunter.IntegrationTests;

/// <summary><c>candidate.json</c> as earlier versions wrote it, and as this version writes it, through the real JSON store.</summary>
public sealed class CandidateProfileStoreCompatibilityTests : IDisposable
{
    // Exactly what earlier versions wrote: no times, no revision and no history.
    private const string EarlierProfile = """
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-10-19T09:00:00+00:00",
          "data": { "id": "4f1f0ce8-b352-499d-86b4-1b6102cd873b", "name": "Asha Verma", "currentRole": "Staff Engineer", "currentCompany": "Fabrikam" }
        }
        """;

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-profile-compat-{Guid.NewGuid():N}");

    public CandidateProfileStoreCompatibilityTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private JsonFileStore<CandidateProfileDocument> Store() => new(directory, "candidate.json");

    [Fact]
    public async Task AProfileAnEarlierVersionWrote_LoadsUnchanged_WithNoTimesAndNoHistory()
    {
        await File.WriteAllTextAsync(Path.Combine(directory, "candidate.json"), EarlierProfile);

        var profile = (await Store().LoadAsync(CancellationToken.None)).ToDomain();

        Assert.Equal((Guid.Parse("4f1f0ce8-b352-499d-86b4-1b6102cd873b"), "Asha Verma", "Staff Engineer", "Fabrikam"),
            (profile.Id, profile.Name, profile.CurrentRole, profile.CurrentCompany));
        Assert.Null(profile.CreatedAt);
        Assert.Null(profile.UpdatedAt);
        Assert.Equal(0, profile.Revision);
        Assert.Empty(profile.History);
        Assert.Equal(EarlierProfile, await File.ReadAllTextAsync(Path.Combine(directory, "candidate.json")));
    }

    [Fact]
    public async Task AChangedProfile_IsStoredWithItsTimesAndHistory_AndLoadsBackTheSame()
    {
        await File.WriteAllTextAsync(Path.Combine(directory, "candidate.json"), EarlierProfile);
        var profile = (await Store().LoadAsync(CancellationToken.None)).ToDomain();
        profile.Update("Asha Verma", "Principal Engineer", "Fabrikam", ProfileChange.ResumeImport, "master-resume.docx");

        await Store().SaveAsync(CandidateProfileDocument.From(profile), CancellationToken.None);
        var loaded = (await Store().LoadAsync(CancellationToken.None)).ToDomain();

        Assert.Equal((profile.Name, profile.CurrentRole, profile.CurrentCompany, profile.CreatedAt, profile.UpdatedAt, profile.Revision),
            (loaded.Name, loaded.CurrentRole, loaded.CurrentCompany, loaded.CreatedAt, loaded.UpdatedAt, loaded.Revision));
        Assert.Equal(profile.History, loaded.History);
        var change = Assert.Single(loaded.History);
        Assert.Equal((1, CandidateProfile.CurrentRoleField, "Staff Engineer", "Principal Engineer", ProfileChange.ResumeImport, "master-resume.docx"),
            (change.Revision, change.Field, change.From, change.To, change.Source, change.SourceReference));
        var json = await File.ReadAllTextAsync(Path.Combine(directory, "candidate.json"));
        Assert.Contains("\"currentRole\": \"Principal Engineer\"", json);
        Assert.Contains("\"history\": [", json);
    }
}