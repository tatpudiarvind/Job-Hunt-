using System.IO.Compression;
using System.Text;
using ArvindJobHunter.Infrastructure.Persistence;
using Xunit;

namespace ArvindJobHunter.IntegrationTests;

public sealed class DataPortabilityServiceTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), $"ajh-port-{Guid.NewGuid():N}");

    public DataPortabilityServiceTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch { /* best effort */ } }

    private static string Envelope(string data) => $$"""{"schemaVersion":1,"lastUpdated":"2026-01-01T00:00:00+00:00","data":{{data}}}""";

    [Fact]
    public async Task Export_IncludesDataFiles_ExcludesSecrets()
    {
        await File.WriteAllTextAsync(Path.Combine(dir, "jobs.json"), Envelope("[]"));
        await File.WriteAllTextAsync(Path.Combine(dir, "account.json"), Envelope("{}"));
        await File.WriteAllTextAsync(Path.Combine(dir, "google-token.json"), Envelope("{}"));
        Directory.CreateDirectory(Path.Combine(dir, "keys"));
        await File.WriteAllTextAsync(Path.Combine(dir, "keys", "key.xml"), "<key/>");

        var bytes = await new DataPortabilityService(dir).ExportAsync(CancellationToken.None);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var names = zip.Entries.Select(e => e.FullName).ToList();

        Assert.Contains("jobs.json", names);
        Assert.Contains("manifest.json", names);
        Assert.DoesNotContain("account.json", names);
        Assert.DoesNotContain("google-token.json", names);
        Assert.DoesNotContain(names, n => n.Contains("key"));
    }

    [Fact]
    public async Task Import_ReplacesKnownFiles_BacksUp_SkipsUnknownAndTraversal()
    {
        await File.WriteAllTextAsync(Path.Combine(dir, "jobs.json"), Envelope("[1]"));
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Write(zip, "jobs.json", Envelope("[2]"));
            Write(zip, "account.json", Envelope("{}"));
            Write(zip, "../evil.json", Envelope("{}"));
            Write(zip, "sub/jobs.json", Envelope("[3]"));
        }
        ms.Position = 0;

        var result = await new DataPortabilityService(dir).ImportAsync(ms, CancellationToken.None);

        Assert.Equal(["jobs.json"], result.ImportedFiles);
        Assert.Equal(3, result.SkippedEntries.Count);
        Assert.Contains("[2]", await File.ReadAllTextAsync(Path.Combine(dir, "jobs.json")));
        Assert.Contains("[1]", await File.ReadAllTextAsync(Path.Combine(result.BackupDirectory, "jobs.json")));
        Assert.False(File.Exists(Path.Combine(dir, "account.json")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(dir)!, "evil.json")));
    }

    [Fact]
    public async Task Import_RejectsNonEnvelopeJson()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true)) Write(zip, "jobs.json", "[]");
        ms.Position = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new DataPortabilityService(dir).ImportAsync(ms, CancellationToken.None));
    }

    [Fact]
    public async Task ExportAndImport_CarryTheSearchPreferencesAndTheBrowserApplications()
    {
        var preferences = Envelope("""{"preferredCountries":["Germany"],"preferredRoles":["Backend Engineer"],"linkedInProfileUrl":"https://www.linkedin.com/in/jordan-avery/"}""");
        var submissions = Envelope("""[{"id":"7d3c2f6e-5b1a-4c0e-9d2f-1a2b3c4d5e6f","adapter":"Generic","status":"PREPARED"}]""");
        await File.WriteAllTextAsync(Path.Combine(dir, "job-search-preferences.json"), preferences);
        await File.WriteAllTextAsync(Path.Combine(dir, "submissions.json"), submissions);

        var bytes = await new DataPortabilityService(dir).ExportAsync(CancellationToken.None);

        using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
        {
            var names = zip.Entries.Select(e => e.FullName).ToList();
            Assert.Contains("job-search-preferences.json", names);
            Assert.Contains("submissions.json", names);
        }

        // Into another, empty data directory: both files arrive as they were exported.
        var target = Path.Combine(dir, "restored");
        var result = await new DataPortabilityService(target).ImportAsync(new MemoryStream(bytes), CancellationToken.None);

        Assert.Equal(["job-search-preferences.json", "submissions.json"], result.ImportedFiles);
        Assert.DoesNotContain(result.SkippedEntries, entry => entry != "manifest.json");
        Assert.Equal(preferences, await File.ReadAllTextAsync(Path.Combine(target, "job-search-preferences.json")));
        Assert.Equal(submissions, await File.ReadAllTextAsync(Path.Combine(target, "submissions.json")));
    }

    [Fact]
    public async Task Export_RemovesTheLlmApiKey_ButKeepsTheOtherSettings()
    {
        await File.WriteAllTextAsync(Path.Combine(dir, "settings.json"), Envelope("""{"mode":"LIVE","llmProvider":"OpenAI","llmApiKey":"sk-live-1234567890","llmModel":"gpt-4o-mini"}"""));

        var bytes = await new DataPortabilityService(dir).ExportAsync(CancellationToken.None);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("settings.json")!.Open());
        var exported = await reader.ReadToEndAsync();

        Assert.DoesNotContain("sk-live-1234567890", exported);
        Assert.Contains("\"llmApiKey\": \"\"", exported);
        Assert.Contains("\"llmProvider\": \"OpenAI\"", exported);
        Assert.Contains("\"mode\": \"LIVE\"", exported);
    }

    [Fact]
    public async Task Import_OfAnExportWithoutKey_KeepsTheLocallyConfiguredApiKey()
    {
        await File.WriteAllTextAsync(Path.Combine(dir, "settings.json"), Envelope("""{"mode":"DEMO","llmProvider":"OpenAI","llmApiKey":"sk-local-0987654321"}"""));
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Write(zip, "settings.json", Envelope("""{"mode":"DRY_RUN","llmProvider":"OpenAI","llmApiKey":""}"""));
        }
        ms.Position = 0;

        await new DataPortabilityService(dir).ImportAsync(ms, CancellationToken.None);

        var imported = await File.ReadAllTextAsync(Path.Combine(dir, "settings.json"));
        Assert.Contains("sk-local-0987654321", imported);
        Assert.Contains("DRY_RUN", imported);
    }

    [Fact]
    public async Task Import_KeepsTheApplicationsSubmittedToday_SoRestoringABackupDoesNotGiveTheDaysSubmissionsBack()
    {
        // The daily cap of a site counts the applications submitted on the current UTC day.
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 25, 15, 0, 0, TimeSpan.Zero));
        // On this computer two applications were submitted today and one yesterday, one is still being prepared, and
        // one was submitted at half past midnight in a time zone where that was still yesterday in UTC.
        await File.WriteAllTextAsync(Path.Combine(dir, "submissions.json"), Envelope("""
            [
              {"id":"00000000-0000-0000-0000-000000000001","adapter":"company","status":"SUBMITTED","updatedAt":"2026-11-25T09:00:00+00:00"},
              {"id":"00000000-0000-0000-0000-000000000002","adapter":"company","status":"SUBMITTED","updatedAt":"2026-11-25T14:59:00+00:00"},
              {"id":"00000000-0000-0000-0000-000000000003","adapter":"company","status":"SUBMITTED","updatedAt":"2026-11-24T23:59:00+00:00"},
              {"id":"00000000-0000-0000-0000-000000000004","adapter":"company","status":"PREPARED","updatedAt":"2026-11-25T10:00:00+00:00"},
              {"id":"00000000-0000-0000-0000-000000000005","adapter":"company","status":"SUBMITTED","updatedAt":"2026-11-25T00:30:00+02:00"}
            ]
            """));
        // The backup was made this morning: it knows the first one as waiting for approval, and the others not at all.
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Write(zip, "submissions.json", Envelope("""
                [
                  {"id":"00000000-0000-0000-0000-000000000001","adapter":"company","status":"AWAITING_APPROVAL","updatedAt":"2026-11-25T08:00:00+00:00"},
                  {"id":"00000000-0000-0000-0000-000000000009","adapter":"company","status":"PREPARED","updatedAt":"2026-11-24T12:00:00+00:00"}
                ]
                """));
        }
        ms.Position = 0;

        await new DataPortabilityService(dir, clock: clock).ImportAsync(ms, CancellationToken.None);

        using var restored = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir, "submissions.json")));
        var statusById = restored.RootElement.GetProperty("data").EnumerateArray()
            .ToDictionary(package => package.GetProperty("id").GetString()![^1], package => package.GetProperty("status").GetString());
        // The backup is restored, today's submissions stay submitted, and nothing else is carried over.
        Assert.Equal(new Dictionary<char, string?> { ['1'] = "SUBMITTED", ['2'] = "SUBMITTED", ['9'] = "PREPARED" }, statusById);
    }

    [Fact]
    public async Task Import_OfABackupWithoutBrowserApplications_LeavesThoseOnThisComputerAsTheyAre()
    {
        var submissions = Envelope("""[{"id":"00000000-0000-0000-0000-000000000001","adapter":"company","status":"SUBMITTED","updatedAt":"2026-11-25T09:00:00+00:00"}]""");
        await File.WriteAllTextAsync(Path.Combine(dir, "submissions.json"), submissions);
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true)) Write(zip, "jobs.json", Envelope("[]"));
        ms.Position = 0;

        var result = await new DataPortabilityService(dir).ImportAsync(ms, CancellationToken.None);

        Assert.Equal(["jobs.json"], result.ImportedFiles);
        Assert.Equal(submissions, await File.ReadAllTextAsync(Path.Combine(dir, "submissions.json")));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        using var s = zip.CreateEntry(name).Open();
        s.Write(Encoding.UTF8.GetBytes(content));
    }
}
