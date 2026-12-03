using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

public sealed class JobDiscoveryServiceTests
{
    // The countries a search starts from. They were a list in JobDiscoveryService until Phase 2, step 2.2; they are
    // configuration now (Discovery:Defaults), so a test that relies on them names them.
    private static readonly string[] StartingCountries =
    [
        "United Kingdom", "Germany", "Netherlands", "Ireland", "France", "Belgium", "Luxembourg", "Switzerland",
        "Sweden", "Norway", "Denmark", "Finland", "Iceland", "Austria", "Spain", "Portugal", "Italy", "Malta", "Greece", "Cyprus",
        "Poland", "Czech Republic", "Slovakia", "Hungary", "Romania", "Bulgaria", "Croatia", "Slovenia", "Serbia",
        "Estonia", "Latvia", "Lithuania", "Other European Countries", "Singapore", "United Arab Emirates"
    ];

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
            audit, NullLogger<CandidateProfileService>.Instance);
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

        var inCountry = JobDiscoveryService.IsInTargetCountries(job.Location, job.Description, StartingCountries);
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
        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken) => Task.FromResult(JobSourceResult.Complete(jobs));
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

    [Fact]
    public async Task SkillDemand_OverADateRange_CountsTheJobsFoundFromItsStart_AndBeforeItsEnd()
    {
        var (service, jobs, _) = await SkillDemandServiceAsync(SponsorshipFilterMode.OFF);
        var start = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
        var end = start.AddDays(30);
        foreach (var (company, found, skill) in new[] { ("A", start.AddTicks(-1), "Rust"), ("B", start, "Kafka"), ("C", end.AddTicks(-1), "Scala"), ("D", end, "Haskell") })
            await jobs.UpsertAsync(Job.Create("Engineer", company, "London", "Fake", null, $"{skill} and Java.") with { CreatedAt = found }, CancellationToken.None);

        var report = await service.SkillDemandAsync(CancellationToken.None, start, end);

        Assert.Equal(2, report.Postings);
        Assert.Equal(["Java", "Kafka", "Scala"], report.Skills.Select(s => s.Skill).Order());
        Assert.Equal(4, (await service.SkillDemandAsync(CancellationToken.None)).Postings);
    }

    private static async Task<(JobDiscoveryService Service, InMemoryRepository<Job> Jobs, InMemoryAuditStore Audit)> SkillDemandServiceAsync(SponsorshipFilterMode mode, JobSearchPreferences? preferences = null)
    {
        var jobs = new InMemoryRepository<Job>(j => j.Id);
        var facts = new InMemoryRepository<CandidateFact>(f => f.Id);
        var auditStore = new InMemoryAuditStore();
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var jobService = new JobService(jobs, new InMemoryRepository<JobApplication>(a => a.Id), audit, NullLogger<JobService>.Instance);
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "C#", "C#", "seed").SetVerification(true), CancellationToken.None);
        await facts.UpsertAsync(CandidateFact.Create("SKILL", "Azure", "Azure", "seed").SetVerification(true), CancellationToken.None);
        var service = new JobDiscoveryService([], new CandidateProfileService(new InMemoryCandidateProfileRepository(
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", "Engineer", null)), audit, NullLogger<CandidateProfileService>.Instance),
            new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance),
            new StubJobSearchPreferencesProvider(preferences ?? new JobSearchPreferences { SponsorshipMode = mode }), jobService, audit, NullLogger<JobDiscoveryService>.Instance,
            defaults: new JobDiscoveryDefaults { Countries = StartingCountries });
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

    [Fact]
    public async Task DiscoverAsync_WhenAPostingChanged_KeepsWhatWasSavedOnTheJob_AfterTheListOfJobsWasRead()
    {
        var userId = Guid.NewGuid();
        var postings = new List<DiscoveredJobPosting> { Silent };
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var job = Assert.Single((await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None)).Jobs);
        postings[0] = Silent with { Description = "C#, .NET and Azure. Hybrid working, two days a week in the office." };
        // The run has read the stored jobs. Before it refreshes this one, the user sets a status of their own and records a contact.
        discovery.Jobs.AfterNextList = async () =>
        {
            await discovery.JobService.SetSponsorshipAsync(job.Id, SponsorshipStatus.EXPLICITLY_AVAILABLE, "Confirmed by the recruiter.", userId, CancellationToken.None);
            await discovery.JobService.SetRecruiterContactAsync(job.Id, RecruiterContactStatus.USER_PROVIDED, "Sam Reed", "sam.reed@example.com", "The company's careers page", userId, CancellationToken.None);
        };

        var second = await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);

        Assert.Equal(1, second.Updated);
        var stored = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None));
        Assert.Equal("C#, .NET and Azure. Hybrid working, two days a week in the office.", stored.Description);
        // Written back as the run read it, the job would have lost both.
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, stored.Sponsorship!.Status);
        Assert.Equal("Confirmed by the recruiter.", stored.Sponsorship.Correction!.Note);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, stored.Sponsorship.Correction.ReadFromPosting);
        Assert.Equal("sam.reed@example.com", stored.Recruiter!.Email);
        Assert.Equal(stored.Sponsorship.Status, Assert.Single(second.Jobs).Sponsorship!.Status);
    }

    [Fact]
    public async Task DiscoverAsync_DoesNotBringBackAJobThatWasDeleted_AfterTheListOfJobsWasRead()
    {
        var userId = Guid.NewGuid();
        var postings = new List<DiscoveredJobPosting> { Silent, Offer };
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var first = await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);
        var silent = Assert.Single(first.Jobs, j => j.Company == "Silent GmbH");
        postings[0] = Silent with { Description = "C#, .NET and Azure. Hybrid working, two days a week in the office." };
        discovery.Jobs.AfterNextList = async () => Assert.True(await discovery.JobService.DeleteAsync(silent.Id, userId, CancellationToken.None));

        var second = await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);

        Assert.Equal(0, second.Updated);
        Assert.Equal(["Offers GmbH"], Companies(second));
        Assert.Equal("Offers GmbH", Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None)).Company);
    }

    // ---- Phase 2, step 2.2: the search follows the user's preferences, and says when it ran on starting values.

    private static DiscoveredJobPosting Posting(string company, string location, string description = "C#, .NET and Azure. Hybrid working.", string title = "Backend Engineer") =>
        new(company, title, company, location, "Fake", $"https://example.com/{company.ToLowerInvariant().Replace(' ', '-')}", description, []);

    private static string[] Companies(JobDiscoveryResult result) => result.Jobs.Select(job => job.Company).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task WithNoCountryOfTheUsersOwn_TheStartingCountriesAreSearched_AndTheResultSaysSo()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredRoles = ["Backend Engineer"] },
            [Posting("Berlin GmbH", "Berlin, Germany"), Posting("Austin Inc", "Austin, United States")],
            new JobDiscoveryDefaults { Countries = ["Germany", "Ireland"] });

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Berlin GmbH"], Companies(result));
        Assert.Contains("You have not chosen target countries, so the starting values were searched: Germany, Ireland. Choose your own in Settings.", result.Notes);
    }

    [Fact]
    public async Task TheUsersCountries_AreSearched_NotTheStartingOnes()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Netherlands"], PreferredRoles = ["Backend Engineer"] },
            [Posting("Berlin GmbH", "Berlin, Germany"), Posting("Amsterdam BV", "Amsterdam, Netherlands")],
            new JobDiscoveryDefaults { Countries = ["Germany"], RoleFamilies = [new RoleFamily { Name = "Data Engineer" }] });

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Amsterdam BV"], Companies(result));
        Assert.DoesNotContain(result.Notes, note => note.Contains("starting values"));
    }

    [Fact]
    public async Task WithNoCountryAtAll_PostingsFromEveryCountryAreConsidered_AndTheResultSaysSo()
    {
        // No country saved and none in the configuration. The application names none of its own.
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredRoles = ["Backend Engineer"] },
            [Posting("Berlin GmbH", "Berlin, Germany"), Posting("Austin Inc", "Austin, United States")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Austin Inc", "Berlin GmbH"], Companies(result));
        Assert.Contains("No target country is set, so postings from every country were considered. Choose countries in Settings.", result.Notes);
    }

    [Fact]
    public async Task WithNoRoleOfTheUsersOwn_TheResultSaysThatTheStartingRolesRankedThePostings()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"] }, [Posting("Berlin GmbH", "Berlin, Germany")],
            new JobDiscoveryDefaults { RoleFamilies = [new RoleFamily { Name = "Software Engineer" }, new RoleFamily { Name = "Backend Engineer" }] });

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Contains("You have not saved a role, so the starting values were used to rank the postings: Software Engineer, Backend Engineer. Save your own in Settings.", result.Notes);
    }

    // The candidate's verified skills are C#, .NET and Azure. Each posting names enough skills for a share to be worked out.
    private static readonly DiscoveredJobPosting AllThree = Posting("Full GmbH", "Berlin, Germany", "C#, .NET and Azure. Hybrid working.");
    private static readonly DiscoveredJobPosting ThreeOfFive = Posting("Most GmbH", "Berlin, Germany", "C#, .NET, Azure, Kafka and Kubernetes. Hybrid working.");
    private static readonly DiscoveredJobPosting OneOfThree = Posting("Some GmbH", "Berlin, Germany", "Azure, Kafka and Kubernetes. Hybrid working.");
    private static readonly DiscoveredJobPosting NoneOfThree = Posting("None GmbH", "Berlin, Germany", "Python, Django and Kafka. Hybrid working.");
    private static readonly DiscoveredJobPosting TooFewToMeasure = Posting("Vague GmbH", "Berlin, Germany", "We build software with C#. Hybrid working.");

    [Theory]
    [InlineData(null, new[] { "Full GmbH", "Most GmbH" }, 3)]
    [InlineData(60, new[] { "Full GmbH", "Most GmbH" }, 3)]
    [InlineData(61, new[] { "Full GmbH" }, 4)]
    [InlineData(30, new[] { "Full GmbH", "Most GmbH", "Some GmbH" }, 2)]
    [InlineData(0, new[] { "Full GmbH", "Most GmbH", "None GmbH", "Some GmbH", "Vague GmbH" }, 0)]
    public async Task TheMinimumSkillMatch_IsTheUsers_AndDecidesWhatIsImported(int? minimum, string[] imported, int below)
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], MinimumSkillCoveragePercent = minimum },
            [AllThree, ThreeOfFive, OneOfThree, NoneOfThree, TooFewToMeasure]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(imported, Companies(result));
        Assert.Equal(minimum ?? JobDiscoveryDefaults.StandardMinimumSkillCoveragePercent, result.MinimumSkillCoveragePercent);
        Assert.Equal(below, result.BelowSkillThreshold);
        Assert.Equal(below, result.Borderline.Count);
    }

    [Fact]
    public async Task PostingsBelowTheMinimum_AreCountedAndTheClosestAreShown_NotDroppedWithoutAWord()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], MinimumSkillCoveragePercent = 80 },
            [AllThree, ThreeOfFive, OneOfThree, NoneOfThree, TooFewToMeasure]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Full GmbH"], Companies(result));
        Assert.Contains("4 posting(s) in scope were not imported because less than 80% of the skills they name are among your verified skills. 1 of them names fewer than 3 skills that this app knows, so no share could be worked out. The closest are listed with this result. Change the minimum skill match in Settings to import such postings.", result.Notes);
        // Best first, each with its share; a posting whose share could not be worked out says so with no number.
        Assert.Equal(["Most GmbH", "Some GmbH", "None GmbH", "Vague GmbH"], result.Borderline.Select(posting => posting.Company));
        Assert.Equal([60, 33, 0, null], result.Borderline.Select(posting => posting.SkillCoveragePercent));
        Assert.Equal("https://example.com/most-gmbh", result.Borderline[0].Url);
        // They are shown, not stored.
        Assert.Equal(["Full GmbH"], (await discovery.Jobs.ListAsync(CancellationToken.None)).Select(job => job.Company));
    }

    [Fact]
    public async Task OnlyTheClosestPostingsBelowTheMinimum_AreShown_AndAllOfThemAreCounted()
    {
        var postings = Enumerable.Range(1, JobDiscoveryResult.MaxBorderline + 5).Select(number => Posting($"Company {number:00}", "Berlin, Germany", "Azure, Kafka and Kubernetes.")).ToList();
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(result.Jobs);
        Assert.Equal(JobDiscoveryResult.MaxBorderline + 5, result.BelowSkillThreshold);
        Assert.Equal(JobDiscoveryResult.MaxBorderline, result.Borderline.Count);
    }

    [Fact]
    public async Task PostingsBeyondTheLimitOfARun_AreCountedAsSuch_NotAsAPoorMatch()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] },
            [Posting("A GmbH", "Berlin, Germany"), Posting("B GmbH", "Berlin, Germany"), Posting("C GmbH", "Berlin, Germany")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 2, CancellationToken.None);

        Assert.Equal(["A GmbH", "B GmbH"], Companies(result));
        Assert.Contains("1 more posting(s) matched and were not imported because this run was limited to 2. Search again to bring them in.", result.Notes);
        Assert.Equal(0, result.BelowSkillThreshold);
        Assert.DoesNotContain(result.Notes, note => note.Contains("less than"));
    }

    [Fact]
    public async Task TheLimitOfARun_IsOnWhatTheRunBringsIn_SoTheNextRunReachesThePostingsAfterTheBestOnes()
    {
        // Second review, issue 7: the best postings were taken first and then set aside as already stored, so with a
        // limit of two only two of five were ever imported, and every later run said that three more had matched.
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] },
            [.. new[] { "A", "B", "C", "D", "E" }.Select(name => Posting($"{name} GmbH", "Berlin, Germany"))]);
        var userId = Guid.NewGuid();

        var first = await discovery.Service.DiscoverAsync(userId, 2, CancellationToken.None);
        var second = await discovery.Service.DiscoverAsync(userId, 2, CancellationToken.None);
        var third = await discovery.Service.DiscoverAsync(userId, 2, CancellationToken.None);
        var fourth = await discovery.Service.DiscoverAsync(userId, 2, CancellationToken.None);

        Assert.Equal((2, 0), (first.Imported, first.Skipped));
        Assert.Contains("3 more posting(s) matched and were not imported because this run was limited to 2. Search again to bring them in.", first.Notes);
        Assert.Equal((2, 2), (second.Imported, second.Skipped));
        Assert.Contains("1 more posting(s) matched and were not imported because this run was limited to 2. Search again to bring them in.", second.Notes);
        Assert.Equal((1, 4), (third.Imported, third.Skipped));
        Assert.DoesNotContain(third.Notes, note => note.Contains("limited to"));
        // Nothing is left to bring in: the run finds what is stored, and stores nothing twice.
        Assert.Equal((0, 5), (fourth.Imported, fourth.Skipped));
        Assert.Equal(["A GmbH", "B GmbH", "C GmbH", "D GmbH", "E GmbH"], Companies(fourth));
        Assert.Equal(5, (await discovery.Jobs.ListAsync(CancellationToken.None)).Count);
    }

    [Fact]
    public async Task AStoredPostingWhoseTextHasChanged_CountsTowardsTheLimitOfARun_LikeANewOne()
    {
        var postings = new List<DiscoveredJobPosting> { Posting("A GmbH", "Berlin, Germany"), Posting("B GmbH", "Berlin, Germany"), Posting("C GmbH", "Berlin, Germany") };
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var userId = Guid.NewGuid();
        await discovery.Service.DiscoverAsync(userId, 3, CancellationToken.None);
        // Two of the three stored postings now have another text, and a fourth one is new.
        postings[0] = postings[0] with { Description = "C#, .NET and Azure. Hybrid working. Visa sponsorship is available." };
        postings[1] = postings[1] with { Description = "C#, .NET and Azure. Remote within Germany." };
        postings.Add(Posting("D GmbH", "Berlin, Germany"));

        var result = await discovery.Service.DiscoverAsync(userId, 2, CancellationToken.None);

        // Three postings would cost something: two are taken, whichever rank first, and the third waits for the next run.
        // The stored posting that is as it was costs nothing, wherever it ranks.
        Assert.Equal(2, result.Imported + result.Updated);
        Assert.True(result.Updated >= 1);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(3, result.Jobs.Count);
        Assert.Contains("1 more posting(s) matched and were not imported because this run was limited to 2. Search again to bring them in.", result.Notes);
    }

    [Fact]
    public async Task AJobTheUserAlreadyHas_ThatNowFallsBelowTheMinimum_IsNotListedAsNotImported_AndStaysWhereItIs()
    {
        // Second review, issue 11: such a posting was counted as "not imported" and shown under "are not stored";
        // putting it into the form from there made a second job of it.
        var postings = new List<DiscoveredJobPosting> { AllThree, ThreeOfFive };
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var userId = Guid.NewGuid();
        await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);
        Assert.Equal(2, (await discovery.Jobs.ListAsync(CancellationToken.None)).Count);
        // The employer rewrites one of the two: it now names one of the user's skills among three. A new posting is as far off.
        postings[1] = postings[1] with { Description = "Azure, Kafka and Kubernetes. Hybrid working." };
        postings.Add(OneOfThree);

        var result = await discovery.Service.DiscoverAsync(userId, 20, CancellationToken.None);

        Assert.Equal(["Some GmbH"], result.Borderline.Select(posting => posting.Company));
        Assert.Equal(1, result.BelowSkillThreshold);
        Assert.Contains(result.Notes, note => note.StartsWith("1 posting(s) in scope were not imported because less than 60%", StringComparison.Ordinal));
        Assert.Contains("1 of your jobs would not be imported now, because less than 60% of the skills they name are among your verified skills. They stay in your list.", result.Notes);
        var stored = await discovery.Jobs.ListAsync(CancellationToken.None);
        Assert.Equal(["Full GmbH", "Most GmbH"], stored.Select(job => job.Company).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithoutAVerifiedSkill_NothingCanBeMatched_AndTheResultSaysWhy()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, [AllThree], skills: []);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(result.Jobs);
        Assert.Contains("You have no verified skill, so no share of skills could be worked out for any posting. Verify your skills on the Profile page.", result.Notes);
        Assert.Null(Assert.Single(result.Borderline).SkillCoveragePercent);
    }

    [Fact]
    public async Task AnAliasOfARoleFamily_CountsAsTheRole()
    {
        // Both postings name the same skills, so only the title can order them. Without the alias neither title shares a
        // word with ".NET Developer", and the tie is broken by company name: "Aardvark" would be imported.
        var preferences = new JobSearchPreferences
        {
            PreferredCountries = ["Germany"],
            RoleFamilies = [new RoleFamily { Name = ".NET Developer", Aliases = ["C# Engineer"] }]
        };
        var discovery = await DiscoveryAsync(preferences, [Posting("Aardvark GmbH", "Berlin, Germany", title: "Platform Specialist"), Posting("Zebra GmbH", "Berlin, Germany", title: "C# Engineer")], currentRole: "Consultant");

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Zebra GmbH"], Companies(result));
    }

    [Fact]
    public async Task AnImportedJob_KeepsTheRoleFamilyItsTitleMatched_AndNoneForATitleThatMatchedNoneOfTheUsersRoles()
    {
        var preferences = new JobSearchPreferences
        {
            PreferredCountries = ["Germany"],
            RoleFamilies = [new RoleFamily { Name = ".NET Developer", Aliases = ["C# Engineer"] }]
        };
        var discovery = await DiscoveryAsync(preferences, [Posting("Zebra GmbH", "Berlin, Germany", title: "Senior C# Engineer"), Posting("Aardvark GmbH", "Berlin, Germany", title: "Platform Specialist")]);

        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 10, CancellationToken.None);

        var stored = await discovery.Jobs.ListAsync(CancellationToken.None);
        Assert.Equal(".NET Developer", Assert.Single(stored, job => job.Company == "Zebra GmbH").RoleFamily);
        Assert.Null(Assert.Single(stored, job => job.Company == "Aardvark GmbH").RoleFamily);

        // Without a role of the user's own, the profile's current role is looked for, and it is no role family.
        var currentRoleOnly = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"] }, [Posting("Zebra GmbH", "Berlin, Germany", title: "Support Consultant")], currentRole: "Support Consultant");
        await currentRoleOnly.Service.DiscoverAsync(Guid.NewGuid(), 10, CancellationToken.None);
        Assert.Null(Assert.Single(await currentRoleOnly.Jobs.ListAsync(CancellationToken.None)).RoleFamily);
    }

    // Review 3, finding 5. The current role of the profile used to count beside the roles the user saved, so a search
    // for a new kind of work kept bringing in the old kind.
    [Fact]
    public async Task TheCurrentRole_IsLookedForOnlyWhileTheUserHasSavedNoRoleOfTheirOwn()
    {
        // Both postings name the same skills, so only the title can order them, and a tie is broken by company name.
        IReadOnlyList<DiscoveredJobPosting> postings = [Posting("Aardvark GmbH", "Berlin, Germany", title: "Support Consultant"), Posting("Zebra GmbH", "Berlin, Germany", title: "C# Developer")];
        var ownRoles = new JobSearchPreferences { PreferredCountries = ["Germany"], RoleFamilies = [new RoleFamily { Name = "C# Developer" }] };
        var noRoles = new JobSearchPreferences { PreferredCountries = ["Germany"] };

        var own = await (await DiscoveryAsync(ownRoles, postings, currentRole: "Support Consultant")).Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);
        var none = await (await DiscoveryAsync(noRoles, postings, currentRole: "Support Consultant")).Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Zebra GmbH"], Companies(own));
        Assert.Equal(["Aardvark GmbH"], Companies(none));
    }

    [Fact]
    public async Task APostingInAPriorityCountry_RanksBeforeTheSamePostingElsewhere()
    {
        var preferences = new JobSearchPreferences { PreferredCountries = ["Germany", "Netherlands"], PriorityCountries = ["Netherlands"], PreferredRoles = ["Backend Engineer"] };
        var discovery = await DiscoveryAsync(preferences, [Posting("Aardvark GmbH", "Berlin, Germany"), Posting("Zebra BV", "Amsterdam, Netherlands")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Zebra BV"], Companies(result));
    }

    [Fact]
    public async Task APostingThatNamesAWorkModeTheUserAccepts_RanksBeforeOneThatDoesNot()
    {
        var preferences = new JobSearchPreferences { PreferredCountries = ["Germany"], WorkModes = ["Onsite", "Hybrid"], PreferredRoles = ["Backend Engineer"] };
        var discovery = await DiscoveryAsync(preferences,
            [Posting("Aardvark GmbH", "Berlin, Germany", "C#, .NET and Azure. Fully remote."), Posting("Zebra GmbH", "Berlin, Germany", "C#, .NET and Azure. On-site in Berlin.")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Zebra GmbH"], Companies(result));
    }

    // ---- Phase 2, step 2.3: where a posting is, and which role its title names

    [Fact]
    public async Task ARemotePostingThatNamesNoPlace_IsCounted_UntilTheUserLeavesSuchPostingsOut_AndTheResultSaysWhich()
    {
        DiscoveredJobPosting[] postings = [Posting("Berlin GmbH", "Berlin, Germany"), Posting("Nowhere Ltd", "Remote")];
        var counting = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var leavingOut = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], IncludeRemoteWithoutArea = false }, postings);

        var counted = await counting.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        var leftOut = await leavingOut.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        // Such a posting is not a role in every country. It is in scope or not as the user chose, and never without a word.
        Assert.Equal(["Berlin GmbH", "Nowhere Ltd"], Companies(counted));
        Assert.Contains("1 posting(s) are remote and do not say from where. They were treated as in scope, not as being in one of your countries. You can leave such postings out in Settings.", counted.Notes);
        Assert.Equal(["Berlin GmbH"], Companies(leftOut));
        Assert.Contains("1 posting(s) were left out because they are remote and do not say from where. You can count such postings in Settings.", leftOut.Notes);
    }

    [Fact]
    public async Task AHeadOfficeNamedInTheDescription_DoesNotPutAPostingInTheUsersCountries_AndASentenceAboutTheRoleDoes()
    {
        // Before this step, a location that named no place sent the whole description to be searched for a country,
        // so every remote role of a company "headquartered in Munich" was a role in Germany.
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], IncludeRemoteWithoutArea = false },
        [
            Posting("Head Office Inc", "Remote", "C#, .NET and Azure. We are headquartered in Munich, Germany."),
            Posting("Stated GmbH", "Remote", "C#, .NET and Azure. This role is remote within Germany."),
            Posting("Silent AG", "Hybrid", "C#, .NET and Azure. Our engineers in Germany enjoy it.")
        ]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Stated GmbH"], Companies(result));
        Assert.Contains(result.Notes, note => note.StartsWith("1 posting(s) were left out because they are remote and do not say from where."));
        Assert.Contains(result.Notes, note => note.StartsWith("1 posting(s) were left out because this app could not tell where the role is"));
    }

    [Fact]
    public async Task APostingInAWiderAreaThatATargetCountryLiesIn_IsInScope_AndRanksAfterOneInTheCountry()
    {
        var preferences = new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] };
        DiscoveredJobPosting[] postings = [Posting("Aardvark Ltd", "Remote - Europe"), Posting("Zebra GmbH", "Berlin, Germany"), Posting("Elsewhere Inc", "Remote - APAC")];
        var all = await DiscoveryAsync(preferences, postings);
        var oneOnly = await DiscoveryAsync(preferences, postings);

        var both = await all.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        var first = await oneOnly.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Aardvark Ltd", "Zebra GmbH"], Companies(both));
        // The same skills and the same title. The one in the country comes first, although "Aardvark" would by its name.
        Assert.Equal(["Zebra GmbH"], Companies(first));
    }

    [Fact]
    public async Task APostingThatOnlyNamesAWiderArea_IsNotInAPriorityCountry()
    {
        // Germany is the priority. "Remote - Europe" could be done from Germany, and is not a posting in Germany: it
        // does not rank before a posting that is in another of the user's countries.
        var preferences = new JobSearchPreferences { PreferredCountries = ["Germany", "Netherlands"], PriorityCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] };
        var discovery = await DiscoveryAsync(preferences, [Posting("Aardvark Ltd", "Remote - Europe"), Posting("Zebra BV", "Amsterdam, Netherlands")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Zebra BV"], Companies(result));
    }

    [Fact]
    public async Task APlaceTheUserListed_PutsAPostingInScope_ThatNoTargetCountryCovers()
    {
        DiscoveredJobPosting[] postings = [Posting("Tokyo KK", "Tokyo")];
        var without = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"] }, postings);
        var with = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany"], PreferredRoles = ["Backend Engineer"], LocationKeywords = ["Tokyo"] }, postings);

        var leftOut = await without.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        var found = await with.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(leftOut.Jobs);
        // The note says what the app could not do, and what the user can do about it.
        Assert.Contains("1 posting(s) were left out because this app could not tell where the role is, neither from their location nor from a sentence of their description. A place it does not know can be listed in Settings.", leftOut.Notes);
        Assert.Equal(["Tokyo KK"], Companies(found));
    }

    [Fact]
    public async Task ACountryTheAppKnowsNoCityOf_IsFoundByItsNameOnly_AndTheResultSaysSo()
    {
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Japan"], PreferredRoles = ["Backend Engineer"] },
            [Posting("Named KK", "Tokyo, Japan"), Posting("City KK", "Osaka")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Named KK"], Companies(result));
        Assert.Contains("Japan is not among the countries this app can tell from a city or another name, so only postings whose location has the name as you wrote it were found for it.", result.Notes);
    }

    [Fact]
    public async Task OtherEuropeanCountries_MeansWhatItSays()
    {
        // The name earlier versions offered. It found only postings that had the word "Europe" in them; a posting in
        // France was not in "other European countries" unless France was chosen as well.
        var discovery = await DiscoveryAsync(new JobSearchPreferences { PreferredCountries = ["Germany", "Other European Countries"], PreferredRoles = ["Backend Engineer"] },
            [Posting("Paris SAS", "Paris, France"), Posting("Remote Europe Ltd", "Remote - EMEA"), Posting("Singapore Pte", "Singapore")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Paris SAS", "Remote Europe Ltd"], Companies(result));
    }

    [Fact]
    public async Task ATitleThatSharesOnlyAGeneralWordWithARole_DoesNotRankAsThatRole()
    {
        // "Engineer" alone was worth ten points, so a sales engineer ranked as a backend engineer, and a back-end
        // developer, spelled otherwise, did not rank as one at all.
        var preferences = new JobSearchPreferences { PreferredCountries = ["Germany"], RoleFamilies = [new RoleFamily { Name = "Backend Engineer" }] };
        var discovery = await DiscoveryAsync(preferences,
            [Posting("Aardvark GmbH", "Berlin, Germany", title: "Sales Engineer"), Posting("Zebra GmbH", "Berlin, Germany", title: "Senior Back-End Developer (m/f/d)")], currentRole: "Consultant");

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal(["Zebra GmbH"], Companies(result));
    }

    [Fact]
    public async Task SkillDemand_CountsAJobUnderTheCountryItIsIn_AndAJobThatIsOnlyInAWiderAreaUnderNone()
    {
        var (service, jobs, _) = await SkillDemandServiceAsync(SponsorshipFilterMode.OFF, new JobSearchPreferences { SponsorshipMode = SponsorshipFilterMode.OFF, PreferredCountries = ["Germany", "Ireland"] });
        await jobs.UpsertAsync(Job.Create("Backend Engineer", "A", "München", "Fake", null, "C#, Azure and Kubernetes."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Backend Engineer", "B", "Remote - Europe", "Fake", null, "C#, Azure and Kafka."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Backend Engineer", "C", "Remote", "Fake", null, "C#, Azure and Redis. Our head office is in Dublin."), CancellationToken.None);
        await jobs.UpsertAsync(Job.Create("Backend Engineer", "D", "Austin, United States", "Fake", null, "C#, Azure and Rust."), CancellationToken.None);

        var report = await service.SkillDemandAsync(CancellationToken.None);

        // In scope: Munich, the role that is remote in Europe, and the remote role that names no place. Not Austin.
        Assert.Equal(3, report.Postings);
        Assert.DoesNotContain(report.Skills, skill => skill.Skill == "Rust");
        Assert.Equal(1, Assert.Single(report.Countries, country => country.Country == "Germany").Postings);
        // A head office in Dublin does not make the third job a job in Ireland.
        Assert.DoesNotContain(report.Countries, country => country.Country == "Ireland");
        Assert.Equal(2, Assert.Single(report.Countries, country => country.Country == "Other").Postings);

        // The panel counts what discovery would: a user who leaves remote roles without a place out does not have them counted here either.
        var (without, otherJobs, _) = await SkillDemandServiceAsync(SponsorshipFilterMode.OFF,
            new JobSearchPreferences { SponsorshipMode = SponsorshipFilterMode.OFF, PreferredCountries = ["Germany", "Ireland"], IncludeRemoteWithoutArea = false });
        foreach (var job in await jobs.ListAsync(CancellationToken.None)) await otherJobs.UpsertAsync(job, CancellationToken.None);
        Assert.Equal(2, (await without.SkillDemandAsync(CancellationToken.None)).Postings);
    }

    [Fact]
    public async Task SkillDemand_CountsAPostingAsMatchingTheResume_ByTheUsersMinimum()
    {
        var strict = await SkillDemandServiceAsync(SponsorshipFilterMode.OFF, new JobSearchPreferences { SponsorshipMode = SponsorshipFilterMode.OFF, MinimumSkillCoveragePercent = 70 });
        var lenient = await SkillDemandServiceAsync(SponsorshipFilterMode.OFF, new JobSearchPreferences { SponsorshipMode = SponsorshipFilterMode.OFF, MinimumSkillCoveragePercent = 50 });
        foreach (var jobs in new[] { strict.Jobs, lenient.Jobs })
        {
            // The verified skills are C# and Azure: two of three, 67%.
            await jobs.UpsertAsync(Job.Create("Backend Engineer", "A", "London", "Fake", null, "C#, Azure and Kubernetes."), CancellationToken.None);
        }

        var strictReport = await strict.Service.SkillDemandAsync(CancellationToken.None);
        var lenientReport = await lenient.Service.SkillDemandAsync(CancellationToken.None);

        Assert.Equal(70, strictReport.MinimumSkillCoveragePercent);
        Assert.Equal(0, strictReport.PostingsMatchingResume);
        Assert.Equal(50, lenientReport.MinimumSkillCoveragePercent);
        Assert.Equal(1, lenientReport.PostingsMatchingResume);
    }

    // ---- Step 2.5: each source says how it answered, and one that fails does not take the others with it

    private static readonly JobSearchPreferences InGermany = new() { PreferredCountries = ["Germany"], RoleFamilies = [new RoleFamily { Name = "Backend Engineer" }] };

    /// <summary>A source that answers as the test says, and counts how often it was asked.</summary>
    private sealed class ScriptedSource(string name, Func<JobDiscoveryRequest, CancellationToken, Task<JobSourceResult>> answer) : IJobDiscoverySource
    {
        private int calls;
        public int Calls => calls;
        public string Name => name;

        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return answer(request, cancellationToken);
        }
    }

    private static ScriptedSource Answers(string name, params DiscoveredJobPosting[] postings) => new(name, (_, _) => Task.FromResult(JobSourceResult.Complete(postings)));

    private static ScriptedSource Fails(string name, string message) => new(name, (_, _) => Task.FromException<JobSourceResult>(new HttpRequestException(message)));

    /// <summary>A clock that stands still until the test moves it.</summary>
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset now = start;
        public void Advance(TimeSpan by) => now += by;
        public override DateTimeOffset GetUtcNow() => now;
        public override long GetTimestamp() => now.UtcTicks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    private static readonly DateTimeOffset Morning = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ASourceThatFails_DoesNotTakeTheOthersWithIt_AndTheResultSaysWhatIsMissing()
    {
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Answers("Good", Posting("Good GmbH", "Berlin, Germany")), Fails("Bad", "No such host is known.")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Good GmbH"], Companies(result));
        Assert.Equal(["Good", "Bad"], result.SourceStatuses.Select(status => status.Source));
        var good = result.SourceStatuses[0];
        Assert.Equal(JobSourceState.OK, good.Status);
        Assert.Equal((1, 1, 1, 1, 0), (good.Asked, good.Answered, good.PostingsRead, good.PostingsKept, good.ProblemCount));
        Assert.Empty(good.Problems);
        var bad = result.SourceStatuses[1];
        Assert.Equal(JobSourceState.FAILED, bad.Status);
        Assert.Equal((1, 0, 0, 0, 1), (bad.Asked, bad.Answered, bad.PostingsRead, bad.PostingsKept, bad.ProblemCount));
        Assert.Equal(["The source failed: No such host is known."], bad.Problems);
        // Only the source that gave postings is named as one the result is from.
        Assert.Equal(["Good"], result.Sources);
        Assert.Contains("Bad could not be read, so its postings are missing from this result. The source failed: No such host is known.", result.Notes);
        Assert.DoesNotContain(result.Notes, note => note.StartsWith("No source could be read"));
        Assert.Contains("Sources=Good:OK,Bad:FAILED", Assert.Single(discovery.Audit.Events, entry => entry.Action == "JOB_DISCOVERY_COMPLETED").Details);
    }

    [Fact]
    public async Task ASourceThatAnswersInPart_GivesWhatItRead_AndTheNoteNamesTheFirstProblemsAndCountsTheRest()
    {
        var problems = new[] { "a", "b", "c", "d", "e" }.Select(board => new JobSourceProblem($"Board {board}", "was not found (404)")).ToList();
        var part = new ScriptedSource("Part", (_, _) => Task.FromResult(new JobSourceResult([Posting("Part GmbH", "Berlin, Germany")], problems, 8, 3, 40)));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [part]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Part GmbH"], Companies(result));
        var status = Assert.Single(result.SourceStatuses);
        Assert.Equal(JobSourceState.PARTIAL, status.Status);
        Assert.Equal((8, 3, 40, 1, 5), (status.Asked, status.Answered, status.PostingsRead, status.PostingsKept, status.ProblemCount));
        Assert.Equal(problems.Select(problem => problem.ToString()), status.Problems);
        Assert.Equal(["Part"], result.Sources);
        Assert.Contains("Part was read in part (3 of 8 request(s) answered), so some of its postings may be missing from this result. "
            + "Board a was not found (404); Board b was not found (404); Board c was not found (404); and 2 more.", result.Notes);
    }

    [Fact]
    public async Task MoreProblemsThanAreShown_AreCounted()
    {
        var problems = Enumerable.Range(1, 14).Select(number => new JobSourceProblem($"Board b{number}", "did not answer within 30 seconds")).ToList();
        var discovery = await DiscoveryAsync(InGermany, [], sources: [new ScriptedSource("Part", (_, _) => Task.FromResult(new JobSourceResult([], problems, 20, 6, 0)))]);

        var status = Assert.Single((await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None)).SourceStatuses);

        Assert.Equal(JobSourceStatus.MaxProblemsShown, status.Problems.Count);
        Assert.Equal(14, status.ProblemCount);
        Assert.Equal("Board b1 did not answer within 30 seconds", status.Problems[0]);
    }

    [Fact]
    public async Task ASourceThatAnsweredEverything_ButNotWithoutAProblem_IsNotCalledComplete()
    {
        var result = new JobSourceResult([], [new JobSourceProblem("Board a", "listed 3 postings that could not be read")], 2, 2, 10);

        Assert.Equal(JobSourceState.PARTIAL, result.State);
        Assert.Equal(JobSourceState.OK, new JobSourceResult([], [], 2, 2, 10).State);
        Assert.Equal(JobSourceState.FAILED, new JobSourceResult([], [new JobSourceProblem("Board a", "was not found (404)")], 1, 0, 0).State);
        Assert.Equal(JobSourceState.DISABLED, new JobSourceResult([], [], 0, 0, 0).State);
        Assert.Equal(JobSourceState.OK, JobSourceResult.Complete([]).State);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ASourceTheUserSwitchedOff_IsNotAsked_AndTheResultSaysSo()
    {
        var quiet = Answers("Quiet", Posting("Quiet GmbH", "Berlin, Germany"));
        var discovery = await DiscoveryAsync(InGermany with { DisabledSources = ["quiet"] }, [], sources: [Answers("Good", Posting("Good GmbH", "Berlin, Germany")), quiet]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(0, quiet.Calls);
        Assert.Equal(["Good GmbH"], Companies(result));
        var status = result.SourceStatuses[1];
        Assert.Equal(("Quiet", JobSourceState.DISABLED, 0, 0), (status.Source, status.Status, status.Asked, status.ProblemCount));
        Assert.Equal(["Good"], result.Sources);
        Assert.Contains("Switched off in Settings and not asked: Quiet.", result.Notes);
    }

    [Fact]
    public async Task ASourceThatHasNothingToAsk_IsNotCalledSwitchedOff_AndSaysWhatIsMissing()
    {
        var empty = new ScriptedSource("Empty", (_, _) => Task.FromResult(new JobSourceResult([], [new JobSourceProblem("Nothing to ask:", "no board is configured (Discovery:Empty:Boards)")], 0, 0, 0)));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [empty]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(JobSourceState.DISABLED, Assert.Single(result.SourceStatuses).Status);
        Assert.Contains("Empty was not asked. Nothing to ask: no board is configured (Discovery:Empty:Boards).", result.Notes);
        Assert.DoesNotContain(result.Notes, note => note.StartsWith("Switched off in Settings"));
        Assert.Empty(result.Sources);
    }

    [Fact]
    public async Task WhenNoSourceCanBeRead_TheResultSaysSo_AndNothingIsImported()
    {
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Fails("One", "Connection refused"), Fails("Two", "Connection refused")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(result.Jobs);
        Assert.Empty(result.Sources);
        Assert.All(result.SourceStatuses, status => Assert.Equal(JobSourceState.FAILED, status.Status));
        Assert.Contains("No source could be read, so no posting was found. Check the connection to the internet and search again.", result.Notes);
        // Review 4: the run also said that no jobs were found "with the current filters", which blamed the filters.
        Assert.DoesNotContain(result.Notes, note => note.StartsWith("No jobs were found") || note.StartsWith("None of the postings"));
    }

    [Fact]
    public async Task ARunThatReadASourceInPart_AndFoundNothing_SaysThatNoneOfWhatItReadMatched_NotThatThereIsNoJob()
    {
        var part = new ScriptedSource("Part", (_, _) => Task.FromResult(new JobSourceResult([Posting("Part SARL", "Paris, France")], [new JobSourceProblem("Board b", "answered 503")], 2, 1, 1)));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [part]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(result.Jobs);
        Assert.Contains("Part was read in part (1 of 2 request(s) answered), so some of its postings may be missing from this result. Board b answered 503.", result.Notes);
        Assert.Contains("None of the postings that were read matched the countries searched (Germany) and the current skill, role, and sponsorship filters.", result.Notes);
        Assert.DoesNotContain(result.Notes, note => note.StartsWith("No jobs were found") || note.StartsWith("No source"));
    }

    [Fact]
    public async Task ARunThatReadEverySourceItAskedInFull_AndFoundNothing_SaysThatNoJobWasFound()
    {
        // A source the user switched off was not asked by the user's choice; the run read in full what it asked.
        var discovery = await DiscoveryAsync(InGermany with { DisabledSources = ["Quiet"] }, [], sources: [Answers("Good", Posting("Good SARL", "Paris, France")), Answers("Quiet")]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(result.Jobs);
        Assert.Contains("No jobs were found for the countries searched (Germany) with the current skill, role, and sponsorship filters.", result.Notes);
        Assert.Contains("Switched off in Settings and not asked: Quiet.", result.Notes);
        Assert.DoesNotContain(result.Notes, note => note.StartsWith("None of the postings") || note.StartsWith("No source"));
    }

    [Fact]
    public async Task ARunThatAskedNoSource_SaysSo_AndNotThatNoJobWasFound()
    {
        var empty = new ScriptedSource("Empty", (_, _) => Task.FromResult(new JobSourceResult([], [new JobSourceProblem("Nothing to ask:", "no board is configured (Discovery:Empty:Boards)")], 0, 0, 0)));
        var discovery = await DiscoveryAsync(InGermany with { DisabledSources = ["Good"] }, [], sources: [Answers("Good", Posting("Good GmbH", "Berlin, Germany")), empty]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Empty(result.Jobs);
        Assert.Contains("No source was asked, so no posting was found.", result.Notes);
        Assert.DoesNotContain(result.Notes, note => note.StartsWith("No jobs were found") || note.StartsWith("None of the postings") || note.StartsWith("No source could be read"));
    }

    [Fact]
    public async Task ASourceThatAnsweredEveryRequest_ButWasReadInPart_IsNotGivenNumbersThatSayNothingIsMissing()
    {
        var limited = new ScriptedSource("Pages", (_, _) => Task.FromResult(new JobSourceResult([Posting("Pages GmbH", "Berlin, Germany")], [new JobSourceProblem("Pages after page 5", "were not read (Discovery:Pages:MaxPages)")], 5, 5, 50)));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [limited]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(JobSourceState.PARTIAL, Assert.Single(result.SourceStatuses).Status);
        Assert.Contains("Pages was read in part, so some of its postings may be missing from this result. Pages after page 5 were not read (Discovery:Pages:MaxPages).", result.Notes);
    }

    [Fact]
    public async Task ASourceThatThrowsSomethingUnexpected_IsAFailedSource_NotAFailedRun()
    {
        var broken = new ScriptedSource("Broken", (_, _) => throw new FormatException("Input string was not in a correct format."));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [broken, Answers("Good", Posting("Good GmbH", "Berlin, Germany"))]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Good GmbH"], Companies(result));
        Assert.Equal(JobSourceState.FAILED, result.SourceStatuses[0].Status);
    }

    [Fact]
    public async Task CancellingARun_EndsIt_AndIsNotReportedAsASourceThatFailed()
    {
        var waiting = new ScriptedSource("Waiting", async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return JobSourceResult.Complete([]);
        });
        var discovery = await DiscoveryAsync(InGermany, [], sources: [waiting]);
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, cancelled.Token));

        Assert.Equal(1, waiting.Calls);
        Assert.DoesNotContain(discovery.Audit.Events, entry => entry.Action == "JOB_DISCOVERY_COMPLETED");
        Assert.Empty(await discovery.Jobs.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SourcesAreAskedSideBySide_AtMostThreeAtATime_AndAreReportedInTheirOwnOrder()
    {
        var inFlight = 0;
        var most = 0;
        var threeAtOnce = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ScriptedSource Slow(string name) => new(name, async (_, token) =>
        {
            var now = Interlocked.Increment(ref inFlight);
            int seen;
            while ((seen = Volatile.Read(ref most)) < now && Interlocked.CompareExchange(ref most, now, seen) != seen) { }
            if (now >= JobDiscoveryService.MaxConcurrentSources) threeAtOnce.TrySetResult();
            // Each waits until three are being asked at once. Asked one after another, they would wait in vain.
            await Task.WhenAny(threeAtOnce.Task, Task.Delay(TimeSpan.FromSeconds(10), token));
            await Task.Delay(20, token);
            Interlocked.Decrement(ref inFlight);
            return JobSourceResult.Complete([Posting($"{name} GmbH", "Berlin, Germany")]);
        });
        var names = new[] { "S1", "S2", "S3", "S4", "S5" };
        var discovery = await DiscoveryAsync(InGermany, [], sources: names.Select(Slow).ToList());

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(JobDiscoveryService.MaxConcurrentSources, most);
        Assert.Equal(3, JobDiscoveryService.MaxConcurrentSources);
        Assert.Equal(names, result.SourceStatuses.Select(status => status.Source));
        Assert.Equal(5, result.Imported);
    }

    [Fact]
    public async Task TheSameSearchWithinTenMinutes_DoesNotAskASourceAgain_AndSaysWhenItWasRead()
    {
        var clock = new ManualClock(Morning);
        var source = Answers("Good", Posting("Good GmbH", "Berlin, Germany"));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [source], memory: new JobSourceMemory(clock), clock: clock);

        var first = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(3));
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(1, source.Calls);
        var asked = Assert.Single(first.SourceStatuses);
        Assert.False(asked.FromMemory);
        Assert.Equal(Morning, asked.ReadAt);
        Assert.DoesNotContain(first.Notes, note => note.Contains("not asked again"));
        var remembered = Assert.Single(second.SourceStatuses);
        Assert.True(remembered.FromMemory);
        // When the source was read, not when its answer was used again.
        Assert.Equal(Morning, remembered.ReadAt);
        Assert.Equal(JobSourceState.OK, remembered.Status);
        Assert.Equal((1, 1, 1, 1), (remembered.Asked, remembered.Answered, remembered.PostingsRead, remembered.PostingsKept));
        Assert.Equal(["Good GmbH"], Companies(second));
        Assert.Equal((0, 1), (second.Imported, second.Skipped));
        Assert.Contains("Good was not asked again: the answer to the same search from 3 minutes ago was used. A source is asked again after 10 minutes, or when you choose to ask the sources again.", second.Notes);
        Assert.Contains("Sources=Good:OK(memory)", discovery.Audit.Events.Last(entry => entry.Action == "JOB_DISCOVERY_COMPLETED").Details);

        // Ten minutes after it was read, the source is asked again.
        clock.Advance(TimeSpan.FromMinutes(7));
        var third = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        Assert.Equal(2, source.Calls);
        Assert.False(Assert.Single(third.SourceStatuses).FromMemory);
        Assert.Equal(Morning.AddMinutes(10), third.SourceStatuses[0].ReadAt);
    }

    [Fact]
    public async Task AnswersThatAreUsedAgain_AreSaidToBeAsOldAsTheOldestOfThem_InWordsThatFitHowManyThereAre()
    {
        var clock = new ManualClock(Morning);
        var attempts = 0;
        var good = Answers("Good", Posting("Good GmbH", "Berlin, Germany"));
        var flaky = new ScriptedSource("Flaky", (_, _) => ++attempts == 1
            ? Task.FromException<JobSourceResult>(new HttpRequestException("Connection refused"))
            : Task.FromResult(JobSourceResult.Complete([Posting("Flaky GmbH", "Berlin, Germany")])));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [good, flaky], memory: new JobSourceMemory(clock), clock: clock);

        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));
        // Good answered a minute ago. Flaky failed then, so it is asked again now.
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(3));
        var third = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Contains("Good was not asked again: the answer to the same search from 1 minute ago was used. A source is asked again after 10 minutes, or when you choose to ask the sources again.", second.Notes);
        Assert.Equal((1, 2), (good.Calls, flaky.Calls));
        // Good's answer is four minutes old and Flaky's three: the note gives the age of the older.
        Assert.Contains("Good, Flaky were not asked again: the answer to the same search from 4 minutes ago was used. A source is asked again after 10 minutes, or when you choose to ask the sources again.", third.Notes);
    }

    [Fact]
    public async Task AskingAgain_AsksEverySource_WhateverItAnsweredAShortWhileAgo()
    {
        var clock = new ManualClock(Morning);
        var source = Answers("Good", Posting("Good GmbH", "Berlin, Germany"));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [source], memory: new JobSourceMemory(clock), clock: clock);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));

        var again = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None, askAgain: true);

        Assert.Equal(2, source.Calls);
        Assert.False(Assert.Single(again.SourceStatuses).FromMemory);
        Assert.Equal(Morning.AddMinutes(1), again.SourceStatuses[0].ReadAt);
        // What it answered now is what is remembered from here on.
        clock.Advance(TimeSpan.FromMinutes(9));
        Assert.True(Assert.Single((await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None)).SourceStatuses).FromMemory);
        Assert.Equal(2, source.Calls);
    }

    [Fact]
    public async Task ASearchThatIsNotTheSame_IsNotAnsweredFromMemory()
    {
        var clock = new ManualClock(Morning);
        var memory = new JobSourceMemory(clock);
        var source = Answers("Good", Posting("Good GmbH", "Berlin, Germany"));
        var first = await DiscoveryAsync(InGermany, [], sources: [source], memory: memory, clock: clock);
        // Another role is another search: a source reads the roles to decide which postings are worth reading further.
        var second = await DiscoveryAsync(InGermany with { RoleFamilies = [new RoleFamily { Name = "Data Engineer" }] }, [], sources: [source], memory: memory, clock: clock);

        await first.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        var other = await second.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(2, source.Calls);
        Assert.False(Assert.Single(other.SourceStatuses).FromMemory);
    }

    [Fact]
    public async Task ASourceThatFailed_IsAskedAgainTheNextTime_AndOneThatAnsweredInPartIsRememberedWithItsProblems()
    {
        var clock = new ManualClock(Morning);
        var attempts = 0;
        var flaky = new ScriptedSource("Flaky", (_, _) => ++attempts == 1
            ? Task.FromException<JobSourceResult>(new HttpRequestException("Connection refused"))
            : Task.FromResult(JobSourceResult.Complete([Posting("Flaky GmbH", "Berlin, Germany")])));
        var part = new ScriptedSource("Part", (_, _) => Task.FromResult(new JobSourceResult([Posting("Part GmbH", "Berlin, Germany")], [new JobSourceProblem("Board a", "was not found (404)")], 2, 1, 7)));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [flaky, part], memory: new JobSourceMemory(clock), clock: clock);

        var first = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(30));
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(JobSourceState.FAILED, first.SourceStatuses[0].Status);
        Assert.Equal(2, flaky.Calls);
        Assert.Equal(JobSourceState.OK, second.SourceStatuses[0].Status);
        Assert.False(second.SourceStatuses[0].FromMemory);
        Assert.Equal(1, part.Calls);
        var remembered = second.SourceStatuses[1];
        Assert.True(remembered.FromMemory);
        Assert.Equal(JobSourceState.PARTIAL, remembered.Status);
        Assert.Equal(["Board a was not found (404)"], remembered.Problems);
        Assert.Contains(second.Notes, note => note.StartsWith("Part was read in part (1 of 2 request(s) answered)"));
        Assert.Contains("Part was not asked again: the answer to the same search from less than a minute ago was used. A source is asked again after 10 minutes, or when you choose to ask the sources again.", second.Notes);
        Assert.Equal(["Flaky GmbH", "Part GmbH"], Companies(second));
    }

    [Fact]
    public async Task AJobWhoseTextIsStoredInOneLine_IsStoredAgainWithItsLines_AndThatTakesNothingOfTheLimitOfTheRun()
    {
        // As an earlier version stored a posting: its list run together into one line, which cannot be read as a list.
        const string oneLine = "C#, .NET and Azure. Benefits Visa sponsorship Pension";
        const string withLines = "C#, .NET and Azure.\nBenefits\n- Visa sponsorship\n- Pension";
        var answers = new List<DiscoveredJobPosting> { Posting("Lines GmbH", "Berlin, Germany", oneLine) };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [new ScriptedSource("Fake", (_, _) => Task.FromResult(JobSourceResult.Complete(answers.ToList())))]);
        var first = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        Assert.Equal(SponsorshipStatus.UNKNOWN, Assert.Single(first.Jobs).Sponsorship!.Status);

        // The source gives the same posting with its lines, and a new one. The run may bring in one posting.
        answers[0] = Posting("Lines GmbH", "Berlin, Germany", withLines);
        answers.Add(Posting("New GmbH", "Berlin, Germany"));
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Equal((1, 0, 1), (second.Imported, second.Updated, second.Skipped));
        Assert.Equal(["Lines GmbH", "New GmbH"], Companies(second));
        var stored = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None), job => job.Company == "Lines GmbH");
        Assert.Equal(withLines, stored.Description);
        // Read again from the text with its lines, the list under "Benefits" is a list.
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, stored.Sponsorship!.Status);
        Assert.Contains("The text of 1 job(s) you already have was stored again with its lines kept, so that the lists and headings in it can be read. What such a job says about sponsorship was read again from it.", second.Notes);
        Assert.DoesNotContain(second.Notes, note => note.Contains("limited to"));
        Assert.Contains("Relaid=1", discovery.Audit.Events.Last(entry => entry.Action == "JOB_DISCOVERY_COMPLETED").Details);

        // The next run finds nothing to do.
        var third = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);
        Assert.Equal((0, 0, 2), (third.Imported, third.Updated, third.Skipped));
        Assert.DoesNotContain(third.Notes, note => note.Contains("stored again"));
    }

    [Fact]
    public async Task AJobStoredWithTheMarkupOfItsSource_SaysTheSameAsThePostingWithItsLines_AndAPostingWhoseWordsChangedIsAnUpdate()
    {
        const string markup = "<p>C#, .NET and Azure.</p><h3>Benefits</h3><ul><li>Visa sponsorship</li><li>Pension &amp; gym</li></ul>";
        var answers = new List<DiscoveredJobPosting> { Posting("Markup GmbH", "Berlin, Germany", markup), Posting("Changed GmbH", "Berlin, Germany", "C#, .NET and Azure. Hybrid working.") };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [new ScriptedSource("Fake", (_, _) => Task.FromResult(JobSourceResult.Complete(answers.ToList())))]);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        answers[0] = Posting("Markup GmbH", "Berlin, Germany", "C#, .NET and Azure.\nBenefits\n- Visa sponsorship\n- Pension & gym");
        answers[1] = Posting("Changed GmbH", "Berlin, Germany", "C#, .NET and Azure. Remote working.");
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        // One says the same in other lines; the other says something else.
        Assert.Equal((0, 1, 1), (second.Imported, second.Updated, second.Skipped));
        Assert.Contains(second.Notes, note => note.StartsWith("The text of 1 job(s) you already have was stored again"));
        var jobs = await discovery.Jobs.ListAsync(CancellationToken.None);
        Assert.Equal("C#, .NET and Azure.\nBenefits\n- Visa sponsorship\n- Pension & gym", Assert.Single(jobs, job => job.Company == "Markup GmbH").Description);
        Assert.Equal("C#, .NET and Azure. Remote working.", Assert.Single(jobs, job => job.Company == "Changed GmbH").Description);
    }

    [Fact]
    public async Task APostingWhoseWordsChanged_StillTakesOfTheLimitOfTheRun()
    {
        var answers = new List<DiscoveredJobPosting> { Posting("Changed GmbH", "Berlin, Germany", "C#, .NET and Azure. Hybrid working.") };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [new ScriptedSource("Fake", (_, _) => Task.FromResult(JobSourceResult.Complete(answers.ToList())))]);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        answers[0] = Posting("Changed GmbH", "Berlin, Germany", "C#, .NET and Azure. Remote working.");
        answers.Insert(0, Posting("Aardvark GmbH", "Berlin, Germany"));
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        // One of the two is brought in; the other waits for the next run, and the result says so.
        Assert.Equal(1, second.Imported + second.Updated);
        Assert.Contains("1 more posting(s) matched and were not imported because this run was limited to 1. Search again to bring them in.", second.Notes);
    }

    [Fact]
    public async Task APostingThatSaysTheSameInOtherLines_TakesNothingOfTheLimitOfTheRun()
    {
        const string lined = "C#, .NET and Azure.\nBenefits\n- Visa sponsorship\n- Pension & gym";
        var answers = new List<DiscoveredJobPosting> { Posting("Markup GmbH", "Berlin, Germany", "<p>C#, .NET and Azure.</p><h3>Benefits</h3><ul><li>Visa sponsorship</li><li>Pension &amp; gym</li></ul>") };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [new ScriptedSource("Fake", (_, _) => Task.FromResult(JobSourceResult.Complete(answers.ToList())))]);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        // A new posting that ranks first takes the one place of the run.
        answers[0] = Posting("Markup GmbH", "Berlin, Germany", lined);
        answers.Insert(0, Posting("Aardvark GmbH", "Berlin, Germany", lined));
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 1, CancellationToken.None);

        // The job that says the same in other lines is stored with its lines all the same, and nothing waits for the next run.
        Assert.Equal((1, 0, 1), (second.Imported, second.Updated, second.Skipped));
        Assert.Contains(second.Notes, note => note.StartsWith("The text of 1 job(s) you already have was stored again"));
        Assert.DoesNotContain(second.Notes, note => note.Contains("because this run was limited"));
        Assert.Equal(lined, Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None), job => job.Company == "Markup GmbH").Description);
    }

    // ---- Step 2.6: a posting is one job, and a job knows whether its source still lists its posting

    private static DiscoveredJobPosting AtBoard(string id, string company, string url, string source = "Fake", DateTimeOffset? postedAt = null) =>
        new(id, "Backend Engineer", company, "Berlin, Germany", source, url, "C#, .NET and Azure. Hybrid working.", [], postedAt);

    /// <summary>The answer of a board that was read to its end: it lists every posting it gave, and those named besides.</summary>
    private static JobSourceResult ReadToItsEnd(IReadOnlyList<DiscoveredJobPosting> postings, params string[] alsoListed) =>
        JobSourceResult.Complete(postings) with { Listings = [new JobSourceListing("", postings.Select(posting => posting.ExternalId).Concat(alsoListed).ToHashSet(StringComparer.OrdinalIgnoreCase))] };

    private static ScriptedSource Board(string name, List<DiscoveredJobPosting> postings) => new(name, (_, _) => Task.FromResult(ReadToItsEnd(postings.ToList())));

    [Fact]
    public async Task APosting_IsStoredWithTheNameItHasAtItsSource_TheDateItWasPublished_AndWhenItWasListed()
    {
        var posted = Morning.AddDays(-3);
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", [AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1", postedAt: posted)])], clock: new ManualClock(Morning));

        var job = Assert.Single((await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None)).Jobs);

        Assert.Equal(("contoso/1", posted, Morning, Morning), (job.ExternalId, job.PostedAt, job.LastSeenAt, job.LastCheckedAt));
        Assert.False(job.NoLongerListed());
    }

    [Fact]
    public async Task APostingWhoseAddressChanged_IsStillTheSameJob_ByTheNameItHasAtItsSource()
    {
        var postings = new List<DiscoveredJobPosting> { AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1") };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", postings)]);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        postings[0] = AtBoard("contoso/1", "Contoso GmbH", "https://careers.contoso.example/jobs/backend-engineer");
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal((0, 1, 0), (second.Imported, second.Updated, second.Skipped));
        Assert.Equal("https://careers.contoso.example/jobs/backend-engineer", Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None)).Url);
    }

    [Fact]
    public async Task AnAddressThatDiffersOnlyInWhatDoesNotNameThePosting_IsTheSameJob_AndAJobOfAnEarlierVersionLearnsItsName()
    {
        var postings = new List<DiscoveredJobPosting> { AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1?gh_src=abc&utm_source=linkedin") };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", postings)], clock: new ManualClock(Morning));
        // As an earlier version stored it: without the name the posting has at its source.
        var earlier = await discovery.JobService.CreateAsync("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "Fake", "http://boards.example.com/contoso/jobs/1/", "C#, .NET and Azure. Hybrid working.", Guid.NewGuid(), CancellationToken.None);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal((0, 0, 1), (result.Imported, result.Updated, result.Skipped));
        var job = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None));
        Assert.Equal(earlier.Id, job.Id);
        // The address is left as it was stored; the job now knows its name and that it is listed.
        Assert.Equal("http://boards.example.com/contoso/jobs/1/", job.Url);
        Assert.Equal(("contoso/1", Morning, Morning), (job.ExternalId, job.LastSeenAt, job.LastCheckedAt));
    }

    [Fact]
    public async Task TwoPostingsOfOneSource_WithTheSameTitleAtTheSameEmployerInTheSamePlace_AreTwoJobs()
    {
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", [
            AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1"),
            AtBoard("contoso/2", "Contoso GmbH", "https://boards.example.com/contoso/jobs/2")])]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(2, result.Imported);
        Assert.Equal(["contoso/1", "contoso/2"], (await discovery.Jobs.ListAsync(CancellationToken.None)).Select(job => job.ExternalId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheSameRoleAtTwoSources_IsOneJob_AsItWasStoredFirst_AndTheResultSaysSo()
    {
        // The second source lists the role from the second run on. Blanks and case in the employer's name do not
        // make it another employer.
        var secondLists = false;
        var other = new ScriptedSource("Second", (_, _) => Task.FromResult(ReadToItsEnd(secondLists ? [AtBoard("777", "CONTOSO  GmbH", "https://jobs.example.org/777", source: "Second")] : [])));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("First", [AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1", source: "First")]), other]);
        var first = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        secondLists = true;
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        var third = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(1, first.Imported);
        Assert.Equal((0, 0, 2), (second.Imported, second.Updated, second.Skipped));
        Assert.Contains("1 posting(s) are a role that another source lists as well: the same title at the same employer in the same place, or the same address. Each is one job, as it was stored first.", second.Notes);
        // The job stays as the first source gave it, and the next run does not take the second source's posting for a new job.
        var job = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None));
        Assert.Equal(("First", "https://boards.example.com/contoso/jobs/1"), (job.Source, job.Url));
        Assert.Equal((0, 0, 2), (third.Imported, third.Updated, third.Skipped));

        // Found by both sources in one run, the role is one job too.
        var together = await DiscoveryAsync(InGermany, [], sources: [
            Board("First", [AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1", source: "First")]),
            Board("Second", [AtBoard("777", "Contoso GmbH", "https://jobs.example.org/777", source: "Second")])]);
        var once = await together.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        Assert.Equal((1, 0, 1), (once.Imported, once.Updated, once.Skipped));
        Assert.Single(await together.Jobs.ListAsync(CancellationToken.None));
        Assert.Single(once.Jobs);
    }

    [Fact]
    public async Task ThePostingOfAnotherSourceAtTheSameAddress_IsTheSameRole_AndDoesNotRewriteTheJob()
    {
        var secondLists = false;
        var other = new ScriptedSource("Second", (_, _) => Task.FromResult(ReadToItsEnd(secondLists
            ? [new DiscoveredJobPosting("x-9", "Software Engineer (Backend)", "Contoso", "Berlin", "Second", "https://boards.example.com/contoso/jobs/1?utm_source=second", "Other words. C#, .NET and Azure.", [])]
            : [])));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("First", [AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1", source: "First")]), other]);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        secondLists = true;
        var second = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal((0, 0, 2), (second.Imported, second.Updated, second.Skipped));
        var job = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None));
        Assert.Equal(("First", "Backend Engineer", "C#, .NET and Azure. Hybrid working."), (job.Source, job.Title, job.Description));
    }

    [Fact]
    public async Task AJobWhosePostingIsListed_ButNotGivenToThisSearch_IsNotMarked()
    {
        // The posting is still on the board; this search does not keep it (the user looks for other roles now).
        var clock = new ManualClock(Morning);
        var given = true;
        var source = new ScriptedSource("Fake", (_, _) => Task.FromResult(given
            ? ReadToItsEnd([AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1")])
            : ReadToItsEnd([], "contoso/1")));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [source], clock: clock);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        given = false;
        clock.Advance(TimeSpan.FromDays(1));
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        var job = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None));
        Assert.False(job.NoLongerListed());
        Assert.Equal((Morning.AddDays(1), Morning.AddDays(1)), (job.LastSeenAt, job.LastCheckedAt));
    }

    [Fact]
    public async Task AJobFromAnAnswerThatWasUsedAgain_WasListedWhenTheSourceWasRead()
    {
        var clock = new ManualClock(Morning);
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", [AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1")])], clock: clock, memory: new JobSourceMemory(clock));
        var first = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        // The user deletes the job; five minutes later the same search is answered from memory.
        await discovery.JobService.DeleteAsync(Assert.Single(first.Jobs).Id, Guid.NewGuid(), CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(5));

        var again = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.True(Assert.Single(again.SourceStatuses).FromMemory);
        var job = Assert.Single(again.Jobs);
        Assert.Equal((Morning, Morning), (job.LastSeenAt, job.LastCheckedAt));
    }

    [Fact]
    public async Task AJob_IsCreatedWithWhatTheSearchKnowsOfItsPosting_AndAJobAddedByHandWithNothingOfIt()
    {
        var discovery = await DiscoveryAsync(InGermany, []);
        var posted = Morning.AddDays(-2);

        var found = await discovery.JobService.CreateAsync("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "Board", "https://boards.example.com/1", "C#", Guid.NewGuid(), CancellationToken.None,
            new PostingSighting("contoso/1", posted, Morning));
        var byHand = await discovery.JobService.CreateAsync("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "Manual", null, "C#", Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(("contoso/1", posted, Morning, (DateTimeOffset?)null), (found.ExternalId, found.PostedAt, found.LastSeenAt, found.LastCheckedAt));
        Assert.Equal(((string?)null, (DateTimeOffset?)null, (DateTimeOffset?)null), (byHand.ExternalId, byHand.PostedAt, byHand.LastSeenAt));
    }

    [Fact]
    public async Task AJobWhoseBoardNoLongerListsItsPosting_IsMarked_NotHidden_AndTheResultNamesIt_UntilItIsListedAgain()
    {
        var clock = new ManualClock(Morning);
        var postings = new List<DiscoveredJobPosting>
        {
            AtBoard("contoso/1", "Contoso GmbH", "https://boards.example.com/contoso/jobs/1"),
            AtBoard("contoso/2", "Fabrikam GmbH", "https://boards.example.com/contoso/jobs/2"),
            AtBoard("contoso/3", "Northwind GmbH", "https://boards.example.com/contoso/jobs/3")
        };
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", postings)], clock: clock);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        Job Stored(string company) => discovery.Jobs.ListAsync(CancellationToken.None).Result.Single(job => job.Company == company);
        // The user dismissed one of them.
        await discovery.JobService.DismissAsync(Stored("Northwind GmbH").Id, Guid.NewGuid(), CancellationToken.None);

        // A day later the board no longer lists two of the postings.
        var removed = postings.Where(posting => posting.Company != "Fabrikam GmbH").ToList();
        postings.RemoveAll(posting => removed.Contains(posting));
        clock.Advance(TimeSpan.FromDays(1));
        var gone = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.True(Stored("Contoso GmbH").NoLongerListed());
        Assert.Equal((Morning, Morning.AddDays(1)), (Stored("Contoso GmbH").LastSeenAt, Stored("Contoso GmbH").LastCheckedAt));
        Assert.False(Stored("Fabrikam GmbH").NoLongerListed());
        // The dismissed job is marked as well, and not named: the user no longer looks at it.
        Assert.True(Stored("Northwind GmbH").NoLongerListed());
        Assert.Contains("1 of your jobs is no longer listed at its source: Backend Engineer at Contoso GmbH. The role may be filled or the posting withdrawn. The job stays in your list and is marked.", gone.Notes);
        // Nothing is taken away, and nothing is changed but the mark.
        Assert.Equal(3, (await discovery.Jobs.ListAsync(CancellationToken.None)).Count);
        Assert.Equal(JobStatus.DISMISSED, Stored("Northwind GmbH").Status);

        // A job that is marked already is not named again.
        clock.Advance(TimeSpan.FromDays(1));
        var stillGone = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        Assert.DoesNotContain(stillGone.Notes, note => note.Contains("no longer listed"));

        // Listed again, the mark goes.
        postings.Add(removed[0]);
        clock.Advance(TimeSpan.FromDays(1));
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        Assert.False(Stored("Contoso GmbH").NoLongerListed());
    }

    [Fact]
    public async Task AJobIsNotMarked_WhenItsBoardWasNotReadToItsEnd_OrCouldNotBeReadAtAll()
    {
        var clock = new ManualClock(Morning);
        var postings = new List<DiscoveredJobPosting> { AtBoard("job-1", "Contoso GmbH", "https://boards.example.com/jobs/1") };
        var failing = false;
        // As a board that is read for a number of pages only: what it gives is all that is known of it.
        var source = new ScriptedSource("Fake", (_, _) => failing
            ? Task.FromException<JobSourceResult>(new HttpRequestException("No such host is known."))
            : Task.FromResult(JobSourceResult.Complete(postings.ToList())));
        var discovery = await DiscoveryAsync(InGermany, [], sources: [source], clock: clock);
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        postings.Clear();
        clock.Advance(TimeSpan.FromDays(1));
        var inPart = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);
        failing = true;
        clock.Advance(TimeSpan.FromDays(1));
        await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        var job = Assert.Single(await discovery.Jobs.ListAsync(CancellationToken.None));
        Assert.False(job.NoLongerListed());
        Assert.Equal((Morning, (DateTimeOffset?)null), (job.LastSeenAt, job.LastCheckedAt));
        Assert.DoesNotContain(inPart.Notes, note => note.Contains("no longer listed"));
    }

    [Fact]
    public async Task APostingWithoutAWebAddress_IsLeftOut_AndTheResultSaysSo()
    {
        var discovery = await DiscoveryAsync(InGermany, [], sources: [Board("Fake", [
            AtBoard("1", "Contoso GmbH", "javascript:alert(1)"),
            AtBoard("2", "Fabrikam GmbH", "https://boards.example.com/jobs/2")])]);

        var result = await discovery.Service.DiscoverAsync(Guid.NewGuid(), 20, CancellationToken.None);

        Assert.Equal(["Fabrikam GmbH"], Companies(result));
        Assert.Contains("1 posting(s) were left out because their source gave no web address for them.", result.Notes);
    }

    private sealed record Discovery(JobDiscoveryService Service, JobService JobService, InMemoryRepository<Job> Jobs, InMemoryAuditStore Audit);

    /// <summary>A discovery service over the given postings, for a candidate whose verified skills are C#, .NET and Azure unless the test names others.</summary>
    private static async Task<Discovery> DiscoveryAsync(JobSearchPreferences preferences, IReadOnlyList<DiscoveredJobPosting> postings, JobDiscoveryDefaults? defaults = null,
        string[]? skills = null, string currentRole = "Backend Engineer", IReadOnlyList<IJobDiscoverySource>? sources = null, JobSourceMemory? memory = null, TimeProvider? clock = null)
    {
        var jobs = new InMemoryRepository<Job>(j => j.Id);
        var facts = new InMemoryRepository<CandidateFact>(f => f.Id);
        var auditStore = new InMemoryAuditStore();
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var jobService = new JobService(jobs, new InMemoryRepository<JobApplication>(a => a.Id), audit, NullLogger<JobService>.Instance);
        foreach (var skill in skills ?? ["C#", ".NET", "Azure"])
            await facts.UpsertAsync(CandidateFact.Create("SKILL", skill, skill, "seed").SetVerification(true), CancellationToken.None);
        var service = new JobDiscoveryService(sources ?? [new FakeSource(postings)], new CandidateProfileService(new InMemoryCandidateProfileRepository(
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", currentRole, null)), audit, NullLogger<CandidateProfileService>.Instance),
            new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance),
            new StubJobSearchPreferencesProvider(preferences), jobService, audit, NullLogger<JobDiscoveryService>.Instance, clock, defaults, memory);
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

        /// <summary>Runs once, after the next list was handed out: what another request does to the store meanwhile.</summary>
        public Func<Task>? AfterNextList { get; set; }

        public async Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken)
        {
            IReadOnlyList<T> snapshot = items.ToList();
            if (AfterNextList is { } happens)
            {
                AfterNextList = null;
                await happens();
            }

            return snapshot;
        }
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
