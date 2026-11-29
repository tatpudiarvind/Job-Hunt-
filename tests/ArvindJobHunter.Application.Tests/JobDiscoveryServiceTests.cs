using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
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
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", "Engineer", null)), NullLogger<CandidateProfileService>.Instance),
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

    private sealed record Discovery(JobDiscoveryService Service, JobService JobService, InMemoryRepository<Job> Jobs, InMemoryAuditStore Audit);

    /// <summary>A discovery service over the given postings, for a candidate whose verified skills are C#, .NET and Azure unless the test names others.</summary>
    private static async Task<Discovery> DiscoveryAsync(JobSearchPreferences preferences, IReadOnlyList<DiscoveredJobPosting> postings, JobDiscoveryDefaults? defaults = null,
        string[]? skills = null, string currentRole = "Backend Engineer")
    {
        var jobs = new InMemoryRepository<Job>(j => j.Id);
        var facts = new InMemoryRepository<CandidateFact>(f => f.Id);
        var auditStore = new InMemoryAuditStore();
        var audit = new AuditService(auditStore, NullLogger<AuditService>.Instance);
        var jobService = new JobService(jobs, new InMemoryRepository<JobApplication>(a => a.Id), audit, NullLogger<JobService>.Instance);
        foreach (var skill in skills ?? ["C#", ".NET", "Azure"])
            await facts.UpsertAsync(CandidateFact.Create("SKILL", skill, skill, "seed").SetVerification(true), CancellationToken.None);
        var service = new JobDiscoveryService([new FakeSource(postings)], new CandidateProfileService(new InMemoryCandidateProfileRepository(
            new CandidateProfile(CandidateProfileService.LocalCandidateId, "Jordan", currentRole, null)), NullLogger<CandidateProfileService>.Instance),
            new CandidateFactService(facts, audit, NullLogger<CandidateFactService>.Instance),
            new StubJobSearchPreferencesProvider(preferences), jobService, audit, NullLogger<JobDiscoveryService>.Instance, defaults: defaults);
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
