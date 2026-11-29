using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

public sealed class JobDiscoveryServiceTests
{
    [Fact]
    public async Task DiscoverAsync_ImportsOnlySelectedCountryJobsWithVisaSponsorship()
    {
        var jobs = new InMemoryRepository<Job>(j => j.Id);
        var applications = new InMemoryRepository<JobApplication>(a => a.Id);
        var facts = new InMemoryRepository<CandidateFact>(f => f.Id);
        var auditStore = new InMemoryAuditStore();
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var jobService = new JobService(jobs, applications, audit, NullLogger<JobService>.Instance);
        var profileService = new CandidateProfileService(new InMemoryCandidateProfileRepository(
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", "Senior .NET Engineer", null)),
            NullLogger<CandidateProfileService>.Instance);
        var factService = new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance);

        await facts.UpsertAsync(CandidateFact.Create("SKILL", "C#", "C#", "seed").SetVerification(true), CancellationToken.None);
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "Azure", "Azure", "seed").SetVerification(true), CancellationToken.None);
        await facts.UpsertAsync(CandidateFact.Create("SKILL", ".NET", ".NET", "seed").SetVerification(true), CancellationToken.None);
        await facts.UpsertAsync(CandidateFact.Create("PREFERENCE", "Remote", "Remote", "seed").SetVerification(true), CancellationToken.None);

        var source = new FakeSource(
        [
            new DiscoveredJobPosting("1", "Senior .NET Engineer", "Contoso UK", "London, United Kingdom", "Fake", "https://example.com/1", "C#, Azure. Visa sponsorship available. Remote within UK.", []),
            new DiscoveredJobPosting("2", "Senior .NET Engineer", "Contoso DE", "Berlin, Germany", "Fake", "https://example.com/2", "C#, Azure. Visa sponsorship available. Hybrid in Germany.", []),
            new DiscoveredJobPosting("3", "Platform Engineer", "Fabrikam US", "Austin, United States", "Fake", "https://example.com/3", "Azure and Kubernetes. Visa sponsorship available.", [])
        ]);

        var service = new JobDiscoveryService([source], profileService, factService, new StubJobSearchPreferencesProvider(new JobSearchPreferences
        {
            PreferredCountries = ["Germany"],
            PreferredRoles = ["Senior .NET Engineer"],
            WorkMode = "Hybrid"
        }), jobService, audit, NullLogger<JobDiscoveryService>.Instance);

        var result = await service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        var imported = Assert.Single(result.Jobs);
        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.Skipped);
        Assert.Equal("Contoso DE", imported.Company);
        Assert.Contains("Germany", imported.Location);
        Assert.Contains(auditStore.Events, e => e.Action == "JOB_DISCOVERY_COMPLETED");
    }

    // Before Phase 2 one method, IsEligible, decided whether a job was listed: in a target country and with a
    // sponsorship keyword. The two questions are now answered separately. The first column is what IsEligible
    // returned for the row; it is exactly what the strict sponsorship setting lets through today.
    [Theory]
    [InlineData("Remote, US, Texas", "Celonis is headquartered in Munich, Germany. Visa sponsorship available.", false, false, SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("New York, US, New York", "Offices in London. Visa sponsorship available.", false, false, SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Berlin Office", "Visa sponsorship available.", true, true, SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Dubai", "Visa sponsorship available.", true, true, SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Singapore", "Visa sponsorship available.", true, true, SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Remote", "Remote within Europe. Visa sponsorship available.", true, true, SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Cardiff, London or Remote (UK)", "Great team.", false, true, SponsorshipStatus.NOT_MENTIONED)]
    public void TheCountryOfAJob_AndWhatItSaysAboutSponsorship_AreReadSeparately(string location, string description, bool listedUnderTheStrictSetting, bool inATargetCountry, SponsorshipStatus sponsorship)
    {
        var job = Job.Create("Engineer", "Contoso", location, "Fake", null, description);

        var inCountry = JobDiscoveryService.IsInTargetCountries(job.Location, job.Description, JobDiscoveryService.DefaultTargetCountries);
        var status = SponsorshipClassifier.For(job, DateTimeOffset.UtcNow).Status;

        Assert.Equal(inATargetCountry, inCountry);
        Assert.Equal(sponsorship, status);
        Assert.Equal(listedUnderTheStrictSetting, inCountry && SponsorshipFilterMode.STRICT.Accepts(status));
    }

    [Theory]
    [InlineData("C#, .NET, Azure and SQL Server. Visa sponsorship available.", 100)]
    [InlineData("C#, .NET, Azure, Kafka and Kubernetes. Visa sponsorship available.", 60)]
    [InlineData("Python and Django only.", 0)]
    public void SkillCoveragePercent_MeasuresShareOfRequiredSkillsOnResume(string description, int expected)
    {
        var posting = new DiscoveredJobPosting("1", "Backend Engineer", "Contoso", "Berlin, Germany", "Fake", "https://example.com/1", description, []);
        Assert.Equal(expected, JobDiscoveryService.SkillCoveragePercent(posting, ["C#", ".NET", "Azure", "SQL Server"]));
    }

    private sealed class FakeSource(IReadOnlyList<DiscoveredJobPosting> jobs) : IJobDiscoverySource
    {
        public string Name => "Fake";
        public Task<IReadOnlyList<DiscoveredJobPosting>> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken) => Task.FromResult(jobs);
    }

    [Fact]
    public async Task SkillDemand_UnderTheStrictSetting_CountsSkillsFromPostingsThatOfferSponsorship_AndFlagsGapsAgainstTheResume()
    {
        var (service, jobs, _) = await SkillDemandServiceAsync(SponsorshipFilterMode.STRICT);
        await jobs.UpsertAsync(Job.Create("Backend Engineer", "A", "London", "Fake", null, "C#, Azure and Kubernetes. Visa sponsorship available."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Platform Engineer", "B", "Berlin, Germany", "Fake", null, "Kubernetes, Terraform and Go. Visa sponsorship available."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Engineer", "C", "Austin, US", "Fake", null, "Kubernetes, Rust, Java. Visa sponsorship available."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Engineer", "D", "London", "Fake", null, "Kubernetes, Rust, Java. Great team."), CancellationToken.None);

        var report = await service.SkillDemandAsync(CancellationToken.None);

        Assert.Equal(SponsorshipFilterMode.STRICT, report.SponsorshipMode);
        Assert.Equal(2, report.Postings);
        var kubernetes = Assert.Single(report.Skills, s => s.Skill == "Kubernetes");
        Assert.Equal(2, kubernetes.Postings);
        Assert.Equal(100, kubernetes.PercentOfPostings);
        Assert.False(kubernetes.OnResume);
        Assert.True(Assert.Single(report.Skills, s => s.Skill == "C#").OnResume);
        Assert.DoesNotContain(report.Skills, s => s.Skill == "Rust");
        Assert.Contains(report.Countries, c => c.Country == "United Kingdom");
        Assert.Contains(report.Countries, c => c.Country == "Germany");
    }

    [Theory]
    [InlineData(SponsorshipFilterMode.RELAXED, 2, true, false)]
    [InlineData(SponsorshipFilterMode.OFF, 3, true, true)]
    public async Task SkillDemand_CountsThePostingsThatTheSponsorshipSettingLetsThrough(SponsorshipFilterMode mode, int postings, bool countsTheSilentPosting, bool countsTheRefusal)
    {
        var (service, jobs, _) = await SkillDemandServiceAsync(mode);
        await jobs.UpsertAsync(Job.Create("Backend Engineer", "A", "London", "Fake", null, "C#, Azure and Kubernetes. Visa sponsorship available."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Engineer", "D", "London", "Fake", null, "Kubernetes, Rust, Java. Great team."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Engineer", "E", "Berlin, Germany", "Fake", null, "Kubernetes, Scala, Kafka. We do not provide visa sponsorship."), CancellationToken.None);

        var report = await service.SkillDemandAsync(CancellationToken.None);

        Assert.Equal(mode, report.SponsorshipMode);
        Assert.Equal(postings, report.Postings);
        Assert.Equal(countsTheSilentPosting, report.Skills.Any(s => s.Skill == "Rust"));
        Assert.Equal(countsTheRefusal, report.Skills.Any(s => s.Skill == "Scala"));
    }

    private static async Task<(JobDiscoveryService Service, InMemoryRepository<Job> Jobs, InMemoryAuditStore Audit)> SkillDemandServiceAsync(SponsorshipFilterMode mode)
    {
        var jobs = new InMemoryRepository<Job>(j => j.Id);
        var facts = new InMemoryRepository<CandidateFact>(f => f.Id);
        var auditStore = new InMemoryAuditStore();
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var jobService = new JobService(jobs, new InMemoryRepository<JobApplication>(a => a.Id), audit, NullLogger<JobService>.Instance);
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "C#", "C#", "seed").SetVerification(true), CancellationToken.None);
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "Azure", "Azure", "seed").SetVerification(true), CancellationToken.None);
        var service = new JobDiscoveryService([], new CandidateProfileService(new InMemoryCandidateProfileRepository(
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", "Engineer", null)), NullLogger<CandidateProfileService>.Instance),
            new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance),
            new StubJobSearchPreferencesProvider(new JobSearchPreferences { SponsorshipMode = mode }), jobService, audit, NullLogger<JobDiscoveryService>.Instance);
        return (service, jobs, auditStore);
    }

    private static readonly DiscoveredJobPosting Offer = new("offer", "Backend Engineer", "Offers GmbH", "Berlin, Germany", "Fake", "https://example.com/offer", "C#, .NET and Azure. Visa sponsorship is available.", []);
    private static readonly DiscoveredJobPosting Hedged = new("hedged", "Backend Engineer", "Hedges GmbH", "Berlin, Germany", "Fake", "https://example.com/hedged", "C#, .NET and Azure. Sponsorship may be available for the right candidate.", []);
    private static readonly DiscoveredJobPosting Silent = new("silent", "Backend Engineer", "Silent GmbH", "Berlin, Germany", "Fake", "https://example.com/silent", "C#, .NET and Azure. Hybrid working.", []);
    private static readonly DiscoveredJobPosting Refusal = new("refusal", "Backend Engineer", "Refuses GmbH", "Berlin, Germany", "Fake", "https://example.com/refusal", "C#, .NET and Azure. We do not provide visa sponsorship.", []);

    [Theory]
    [InlineData(SponsorshipFilterMode.STRICT, new[] { "Offers GmbH" })]
    [InlineData(SponsorshipFilterMode.RELAXED, new[] { "Hedges GmbH", "Offers GmbH", "Silent GmbH" })]
    [InlineData(SponsorshipFilterMode.OFF, new[] { "Hedges GmbH", "Offers GmbH", "Refuses GmbH", "Silent GmbH" })]
    public async Task DiscoverAsync_ImportsWhatTheSponsorshipSettingLetsThrough(SponsorshipFilterMode mode, string[] importedCompanies)
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], SponsorshipMode = mode },
            [Offer, Hedged, Silent, Refusal]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(mode, result.SponsorshipMode);
        Assert.Equal(importedCompanies, result.Jobs.Select(j => j.Company).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(importedCompanies.Length, result.Imported);
    }

    [Fact]
    public async Task DiscoverAsync_SaysHowManyPostingsTheSponsorshipSettingLeftOut_AndWhy()
    {
        var strict = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], SponsorshipMode = SponsorshipFilterMode.STRICT },
            [Offer, Hedged, Silent, Refusal]);
        var relaxed = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, [Offer, Hedged, Silent, Refusal]);
        var off = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], SponsorshipMode = SponsorshipFilterMode.OFF },
            [Offer, Hedged, Silent, Refusal]);

        var strictNotes = (await strict.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None)).Notes;
        var relaxedNotes = (await relaxed.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None)).Notes;
        var offNotes = (await off.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None)).Notes;

        Assert.Contains(strictNotes, n => n.StartsWith("3 posting(s)") && n.Contains("do not say that visa sponsorship is available") && n.Contains("strict"));
        Assert.Contains(relaxedNotes, n => n.StartsWith("1 posting(s)") && n.Contains("say that visa sponsorship is not available"));
        Assert.DoesNotContain(offNotes, n => n.Contains("sponsorship"));
    }

    [Fact]
    public async Task DiscoverAsync_StoresTheSentenceEachStatusRestsOn_WithItsSourceAndTheRulesThatReadIt()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, [Offer, Silent]);

        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        var stored = await discovery.Jobs.ListAsync(CancellationToken.None);
        var offer = Assert.Single(stored, j => j.Company == "Offers GmbH").Sponsorship!;
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, offer.Status);
        Assert.Equal("Visa sponsorship is available.", offer.Snippet);
        Assert.Equal("https://example.com/offer", offer.SourceUrl);
        Assert.Equal("Fake", offer.Source);
        Assert.Equal(SponsorshipClassifier.Version, offer.ClassifierVersion);
        var silent = Assert.Single(stored, j => j.Company == "Silent GmbH").Sponsorship!;
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, silent.Status);
        Assert.Null(silent.Snippet);
    }

    [Fact]
    public async Task DiscoverAsync_WhenAPostingChanged_ReadsItAgain_ButKeepsTheStatusTheUserChose()
    {
        var userId = Guid.NewGuid();
        var postings = new List<DiscoveredJobPosting> { Offer, Silent };
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var first = await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);
        var offerJob = Assert.Single(first.Jobs, j => j.Company == "Offers GmbH");
        var silentJob = Assert.Single(first.Jobs, j => j.Company == "Silent GmbH");
        await discovery.JobService.SetSponsorshipAsync(silentJob.Id, SponsorshipStatus.EXPLICITLY_AVAILABLE, "Confirmed by the recruiter.", userId, CancellationToken.None);

        // Both postings change. The first is now hedged; the second says something new that is still not about sponsorship.
        postings[0] = Offer with { Description = "C#, .NET and Azure. Sponsorship may be available for the right candidate." };
        postings[1] = Silent with { Description = "C#, .NET and Azure. Hybrid working, two days a week in the office." };
        var second = await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);

        Assert.Equal(2, second.Updated);
        var stored = await discovery.Jobs.ListAsync(CancellationToken.None);
        var reread = Assert.Single(stored, j => j.Id == offerJob.Id).Sponsorship!;
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, reread.Status);
        Assert.Null(reread.Correction);
        var kept = Assert.Single(stored, j => j.Id == silentJob.Id).Sponsorship!;
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, kept.Status);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, kept.Correction!.ReadFromPosting);
        Assert.Equal("Confirmed by the recruiter.", kept.Correction.Note);
    }

    private sealed record Discovery(JobDiscoveryService Service, JobService JobService, InMemoryRepository<Job> Jobs, InMemoryAuditStore Audit);

    /// <summary>A discovery service over the given postings, for a candidate whose verified skills are C#, .NET and Azure.</summary>
    private static async Task<Discovery> DiscoveryAsync(JobSearchPreferences preferences, IReadOnlyList<DiscoveredJobPosting> postings)
    {
        var jobs = new InMemoryRepository<Job>(j => j.Id);
        var facts = new InMemoryRepository<CandidateFact>(f => f.Id);
        var auditStore = new InMemoryAuditStore();
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var jobService = new JobService(jobs, new InMemoryRepository<JobApplication>(a => a.Id), audit, NullLogger<JobService>.Instance);
        foreach (var skill in new[] { "C#", ".NET", "Azure" })
            await facts.UpsertAsync(CandidateFact.Create("SKILL", skill, skill, "seed").SetVerification(true), CancellationToken.None);
        var service = new JobDiscoveryService([new FakeSource(postings)], new CandidateProfileService(new InMemoryCandidateProfileRepository(
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", "Backend Engineer", null)), NullLogger<CandidateProfileService>.Instance),
            new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance),
            new StubJobSearchPreferencesProvider(preferences), jobService, audit, NullLogger<JobDiscoveryService>.Instance);
        return new Discovery(service, jobService, jobs, auditStore);
    }

    private sealed class StubJobSearchPreferencesProvider(JobSearchPreferences current) : IJobSearchPreferencesProvider
    {
        public Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken) => Task.FromResult(current);
        public Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class InMemoryRepository<T>(Func<T, Guid> id) : IRepository<T> where T : class
    {
        private readonly List<T> items = [];
        public Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<T>>(items.ToList());
        public Task<T?> GetAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult(items.FirstOrDefault(i => id(i) == key));
        public Task UpsertAsync(T item, CancellationToken cancellationToken)
        {
            items.RemoveAll(i => id(i) == id(item));
            items.Add(item);
            return Task.CompletedTask;
        }
        public Task<bool> DeleteAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult(items.RemoveAll(i => id(i) == key) > 0);
    }

    private sealed class InMemoryAuditStore : IAuditStore
    {
        public List<AuditEvent> Events { get; } = [];
        public Task AddAsync(AuditEvent entry, CancellationToken cancellationToken) { Events.Add(entry); return Task.CompletedTask; }
        public Task<IReadOnlyList<AuditEvent>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AuditEvent>>(Events);
    }

    private sealed class InMemoryCandidateProfileRepository(CandidateProfile profile) : ICandidateProfileRepository
    {
        private CandidateProfile current = profile;
        public Task<CandidateProfile?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(current.Id == id ? current : null);
        public Task SaveAsync(CandidateProfile profile, CancellationToken cancellationToken) { current = profile; return Task.CompletedTask; }
    }
}
