using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>
/// jobs.json and job-search-preferences.json as earlier versions wrote them, read through the real JSON stores.
/// Sponsorship was then one of three names with the matched keyword; nothing else about it was stored.
/// </summary>
public sealed class JobStoreCompatibilityTests : IDisposable
{
    private const string Offer = "0b7c1f5e-6a43-4a0e-9a53-1d2b5b8f6c11";
    private const string RefusalReadAsMention = "3d0d3f4a-8f0e-4f0b-b1a5-6b7c0b0f7a22";
    private const string Refusal = "5a1e2c3d-4b5f-4a6b-8c7d-9e0f1a2b3c33";
    private const string RelocationOnly = "7c8d9e0f-1a2b-4c3d-9e4f-5a6b7c8d9e44";
    private const string NeverRead = "9e0f1a2b-3c4d-4e5f-8a6b-7c8d9e0f1a55";

    // Exactly the shape earlier versions wrote: an envelope, camel-case names, and a sponsorship entry of four properties.
    private static readonly string EarlierJobs = $$"""
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-11-20T09:00:00+00:00",
          "data": [
            { "id": "{{Offer}}", "title": "Backend Engineer", "company": "Offers GmbH", "location": "Berlin, Germany", "source": "Greenhouse", "url": "https://boards.example.com/offers/1", "description": "C#, .NET and Azure. Visa sponsorship is available for this role.", "status": "QUALIFIED", "createdAt": "2026-11-10T08:00:00+00:00", "updatedAt": "2026-11-12T08:00:00+00:00", "analysis": null, "match": { "score": 80, "matchedSkills": ["C#", "Azure"], "missingSkills": [], "reason": "Verified facts cover 2 skill(s).", "matchedAt": "2026-11-12T08:00:00+00:00" }, "sponsorship": { "status": "MENTIONED", "matchedPhrase": "visa sponsorship", "source": "Greenhouse", "checkedAt": "2026-11-10T08:00:00+00:00" }, "recruiter": null, "countryCode": "DE" },
            { "id": "{{RefusalReadAsMention}}", "title": "Platform Engineer", "company": "Mistaken Ltd", "location": "London, United Kingdom", "source": "Lever", "url": "https://jobs.example.com/mistaken/2", "description": "Kubernetes and Terraform. We do not provide visa sponsorship for this position.", "status": "DISCOVERED", "createdAt": "2026-11-11T08:00:00+00:00", "updatedAt": "2026-11-11T08:00:00+00:00", "analysis": null, "match": null, "sponsorship": { "status": "MENTIONED", "matchedPhrase": "visa sponsorship", "source": "Lever", "checkedAt": "2026-11-11T08:00:00+00:00" }, "recruiter": null, "countryCode": "GB" },
            { "id": "{{Refusal}}", "title": "Data Engineer", "company": "Refuses BV", "location": "Amsterdam, Netherlands", "source": "MANUAL", "url": null, "description": "Python and Spark. No visa sponsorship.", "status": "DISCOVERED", "createdAt": "2026-11-12T08:00:00+00:00", "updatedAt": "2026-11-12T08:00:00+00:00", "analysis": null, "match": null, "sponsorship": { "status": "EXCLUDED", "matchedPhrase": "no visa sponsorship", "source": "MANUAL", "checkedAt": "2026-11-12T08:00:00+00:00" }, "recruiter": null, "countryCode": "NL" },
            { "id": "{{RelocationOnly}}", "title": "Software Engineer", "company": "Movers AG", "location": "Zurich, Switzerland", "source": "Arbeitnow", "url": "https://www.example.com/jobs/4", "description": "Java and Kafka. We offer a relocation package.", "status": "DISCOVERED", "createdAt": "2026-11-13T08:00:00+00:00", "updatedAt": "2026-11-13T08:00:00+00:00", "analysis": null, "match": null, "sponsorship": { "status": "MENTIONED", "matchedPhrase": "relocation package", "source": "Arbeitnow", "checkedAt": "2026-11-13T08:00:00+00:00" }, "recruiter": null, "countryCode": "CH" },
            { "id": "{{NeverRead}}", "title": "Engineer", "company": "Silent Oy", "location": "Helsinki, Finland", "source": "MANUAL", "url": null, "description": "Go and PostgreSQL.", "status": "DISCOVERED", "createdAt": "2026-11-14T08:00:00+00:00", "updatedAt": "2026-11-14T08:00:00+00:00", "analysis": null, "match": null, "sponsorship": null, "recruiter": null, "countryCode": "FI" }
          ]
        }
        """;

