using System.Text.Json;
using System.Text.Json.Serialization;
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
        // Step 2.4: a model gave that score, so there is no breakdown of it, and the job keeps the status it had.
        Assert.Null(offer.Match.Fit);
        Assert.Equal(JobStatus.QUALIFIED, offer.Status);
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
    public async Task GoingBackToWhatThePostingSays_WhenNoStatusWasChosen_WritesNothing_AndRecordsNothing()
    {
        var before = File.ReadAllBytes(JobsPath);

        var result = await Service().SetSponsorshipAsync(Guid.Parse(Offer), null, null, Guid.NewGuid(), CancellationToken.None);

        // The job comes back as it is listed, and nothing was there to take back.
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, result!.Sponsorship!.Status);
        Assert.Null(result.Sponsorship.Correction);
        Assert.Equal(before, File.ReadAllBytes(JobsPath));
        Assert.Empty(audited);
    }

    [Fact]
    public async Task DismissingAJob_SettingItsCountry_OrRecordingAContact_ReturnsTheJobAsItIsListed()
    {
        var service = Service();
        var user = Guid.NewGuid();

        var dismissed = await service.DismissAsync(Guid.Parse(RefusalReadAsMention), user, CancellationToken.None);
        var moved = await service.SetCountryAsync(Guid.Parse(Offer), "NL", user, CancellationToken.None);
        var contacted = await service.SetRecruiterContactAsync(Guid.Parse(RelocationOnly), RecruiterContactStatus.USER_PROVIDED, "Sam Reed", "sam.reed@example.com", "The company's careers page", user, CancellationToken.None);

        // An earlier version stored these three as MENTIONED. Returned like that, the page would show a refusal as a mention until it was loaded again.
        Assert.Equal(JobStatus.DISMISSED, dismissed!.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, dismissed.Sponsorship!.Status);
        Assert.Equal("We do not provide visa sponsorship for this position.", dismissed.Sponsorship.Snippet);
        Assert.Equal("NL", moved!.CountryCode);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, moved.Sponsorship!.Status);
        Assert.Equal("sam.reed@example.com", contacted!.Recruiter!.Email);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, contacted.Sponsorship!.Status);
        Assert.All(new[] { dismissed, moved, contacted }, job => Assert.Equal(SponsorshipClassifier.Version, job.Sponsorship!.ClassifierVersion));
        var listed = await Service().ListAsync(CancellationToken.None);
        Assert.All(new[] { dismissed, moved, contacted }, job => Assert.Equal(Assert.Single(listed, l => l.Id == job.Id).Sponsorship!.Status, job.Sponsorship!.Status));
    }

    [Fact]
    public async Task AJobOfAnEarlierBuild_HasNoDismissalReasonNorRoleFamily_AndAReasonGivenNowIsWrittenAndReadBack()
    {
        Assert.All(await Jobs().ListAsync(CancellationToken.None), job => Assert.Equal(((OutcomeReason?)null, (string?)null), (job.Dismissal, job.RoleFamily)));

        await Service().DismissAsync(Guid.Parse(Offer), Guid.NewGuid(), CancellationToken.None, "pay", "  Below my range.  ");

        var dismissed = Assert.Single(await Jobs().ListAsync(CancellationToken.None), job => job.Id == Guid.Parse(Offer));
        Assert.Equal((JobStatus.DISMISSED, "PAY", "Below my range."), (dismissed.Status, dismissed.Dismissal!.Code, dismissed.Dismissal.Note));
        // The reason is audited; what the user wrote beside it stays with the job.
        Assert.Equal("Reason: PAY; note recorded", Assert.Single(audited, e => e.Action == "JOB_DISMISSED").Details);
    }

    [Fact]
    public async Task AChangeToAJob_ReturnsItAsItIsListed_AndLeavesInTheFileWhatItDidNotTouch()
    {
        var updated = await Service().UpdateAsync(Guid.Parse(RefusalReadAsMention), stored => stored with { Location = "Manchester, United Kingdom" }, CancellationToken.None);

        Assert.Equal("Manchester, United Kingdom", updated!.Location);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, updated.Sponsorship!.Status);
        // The change touched the location only, so in the file the job keeps what the earlier version stored about sponsorship.
        var stored = Assert.Single(await Jobs().ListAsync(CancellationToken.None), job => job.Id == updated.Id);
        Assert.Equal("Manchester, United Kingdom", stored.Location);
        Assert.Equal(SponsorshipStatus.MENTIONED, stored.Sponsorship!.Status);
        Assert.Null(await Service().UpdateAsync(Guid.NewGuid(), job => job with { Location = "Nowhere" }, CancellationToken.None));
    }

    [Fact]
    public async Task WhatThisVersionWrites_CanBeReadByABuildFromBeforeTheStatusHadFiveValues()
    {
        var service = Service();
        var user = Guid.NewGuid();
        var offer = await CreateAsync(service, "Offers Inc", "Go. Visa sponsorship is available.");
        var hedged = await CreateAsync(service, "Hedges Inc", "Go. Sponsorship may be available for the right candidate.");
        var refusal = await CreateAsync(service, "Refuses Inc", "Go. We do not provide visa sponsorship.");
        var unclear = await CreateAsync(service, "Asks Inc", "Go. Do you require visa sponsorship?");
        var silent = await CreateAsync(service, "Silent Inc", "Go and PostgreSQL.");
        var corrected = await CreateAsync(service, "Told Me Inc", "Go and Redis.");
        await service.SetSponsorshipAsync(corrected.Id, SponsorshipStatus.EXPLICITLY_AVAILABLE, "Their recruiter said so.", user, CancellationToken.None);
        Assert.Equal(
            [SponsorshipStatus.EXPLICITLY_AVAILABLE, SponsorshipStatus.POSSIBLE_OR_CONSIDERED, SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, SponsorshipStatus.UNKNOWN, SponsorshipStatus.NOT_MENTIONED],
            new[] { offer, hedged, refusal, unclear, silent }.Select(job => job.Sponsorship!.Status));

        // Such a build fails on a status name it does not know, and then sets the whole file aside as damaged.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<EarlierEvidence>(
            """{ "status": "EXPLICITLY_AVAILABLE", "matchedPhrase": null, "source": "MANUAL", "checkedAt": "2026-11-20T09:00:00+00:00" }""", EarlierOptions));

        var earlier = JsonSerializer.Deserialize<EarlierEnvelope>(File.ReadAllText(JobsPath), EarlierOptions)!;

        EarlierSponsorshipStatus? Of(Guid id) => Assert.Single(earlier.Data, job => job.Id == id).Sponsorship?.Status;
        Assert.Equal(11, earlier.Data.Count);
        Assert.Equal(EarlierSponsorshipStatus.MENTIONED, Of(offer.Id));
        Assert.Equal(EarlierSponsorshipStatus.MENTIONED, Of(hedged.Id));
        Assert.Equal(EarlierSponsorshipStatus.EXCLUDED, Of(refusal.Id));
        // What an earlier build called a posting it could say nothing about.
        Assert.Equal(EarlierSponsorshipStatus.UNKNOWN, Of(unclear.Id));
        Assert.Equal(EarlierSponsorshipStatus.UNKNOWN, Of(silent.Id));
        Assert.Equal(EarlierSponsorshipStatus.MENTIONED, Of(corrected.Id));
        // The jobs it wrote itself are as it wrote them.
        Assert.Equal(EarlierSponsorshipStatus.MENTIONED, Of(Guid.Parse(Offer)));
        Assert.Equal(EarlierSponsorshipStatus.EXCLUDED, Of(Guid.Parse(Refusal)));
        Assert.Null(Of(Guid.Parse(NeverRead)));
        Assert.Equal("Offers Inc", Assert.Single(earlier.Data, job => job.Id == offer.Id).Company);
    }

    [Fact]
    public async Task WhatThisVersionWrites_ItReadsBackAsItWas_WithTheStatusBesideTheNameEarlierBuildsKnow()
    {
        var service = Service();
        var user = Guid.NewGuid();
        var written = new List<Job>
        {
            await CreateAsync(service, "Offers Inc", "Go. Visa sponsorship is available. We offer a relocation package."),
            await CreateAsync(service, "Hedges Inc", "Go. Sponsorship may be available for the right candidate."),
            await CreateAsync(service, "Refuses Inc", "Go. We do not provide visa sponsorship."),
            await CreateAsync(service, "Asks Inc", "Go. Do you require visa sponsorship?"),
            await CreateAsync(service, "Silent Inc", "Go and PostgreSQL.")
        };
        var told = await CreateAsync(service, "Told Me Inc", "Go and Redis.");
        written.Add((await service.SetSponsorshipAsync(told.Id, SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, "Their recruiter said so.", user, CancellationToken.None))!);

        var reloaded = await Jobs().ListAsync(CancellationToken.None);

        Assert.All(written, job => Assert.Equal(job.Sponsorship, Assert.Single(reloaded, stored => stored.Id == job.Id).Sponsorship));
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, Assert.Single(reloaded, stored => stored.Id == told.Id).Sponsorship!.Correction!.ReadFromPosting);

        using var file = JsonDocument.Parse(File.ReadAllText(JobsPath));
        (string Status, string? Reading) Stored(Guid id)
        {
            var sponsorship = file.RootElement.GetProperty("data").EnumerateArray().Single(job => job.GetProperty("id").GetGuid() == id).GetProperty("sponsorship");
            return (sponsorship.GetProperty("status").GetString()!, sponsorship.TryGetProperty("reading", out var reading) ? reading.GetString() : null);
        }

        Assert.Equal(("MENTIONED", "EXPLICITLY_AVAILABLE"), Stored(written[0].Id));
        Assert.Equal(("MENTIONED", "POSSIBLE_OR_CONSIDERED"), Stored(written[1].Id));
        Assert.Equal(("EXCLUDED", "EXPLICITLY_NOT_AVAILABLE"), Stored(written[2].Id));
        // A name every build knows needs nothing beside it.
        Assert.Equal(("UNKNOWN", null), Stored(written[3].Id));
        Assert.Equal(("UNKNOWN", "NOT_MENTIONED"), Stored(written[4].Id));
        Assert.Equal(("EXCLUDED", "EXPLICITLY_NOT_AVAILABLE"), Stored(told.Id));
        // And a job an earlier build wrote, saved again beside the others, is as it was.
        Assert.Equal(("MENTIONED", null), Stored(Guid.Parse(Offer)));
        // What follows from the status is not stored beside it.
        Assert.DoesNotContain("saysNotAvailable", File.ReadAllText(JobsPath), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AMatchWithItsBreakdown_IsWrittenToTheFile_ReadBackAsItWas_AndReadByAnEarlierBuildWithoutIt()
    {
        var matchedAt = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
        var fit = new JobFitBreakdown(1,
            [
                new JobFitComponent(JobFitComponents.RequiredSkills, "Required skills", 45, 23, "1 of 2 are covered by your verified skills.", ["C#"], ["Kafka"]),
                new JobFitComponent(JobFitComponents.WorkMode, "Work mode", 5, null, "The posting mentions no work mode.", [], [])
            ],
            45, ["Only 45 of 100 points could be evaluated, so the score rests on little."]);
        var job = (await CreateAsync(Service(), "Fits Inc", "C# and Kafka."))
            .WithAnalysis(new JobAnalysis(["C#", "Kafka"], [], "Senior", "s", [], matchedAt))
            .WithMatch(new JobMatch(51, ["C#"], ["Kafka"], "r", matchedAt, fit), 50);
        await Jobs().UpsertAsync(job, CancellationToken.None);

        var reloaded = Assert.Single(await Jobs().ListAsync(CancellationToken.None), stored => stored.Id == job.Id);

        Assert.Equal(JobStatus.QUALIFIED, reloaded.Status);
        Assert.Equal(51, reloaded.Match!.Score);
        Assert.Equal(1, reloaded.Match.Fit!.RulesVersion);
        Assert.Equal(45, reloaded.Match.Fit.EvaluatedWeight);
        Assert.Equal(fit.Warnings, reloaded.Match.Fit.Warnings);
        Assert.Equal(23, reloaded.Match.Fit.Components[0].Points);
        Assert.Equal(["Kafka"], reloaded.Match.Fit.Components[0].Missing);
        // A part that could not be evaluated is stored as that, not as a part that earned nothing.
        Assert.Null(reloaded.Match.Fit.Components[1].Points);
        Assert.True(reloaded.Match.Fit.RestsOnRequiredSkills());

        var file = File.ReadAllText(JobsPath);
        Assert.Contains("\"fit\"", file);
        Assert.Contains("\"points\": null", file);
        // Only what was worked out is stored, not what is asked of it.
        Assert.DoesNotContain("restsOnRequiredSkills", file, StringComparison.OrdinalIgnoreCase);

        // A build from before the breakdown reads the job with its score, and passes over what it does not know.
        var earlier = Assert.Single(JsonSerializer.Deserialize<EarlierEnvelope>(file, EarlierOptions)!.Data, stored => stored.Id == job.Id);
        using var document = JsonDocument.Parse(file);
        var match = document.RootElement.GetProperty("data").EnumerateArray().Single(stored => stored.GetProperty("id").GetGuid() == job.Id).GetProperty("match");
        var earlierMatch = JsonSerializer.Deserialize<EarlierMatch>(match.GetRawText(), EarlierOptions)!;
        Assert.Equal("Fits Inc", earlier.Company);
        Assert.Equal(JobStatus.QUALIFIED, earlier.Status);
        Assert.Equal(51, earlierMatch.Score);
        Assert.Equal(["C#"], earlierMatch.MatchedSkills);
        Assert.Equal(["Kafka"], earlierMatch.MissingSkills);
    }

    [Fact]
    public async Task WhereAPostingStandsAtItsSource_IsWrittenToTheFile_ReadBack_AndPassedOverByAnEarlierBuild()
    {
        // Step 2.6. Jobs of earlier versions know nothing of where their posting stands, and are not marked.
        var earlierJobs = await Jobs().ListAsync(CancellationToken.None);
        Assert.All(earlierJobs, job =>
        {
            Assert.Equal((null, null, null, null), (job.ExternalId, job.PostedAt, job.LastSeenAt, job.LastCheckedAt));
            Assert.False(job.NoLongerListed());
        });

        var seen = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var posted = new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
        var changed = await Service().SightAllAsync(job => job.Id == Guid.Parse(Offer) ? job.Sighted(seen, seen.AddDays(5), "offers/1", posted).Sighted(null, seen.AddDays(6)) : job, CancellationToken.None);

        Assert.Equal(1, changed);
        var reloaded = Assert.Single(await Jobs().ListAsync(CancellationToken.None), job => job.Id == Guid.Parse(Offer));
        Assert.Equal(("offers/1", posted, seen, seen.AddDays(6)), (reloaded.ExternalId, reloaded.PostedAt, reloaded.LastSeenAt, reloaded.LastCheckedAt));
        Assert.True(reloaded.NoLongerListed());
        var file = File.ReadAllText(JobsPath);
        Assert.Contains("\"externalId\": \"offers/1\"", file);
        Assert.Contains("\"lastCheckedAt\"", file);
        // What is worked out from it is not stored.
        Assert.DoesNotContain("noLongerListed", file, StringComparison.OrdinalIgnoreCase);
        // A build from before reads the job, and passes over what it does not know.
        var earlier = Assert.Single(JsonSerializer.Deserialize<EarlierEnvelope>(file, EarlierOptions)!.Data, job => job.Id == Guid.Parse(Offer));
        Assert.Equal(("Offers GmbH", "https://boards.example.com/offers/1"), (earlier.Company, earlier.Url));
    }

    [Fact]
    public async Task AStatusNameThisBuildDoesNotKnow_IsPassedOver_AndTheFileIsNotSetAside()
    {
        // As a later build might write it: the name every build knows, and beside it one that only the later build knows.
        File.WriteAllText(JobsPath, EarlierJobs.Replace(
            "\"sponsorship\": { \"status\": \"EXCLUDED\", \"matchedPhrase\": \"no visa sponsorship\"",
            "\"sponsorship\": { \"status\": \"EXCLUDED\", \"reading\": \"NOT_AVAILABLE_UNTIL_PROBATION_ENDS\", \"matchedPhrase\": \"no visa sponsorship\""));
        Assert.Contains("NOT_AVAILABLE_UNTIL_PROBATION_ENDS", File.ReadAllText(JobsPath));

        var stored = await Jobs().ListAsync(CancellationToken.None);

        Assert.Equal(5, stored.Count);
        Assert.Equal(SponsorshipStatus.EXCLUDED, Assert.Single(stored, job => job.Id == Guid.Parse(Refusal)).Sponsorship!.Status);
        Assert.Empty(Directory.GetFiles(directory, "*.corrupt.*"));
    }

    [Fact]
    public async Task ANameThatStandsTwiceInAnEntryChangedByHand_IsReadAsTheLastOne_AndTheFileIsNotSetAside()
    {
        // Second review, issue 11: such an entry made every load fail, with an error that is not the one a damaged
        // file is set aside for.
        File.WriteAllText(JobsPath, EarlierJobs.Replace(
            "\"sponsorship\": { \"status\": \"EXCLUDED\", \"matchedPhrase\": \"no visa sponsorship\"",
            "\"sponsorship\": { \"status\": \"MENTIONED\", \"reading\": \"POSSIBLE_OR_CONSIDERED\", \"status\": \"EXCLUDED\", \"reading\": \"EXPLICITLY_NOT_AVAILABLE\", \"matchedPhrase\": \"no visa sponsorship\""));

        var stored = await Jobs().ListAsync(CancellationToken.None);

        Assert.Equal(5, stored.Count);
        var refusal = Assert.Single(stored, job => job.Id == Guid.Parse(Refusal)).Sponsorship!;
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, refusal.Status);
        Assert.Equal("no visa sponsorship", refusal.MatchedPhrase);
        Assert.Empty(Directory.GetFiles(directory, "*.corrupt.*"));
    }

    [Theory]
    [InlineData("42")]
    [InlineData("-1")]
    public async Task ANumberThatIsNoStatus_IsReadAsUnknown_AndTheFileCanBeSavedAgain(string number)
    {
        // Such a file loaded, and then every save of the jobs failed.
        File.WriteAllText(JobsPath, EarlierJobs.Replace(
            "\"sponsorship\": { \"status\": \"EXCLUDED\", \"matchedPhrase\": \"no visa sponsorship\"",
            $"\"sponsorship\": {{ \"status\": {number}, \"matchedPhrase\": \"no visa sponsorship\""));
        var service = Service();

        var before = await Jobs().ListAsync(CancellationToken.None);
        var dismissed = await service.DismissAsync(Guid.Parse(Offer), Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(SponsorshipStatus.UNKNOWN, Assert.Single(before, job => job.Id == Guid.Parse(Refusal)).Sponsorship!.Status);
        Assert.NotNull(dismissed);
        using var file = JsonDocument.Parse(File.ReadAllText(JobsPath));
        var written = file.RootElement.GetProperty("data").EnumerateArray().Single(job => job.GetProperty("id").GetString() == Refusal).GetProperty("sponsorship");
        Assert.Equal("UNKNOWN", written.GetProperty("status").GetString());
        Assert.False(written.TryGetProperty("reading", out _));
        Assert.Equal(5, (await Jobs().ListAsync(CancellationToken.None)).Count);
    }

    [Fact]
    public async Task ANumberThatIsAStatus_IsReadAsThatStatus_AsThePlainReaderReadsIt()
    {
        // 2 is EXCLUDED in the order the statuses were first written in.
        File.WriteAllText(JobsPath, EarlierJobs.Replace(
            "\"sponsorship\": { \"status\": \"MENTIONED\", \"matchedPhrase\": \"relocation package\"",
            "\"sponsorship\": { \"status\": 2, \"matchedPhrase\": \"relocation package\""));

        var stored = await Jobs().ListAsync(CancellationToken.None);

        Assert.Equal(SponsorshipStatus.EXCLUDED, Assert.Single(stored, job => job.Id == Guid.Parse(RelocationOnly)).Sponsorship!.Status);
    }

    private static Task<Job> CreateAsync(JobService service, string company, string description) =>
        service.CreateAsync("Engineer", company, "Berlin, Germany", "MANUAL", null, description, Guid.NewGuid(), CancellationToken.None);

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
        // Step 2.3: nothing is decided for the user about remote roles without a place, and no place is listed.
        Assert.Null(loaded.IncludeRemoteWithoutArea);
        Assert.Empty(loaded.LocationKeywords);
        // Step 2.4: no fit score of the user's own, so the one of the configuration applies.
        Assert.Null(loaded.MinimumFitScore);
        // Step 2.5: no job source is switched off.
        Assert.Empty(loaded.DisabledSources);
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
            MinimumSkillCoveragePercent = 45,
            MinimumFitScore = 70,
            IncludeRemoteWithoutArea = false,
            LocationKeywords = ["Rhein-Main", "Leiden"],
            DisabledSources = ["Lever"]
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
        Assert.Equal(70, reloaded.MinimumFitScore);
        Assert.False(reloaded.IncludeRemoteWithoutArea);
        Assert.Equal(["Rhein-Main", "Leiden"], reloaded.LocationKeywords);
        Assert.Equal(["Lever"], reloaded.DisabledSources);
        // What was there before is still there.
        Assert.Equal(["Germany", "Netherlands"], reloaded.PreferredCountries);
        Assert.Equal("€85,000", reloaded.SalaryExpectation);
        Assert.Equal("Needs sponsorship", reloaded.WorkAuthorization);
        var file = File.ReadAllText(Path.Combine(directory, "job-search-preferences.json"));
        Assert.Contains("\"roleFamilies\"", file);
        Assert.Contains("\"aliases\"", file);
        Assert.Contains("\"minimumSkillCoveragePercent\": 45", file);
        Assert.Contains("\"minimumFitScore\": 70", file);
        Assert.Contains("\"disabledSources\"", file);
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
                "disabledSources": [" Lever ", "lever", "", "Arbeitnow"],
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
        // A source is named once, without blanks around the name.
        Assert.Equal(["Lever", "Arbeitnow"], loaded.DisabledSources);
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

    // A job as a build from before this phase reads it: three status names, and nothing of what was added since.
    private enum EarlierSponsorshipStatus { UNKNOWN, MENTIONED, EXCLUDED }

    private sealed record EarlierEvidence(EarlierSponsorshipStatus Status, string? MatchedPhrase, string Source, DateTimeOffset CheckedAt);

    private sealed record EarlierJob(
        Guid Id, string Title, string Company, string Location, string Source, string? Url, string Description, JobStatus Status,
        DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, JobAnalysis? Analysis = null, JobMatch? Match = null,
        EarlierEvidence? Sponsorship = null, RecruiterContact? Recruiter = null, string? CountryCode = null);

    private sealed record EarlierEnvelope(int SchemaVersion, DateTimeOffset LastUpdated, List<EarlierJob> Data);

    // A match as a build from before the breakdown reads it.
    private sealed record EarlierMatch(int Score, IReadOnlyList<string> MatchedSkills, IReadOnlyList<string> MissingSkills, string Reason, DateTimeOffset MatchedAt);

    // The serializer options of those builds.
    private static readonly JsonSerializerOptions EarlierOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class ListAuditStore(List<AuditEvent> events) : IAuditStore
    {
        public Task AddAsync(AuditEvent entry, CancellationToken cancellationToken) { events.Add(entry); return Task.CompletedTask; }
        public Task<IReadOnlyList<AuditEvent>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AuditEvent>>(events);
    }
}
