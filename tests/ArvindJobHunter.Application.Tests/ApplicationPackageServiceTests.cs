using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

public sealed class ApplicationPackageServiceTests
{
    private readonly InMemoryRepository<ApplicationPackage> packages = new(p => p.Id);
    private readonly InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly InMemoryRepository<ResumeVersion> resumes = new(r => r.Id);
    private readonly InMemoryRepository<EmailDraft> emails = new(e => e.Id);
    private readonly InMemoryAuditStore auditStore = new();
    private readonly Guid userId = Guid.NewGuid();
    private SponsorshipFilterMode sponsorshipMode = SponsorshipFilterMode.RELAXED;

    private ApplicationPackageService Service() => new(packages, applications, jobs, resumes, emails,
        new StubJobSearchPreferencesProvider(new JobSearchPreferences { SponsorshipMode = sponsorshipMode }),
        new AuditService(auditStore, NullLogger<AuditService>.Instance), NullLogger<ApplicationPackageService>.Instance);

    private async Task<(JobApplication Application, Job Job, ResumeVersion Resume, EmailDraft Cover)> SeedAsync(string coverBody = "I would love to join Contoso.")
    {
        var job = Job.Create(".NET Engineer", "Contoso", "Berlin, Germany", "MANUAL", null, "C# role");
        var resume = ResumeVersion.Propose(job.Id, "master.docx", [new ResumeChange("Summary", "a", "b", ["fact"])]).MarkApproved().MarkGenerated("out.docx");
        var cover = EmailDraft.Create(job.Id, "COVER_LETTER", "", "Application", coverBody);
        var application = JobApplication.Create(job.Id).WithResume(resume.Id).WithCoverLetter(cover.Id);
        await jobs.UpsertAsync(job, CancellationToken.None);
        await resumes.UpsertAsync(resume, CancellationToken.None);
        await emails.UpsertAsync(cover, CancellationToken.None);
        await applications.UpsertAsync(application, CancellationToken.None);
        return (application, job, resume, cover);
    }

    [Fact]
    public async Task CreatePackage_FreezesHashes_AndIsIdempotentUntilContentChanges()
    {
        var seeded = await SeedAsync();
        var service = Service();

        var first = await service.CreatePackageAsync(seeded.Application.Id, userId, CancellationToken.None);
        var again = await service.CreatePackageAsync(seeded.Application.Id, userId, CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal(1, first!.Version);
        Assert.Equal(first.Id, again!.Id);

        await emails.UpsertAsync(seeded.Cover.Edit("", "Application", "Updated letter for Contoso."), CancellationToken.None);
        var review = await service.ReviewAsync(seeded.Application.Id, CancellationToken.None);
        Assert.False(review!.PackageIsCurrent);

        var second = await service.CreatePackageAsync(seeded.Application.Id, userId, CancellationToken.None);
        Assert.Equal(2, second!.Version);
        Assert.NotEqual(first.CoverLetterHash, second.CoverLetterHash);
        Assert.Equal(first.ResumeHash, second.ResumeHash);
    }

    [Fact]
    public async Task CreatePackage_IsRefused_WhenCoverLetterNamesAnotherCompany()
    {
        var seeded = await SeedAsync("I would love to join Fabrikam.");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service().CreatePackageAsync(seeded.Application.Id, userId, CancellationToken.None));
        Assert.Contains("does not mention Contoso", ex.Message);
        Assert.Empty(await packages.ListAsync(CancellationToken.None));
    }

    [Fact]
    public void Consistency_FlagsResumeForAnotherJob_UnapprovedResume_AndExcludedSponsorship()
    {
        var job = Job.Create("Engineer", "Contoso", "Paris", "MANUAL", null, "role") with
        {
            Sponsorship = new SponsorshipEvidence(SponsorshipStatus.EXCLUDED, "no visa sponsorship", "MANUAL", DateTimeOffset.UtcNow)
        };
        var resume = ResumeVersion.Propose(Guid.NewGuid(), "m.docx", []);
        var issues = ApplicationPackageService.CheckConsistency(JobApplication.Create(job.Id), job, resume, null);

        Assert.Contains(issues, i => i.Contains("different job"));
        Assert.Contains(issues, i => i.Contains("not been approved"));
        Assert.Contains(issues, i => i.Contains("sponsorship is not available"));
    }