    // As saved by the Settings page before the sponsorship setting existed.
    private const string EarlierPreferences = """
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-11-20T09:00:00+00:00",
          "data": {
            "preferredCountries": ["Germany", "Netherlands"],
            "linkedInProfileUrl": "https://www.linkedin.com/in/jordan-avery/",
            "resumeLinkedInProfileUrl": null,
            "preferredRoles": ["Backend Engineer"],
            "workMode": "Hybrid",
            "salaryExpectation": "€85,000",
            "workAuthorization": "Needs sponsorship",
            "effectiveLinkedInProfileUrl": "https://www.linkedin.com/in/jordan-avery/"
          }
        }
        """;

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-job-compat-{Guid.NewGuid():N}");
    private readonly List<AuditEvent> audited = [];

    public JobStoreCompatibilityTests()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(JobsPath, EarlierJobs);
        File.WriteAllText(Path.Combine(directory, "job-search-preferences.json"), EarlierPreferences);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private string JobsPath => Path.Combine(directory, "jobs.json");

    private JsonListRepository<Job> Jobs() => new(new JsonFileStore<List<Job>>(directory, "jobs.json"), j => j.Id);

    private JobService Service() => new(
        Jobs(),
        new JsonListRepository<JobApplication>(new JsonFileStore<List<JobApplication>>(directory, "applications.json"), a => a.Id),
        new AuditService(new ListAuditStore(audited), NullLogger<AuditService>.Instance),
        NullLogger<JobService>.Instance);

    [Fact]
    public async Task EarlierJobs_Load_WithTheStatusNamesTheyWereWrittenWith()
    {
        var stored = await Jobs().ListAsync(CancellationToken.None);

        Assert.Equal(5, stored.Count);
        var offer = Assert.Single(stored, j => j.Id == Guid.Parse(Offer));
        Assert.Equal(SponsorshipStatus.MENTIONED, offer.Sponsorship!.Status);
        Assert.Equal("visa sponsorship", offer.Sponsorship.MatchedPhrase);
        Assert.Equal(0, offer.Sponsorship.ClassifierVersion);
        Assert.Null(offer.Sponsorship.Snippet);
        Assert.Null(offer.Sponsorship.Correction);
        Assert.Equal(80, offer.Match!.Score);
        Assert.Equal(SponsorshipStatus.EXCLUDED, Assert.Single(stored, j => j.Id == Guid.Parse(Refusal)).Sponsorship!.Status);
        Assert.Null(Assert.Single(stored, j => j.Id == Guid.Parse(NeverRead)).Sponsorship);
    }

    [Fact]
    public async Task EarlierJobs_AreReadAgainFromTheirText_WhenTheyAreListed_AndTheFileIsLeftAsItIs()
    {
        var before = File.ReadAllBytes(JobsPath);

        var listed = await Service().ListAsync(CancellationToken.None);

        SponsorshipEvidence Of(string id) => Assert.Single(listed, j => j.Id == Guid.Parse(id)).Sponsorship!;
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Of(Offer).Status);
        Assert.Equal("Visa sponsorship is available for this role.", Of(Offer).Snippet);
        Assert.Equal("https://boards.example.com/offers/1", Of(Offer).SourceUrl);
        // The defect this phase removes: a refusal that an earlier version stored as a mention, and so listed as sponsored.
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, Of(RefusalReadAsMention).Status);
        Assert.Equal("We do not provide visa sponsorship for this position.", Of(RefusalReadAsMention).Snippet);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, Of(Refusal).Status);
        // Help with relocation counted as sponsorship. It is recorded as what it is.
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, Of(RelocationOnly).Status);
        Assert.Equal("We offer a relocation package.", Of(RelocationOnly).RelocationSnippet);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, Of(NeverRead).Status);
        Assert.All(listed, job => Assert.Equal(SponsorshipClassifier.Version, job.Sponsorship!.ClassifierVersion));
        Assert.All(listed, job => Assert.True(job.Sponsorship!.Status.IsCurrent()));

        Assert.Equal(before, File.ReadAllBytes(JobsPath));
    }

    [Fact]
    public async Task ACorrection_IsWrittenToTheFile_AndReadBackUnchanged_BesideJobsThatWereNotTouched()
    {
        var userId = Guid.NewGuid();

        var corrected = await Service().SetSponsorshipAsync(Guid.Parse(NeverRead), SponsorshipStatus.POSSIBLE_OR_CONSIDERED, "The careers page says they consider it.", userId, CancellationToken.None);

        var stored = await Jobs().ListAsync(CancellationToken.None);
        var reloaded = Assert.Single(stored, j => j.Id == Guid.Parse(NeverRead)).Sponsorship!;
        Assert.Equal(corrected!.Sponsorship, reloaded);
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, reloaded.Status);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, reloaded.Correction!.ReadFromPosting);
        Assert.Equal(userId, reloaded.Correction.CorrectedBy);
        Assert.Equal("The careers page says they consider it.", reloaded.Correction.Note);
        // The other jobs were written back as they were stored: nothing is rewritten because one job changed.
        Assert.Equal(SponsorshipStatus.MENTIONED, Assert.Single(stored, j => j.Id == Guid.Parse(Offer)).Sponsorship!.Status);
        Assert.Equal(SponsorshipStatus.EXCLUDED, Assert.Single(stored, j => j.Id == Guid.Parse(Refusal)).Sponsorship!.Status);
        var entry = Assert.Single(audited, e => e.Action == "SPONSORSHIP_CORRECTED");
        Assert.Equal(NeverRead, entry.TargetId);
        Assert.Equal(userId, entry.UserId);
        Assert.DoesNotContain("careers page", entry.Details);
    }

    [Fact]
    public async Task EarlierPreferences_Load_AndTheSponsorshipSettingIsRelaxed()
    {
        var provider = new JsonJobSearchPreferencesProvider(new JsonFileStore<JobSearchPreferences>(directory, "job-search-preferences.json"));

        var loaded = await provider.GetAsync(CancellationToken.None);

        Assert.Equal(["Germany", "Netherlands"], loaded.PreferredCountries);
        Assert.Equal(["Backend Engineer"], loaded.PreferredRoles);
        Assert.Equal("Hybrid", loaded.WorkMode);
        Assert.Equal("€85,000", loaded.SalaryExpectation);
        Assert.Equal("Needs sponsorship", loaded.WorkAuthorization);
        Assert.Equal(SponsorshipFilterMode.RELAXED, loaded.SponsorshipMode);
        // Step 2.2: the roles it names are role families without aliases, its one work mode is a set of one, and
        // nothing is made up for the settings it does not have.
        Assert.Equal("Backend Engineer", Assert.Single(loaded.RoleFamilies).Name);
        Assert.Empty(loaded.RoleFamilies[0].Aliases);
        Assert.Equal(["Hybrid"], loaded.WorkModes);
        Assert.Empty(loaded.PriorityCountries);
        Assert.Null(loaded.MinimumSkillCoveragePercent);
        Assert.Equal("https://www.linkedin.com/in/jordan-avery/", loaded.LinkedInProfileUrl);
        // Reading changes nothing in the file.
        Assert.Equal(EarlierPreferences, File.ReadAllText(Path.Combine(directory, "job-search-preferences.json")));
    }

    [Fact]
    public async Task ThePreferencesOfThisVersion_AreSavedAndLoaded_WithEveryRoleItsAliasesAndEverySetting()
    {
        var provider = new JsonJobSearchPreferencesProvider(new JsonFileStore<JobSearchPreferences>(directory, "job-search-preferences.json"));
        var loaded = await provider.GetAsync(CancellationToken.None);

        await provider.SaveAsync(loaded with
        {
            RoleFamilies = [new RoleFamily { Name = ".NET Developer", Aliases = ["C# Developer", "ASP.NET Core"] }, new RoleFamily { Name = "Backend Engineer" }],
            PriorityCountries = ["Netherlands"],
            WorkModes = ["Remote", "Hybrid"],
            MinimumSkillCoveragePercent = 45
        }, CancellationToken.None);

        var reloaded = await new JsonJobSearchPreferencesProvider(new JsonFileStore<JobSearchPreferences>(directory, "job-search-preferences.json")).GetAsync(CancellationToken.None);
        Assert.Equal([".NET Developer", "Backend Engineer"], reloaded.RoleFamilies.Select(family => family.Name));
        Assert.Equal(["C# Developer", "ASP.NET Core"], reloaded.RoleFamilies[0].Aliases);
        // The names, where earlier versions look for them.
        Assert.Equal([".NET Developer", "Backend Engineer"], reloaded.PreferredRoles);
        Assert.Equal(["Netherlands"], reloaded.PriorityCountries);
        Assert.Equal(["Remote", "Hybrid"], reloaded.WorkModes);
        // Two modes are not the one mode of earlier versions.
        Assert.Null(reloaded.WorkMode);
        Assert.Equal(45, reloaded.MinimumSkillCoveragePercent);
        // What was there before is still there.
        Assert.Equal(["Germany", "Netherlands"], reloaded.PreferredCountries);
        Assert.Equal("€85,000", reloaded.SalaryExpectation);
        Assert.Equal("Needs sponsorship", reloaded.WorkAuthorization);
        var file = File.ReadAllText(Path.Combine(directory, "job-search-preferences.json"));
        Assert.Contains("\"roleFamilies\"", file);
        Assert.Contains("\"aliases\"", file);
        Assert.Contains("\"minimumSkillCoveragePercent\": 45", file);
        // Only what the user saved is stored: nothing that is worked out from it.
        Assert.DoesNotContain("\"terms\"", file);
    }

    [Fact]
    public async Task AFileWithValuesThatNoPageWouldWrite_IsCleanedWhenItIsRead()
    {
        // Edited by hand: a role twice, an alias that is the name, a work mode that is none, a percentage beyond a hundred.
        File.WriteAllText(Path.Combine(directory, "job-search-preferences.json"), """
            {
              "schemaVersion": 1,
              "lastUpdated": "2026-11-26T09:00:00+00:00",
              "data": {
                "preferredCountries": ["Germany"],
                "roleFamilies": [
                  { "name": " Backend Engineer ", "aliases": ["Backend Developer", "backend engineer"] },
                  { "name": "backend engineer", "aliases": ["API Engineer"] },
                  { "name": "", "aliases": ["Orphan"] }
                ],
                "workModes": ["remote", "Anywhere", "on-site"],
                "minimumSkillCoveragePercent": 250,
                "sponsorshipMode": "STRICT"
              }
            }
            """);
        var provider = new JsonJobSearchPreferencesProvider(new JsonFileStore<JobSearchPreferences>(directory, "job-search-preferences.json"));

        var loaded = await provider.GetAsync(CancellationToken.None);

        var family = Assert.Single(loaded.RoleFamilies);
        Assert.Equal("Backend Engineer", family.Name);
        Assert.Equal(["Backend Developer", "API Engineer"], family.Aliases);
        Assert.Equal(["Remote", "Onsite"], loaded.WorkModes);
        Assert.Equal(100, loaded.MinimumSkillCoveragePercent);
        Assert.Equal(SponsorshipFilterMode.STRICT, loaded.SponsorshipMode);
    }

    [Fact]
    public async Task TheSponsorshipSetting_IsSavedAndLoaded()
    {
        var provider = new JsonJobSearchPreferencesProvider(new JsonFileStore<JobSearchPreferences>(directory, "job-search-preferences.json"));
        var loaded = await provider.GetAsync(CancellationToken.None);

        await provider.SaveAsync(loaded with { SponsorshipMode = SponsorshipFilterMode.STRICT }, CancellationToken.None);

        var reloaded = await new JsonJobSearchPreferencesProvider(new JsonFileStore<JobSearchPreferences>(directory, "job-search-preferences.json")).GetAsync(CancellationToken.None);
        Assert.Equal(SponsorshipFilterMode.STRICT, reloaded.SponsorshipMode);
        Assert.Equal(["Germany", "Netherlands"], reloaded.PreferredCountries);
        Assert.Contains("\"sponsorshipMode\": \"STRICT\"", File.ReadAllText(Path.Combine(directory, "job-search-preferences.json")));
    }

    private sealed class ListAuditStore(List<AuditEvent> events) : IAuditStore
    {
        public Task AddAsync(AuditEvent entry, CancellationToken cancellationToken) { events.Add(entry); return Task.CompletedTask; }
        public Task<IReadOnlyList<AuditEvent>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AuditEvent>>(events);
    }
}