    [Fact]
    public void Sponsorship_IsNotMentioned_WhenPostingIsSilent_AndKeepsMatchedPhrase()
    {
        var now = DateTimeOffset.UtcNow;
        var silent = SponsorshipClassifier.Classify("Engineer", "C# and Azure", "Berlin", "Fake", null, now);
        var mentioned = SponsorshipClassifier.Classify("Engineer", "Visa sponsorship available.", "Berlin", "Fake", null, now);

        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, silent.Status);
        Assert.Null(silent.MatchedPhrase);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, mentioned.Status);
        Assert.Equal("Visa sponsorship available", mentioned.MatchedPhrase);
        Assert.Equal("Fake", mentioned.Source);
    }

    [Fact]
    public async Task APostingThatRefusesSponsorship_StandsAgainstAPackage_UnlessTheUserDoesNotConsiderSponsorship()
    {
        var seeded = await SeedAsync();
        await jobs.UpsertAsync(seeded.Job with { Description = "C# role. We do not provide visa sponsorship." }, CancellationToken.None);

        var relaxed = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);
        sponsorshipMode = SponsorshipFilterMode.OFF;
        var off = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, relaxed!.Job.Sponsorship!.Status);
        Assert.Contains(relaxed.Issues, i => i == "The posting states that visa sponsorship is not available.");
        Assert.DoesNotContain(off!.Issues, i => i.Contains("sponsorship"));
        Assert.NotNull(await Service().CreatePackageAsync(seeded.Application.Id, userId, CancellationToken.None));
    }

    [Fact]
    public async Task AStatusTheUserChose_DecidesWhetherSponsorshipStandsAgainstAPackage()
    {
        var seeded = await SeedAsync();
        var refusing = seeded.Job with { Description = "C# role. We do not provide visa sponsorship." };
        var read = SponsorshipClassifier.For(refusing, DateTimeOffset.UtcNow);

        // The posting refuses, and the user knows better: nothing stands against the package.
        await jobs.UpsertAsync(refusing with { Sponsorship = read.CorrectedTo(SponsorshipStatus.EXPLICITLY_AVAILABLE, userId, "Confirmed by the recruiter.", DateTimeOffset.UtcNow) }, CancellationToken.None);
        var overruled = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        // The posting says nothing, and the user recorded a refusal: that stands against it, and the message says whose statement it is.
        var silent = SponsorshipClassifier.For(seeded.Job, DateTimeOffset.UtcNow);
        await jobs.UpsertAsync(seeded.Job with { Sponsorship = silent.CorrectedTo(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, userId, null, DateTimeOffset.UtcNow) }, CancellationToken.None);
        var recorded = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        Assert.DoesNotContain(overruled!.Issues, i => i.Contains("sponsorship"));
        Assert.Contains(recorded!.Issues, i => i == "You recorded that visa sponsorship is not available for this job.");
    }

    [Fact]
    public void RecruiterContact_RequiresEmailAndSource_UnlessNotFound()
    {
        Assert.Throws<ArgumentException>(() => RecruiterContact.Create(RecruiterContactStatus.USER_PROVIDED, "Jane", null, "LinkedIn"));
        Assert.Throws<ArgumentException>(() => RecruiterContact.Create(RecruiterContactStatus.VERIFIED, "Jane", "jane@contoso.com", " "));

        var notFound = RecruiterContact.Create(RecruiterContactStatus.NOT_FOUND, null, "guess@contoso.com", null);
        Assert.Null(notFound.Email);
        Assert.False(notFound.IsUsable);

        var provided = RecruiterContact.Create(RecruiterContactStatus.USER_PROVIDED, "Jane", " jane@contoso.com ", "Company careers page");
        Assert.True(provided.IsUsable);
        Assert.Equal("jane@contoso.com", provided.Email);
    }

    [Theory]
    [InlineData("Contoso GmbH", "I would love to join Contoso.", true)]
    [InlineData("Fabrikam Ltd.", "Dear Fabrikam team", true)]
    [InlineData("Contoso GmbH", "I would love to join Fabrikam.", false)]
    public void CompanyMatch_IgnoresLegalSuffixes(string company, string body, bool expected) =>
        Assert.Equal(expected, ApplicationPackageService.MentionsCompany(EmailDraft.Create(null, "COVER_LETTER", "", "Application", body), company));

    [Fact]
    public async Task Review_BackfillsSponsorshipEvidence_ForJobsSavedBeforeItExisted()
    {
        var seeded = await SeedAsync();
        Assert.Null(seeded.Job.Sponsorship);

        var review = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, review!.Job.Sponsorship!.Status);
        Assert.Equal(SponsorshipClassifier.Version, review.Job.Sponsorship.ClassifierVersion);
        Assert.NotNull((await jobs.GetAsync(seeded.Job.Id, CancellationToken.None))!.Sponsorship);
    }

    [Fact]
    public async Task Review_ReadsAgain_WhatAnEarlierVersionStored_AndDoesNotWriteWhenTheEvidenceIsCurrent()
    {
        var seeded = await SeedAsync();
        // An earlier version stored "MENTIONED" for this text, because "visa sponsorship" is in it.
        await jobs.UpsertAsync(seeded.Job with
        {
            Description = "C# role. We do not provide visa sponsorship.",
            Sponsorship = new SponsorshipEvidence(SponsorshipStatus.MENTIONED, "visa sponsorship", "MANUAL", DateTimeOffset.UtcNow.AddDays(-3))
        }, CancellationToken.None);

        var first = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);
        var storedAfterFirst = (await jobs.GetAsync(seeded.Job.Id, CancellationToken.None))!.Sponsorship;
        var second = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, first!.Job.Sponsorship!.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, storedAfterFirst!.Status);
        Assert.Same(storedAfterFirst, second!.Job.Sponsorship);
    }

    [Fact]
    public async Task Review_KeepsAStatusTheUserSet_BetweenReadingTheJobAndKeepingWhatItRead()
    {
        var seeded = await SeedAsync();
        var now = DateTimeOffset.UtcNow;
        // The review has the job in hand, saved before sponsorship was read. Before it keeps what it reads, the user records a refusal.
        jobs.AfterNextGet = () => jobs.UpsertAsync(seeded.Job with
        {
            Sponsorship = SponsorshipClassifier.For(seeded.Job, now).CorrectedTo(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, userId, "Told by the recruiter.", now)
        }, CancellationToken.None);

        var review = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        // Written back as the review read it, the job would say "not mentioned" and the user's status would be gone.
        var stored = (await jobs.GetAsync(seeded.Job.Id, CancellationToken.None))!.Sponsorship!;
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, stored.Status);
        Assert.Equal("Told by the recruiter.", stored.Correction!.Note);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, review!.Job.Sponsorship!.Status);
        Assert.Contains(review.Issues, i => i == "You recorded that visa sponsorship is not available for this job.");
    }

    [Fact]
    public async Task Review_OfAJobThatWasDeletedMeanwhile_DoesNotBringItBack_AndStillReadsWhatItSays()
    {
        var seeded = await SeedAsync();
        await jobs.UpsertAsync(seeded.Job with { Description = "C# role. We do not provide visa sponsorship." }, CancellationToken.None);
        jobs.AfterNextGet = () => jobs.DeleteAsync(seeded.Job.Id, CancellationToken.None);

        var review = await Service().ReviewAsync(seeded.Application.Id, CancellationToken.None);

        Assert.Empty(await jobs.ListAsync(CancellationToken.None));
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, review!.Job.Sponsorship!.Status);
        Assert.Contains(review.Issues, i => i == "The posting states that visa sponsorship is not available.");
    }

    private sealed class StubJobSearchPreferencesProvider(JobSearchPreferences current) : IJobSearchPreferencesProvider
    {
        public Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken) => Task.FromResult(current);
        public Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class InMemoryRepository<T>(Func<T, Guid> id) : IRepository<T> where T : class
    {
        private readonly List<T> items = [];

        /// <summary>Runs once, after the next item was handed out: what another request does to the store meanwhile.</summary>
        public Func<Task>? AfterNextGet { get; set; }

        public Task<IReadOnlyList<T>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<T>>(items.ToList());
        public async Task<T?> GetAsync(Guid key, CancellationToken cancellationToken)
        {
            var found = items.FirstOrDefault(i => id(i) == key);
            if (AfterNextGet is { } happens)
            {
                AfterNextGet = null;
                await happens();
            }

            return found;
        }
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
}
