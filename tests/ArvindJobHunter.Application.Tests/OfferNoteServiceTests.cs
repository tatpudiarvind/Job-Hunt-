using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Application.Tests;

/// <summary>Offer notes are saved as entered, audited without amounts, and go with the job they belong to.</summary>
public sealed class OfferNoteServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid User = Guid.NewGuid();
    private readonly ResumeImportTestKit.MutableClock clock = new();
    private readonly ResumeImportTestKit.InMemoryRepository<OfferNote> offers = new(o => o.ApplicationId);
    private readonly ResumeImportTestKit.InMemoryRepository<JobApplication> applications = new(a => a.Id);
    private readonly ResumeImportTestKit.InMemoryRepository<Job> jobs = new(j => j.Id);
    private readonly ResumeImportTestKit.RecordingAuditStore auditStore = new();

    private AuditService Audit => new(auditStore, NullLogger<AuditService>.Instance);

    private OfferNoteService Service() => new(offers, applications, Audit, NullLogger<OfferNoteService>.Instance, clock);

    private async Task<JobApplication> InterviewingAsync()
    {
        var job = Job.Create("Backend Engineer", "Contoso", "Berlin, Germany", "MANUAL", null, "C# role");
        await jobs.UpsertAsync(job, None);
        var application = JobApplication.Create(job.Id, ApplicationStatus.APPROVED).TransitionTo(ApplicationStatus.APPLIED, "applied").TransitionTo(ApplicationStatus.INTERVIEW, "invited");
        await applications.UpsertAsync(application, None);
        return application;
    }

    private static OfferNoteRequest Offer(decimal? basePay = 85000m, string? currency = "EUR", string? benefits = "30 days of leave") =>
        new(basePay, currency, "YEAR", "Up to 10%", null, "Berlin", "HYBRID", new DateOnly(2027, 2, 1), new DateOnly(2026, 12, 7), benefits, null);

    [Fact]
    public async Task ANote_IsSavedAsEntered_WithoutMovingTheApplication_AndTheAuditNamesTheFieldsButNoAmount()
    {
        var application = await InterviewingAsync();

        var note = (await Service().SaveAsync(application.Id, Offer(), User, None))!;

        Assert.Equal((application.JobId, 85000m, "EUR", "YEAR", "Up to 10%", "HYBRID"), (note.JobId, note.BasePay!.Value, note.Currency, note.PayPeriod, note.Bonus, note.WorkMode));
        Assert.Equal(note, await Service().GetAsync(application.Id, None));
        Assert.Equal(ApplicationStatus.INTERVIEW, (await applications.GetAsync(application.Id, None))!.Status);
        var audited = Assert.Single(auditStore.Events);
        Assert.Equal(("OFFER_NOTE_SAVED", "CREATED", application.Id.ToString(), User), (audited.Action, audited.Outcome, audited.TargetId, audited.UserId));
        Assert.Equal("Fields noted: base pay, currency, pay period, bonus, location, work mode, start date, respond by, benefits.", audited.Details);
        Assert.DoesNotContain("85", audited.Details);
    }

    [Fact]
    public async Task SavingAgain_ReplacesTheNote_AndKeepsWhenItWasFirstSaved()
    {
        var application = await InterviewingAsync();
        var first = (await Service().SaveAsync(application.Id, Offer(), User, None))!;
        clock.UtcNow = clock.UtcNow.AddDays(1);

        var second = (await Service().SaveAsync(application.Id, Offer(92000m, "gbp", null), User, None))!;

        Assert.Equal((92000m, "GBP", (string?)null, first.CreatedAt, clock.UtcNow), (second.BasePay!.Value, second.Currency, second.Benefits, second.CreatedAt, second.UpdatedAt));
        Assert.Equal(second, Assert.Single(await Service().ListAsync(None)));
        Assert.Equal("UPDATED", auditStore.Events[^1].Outcome);
    }

    [Fact]
    public async Task ANoteThatBreaksARule_OrForNoApplication_IsNotSaved_AndNothingIsAudited()
    {
        var application = await InterviewingAsync();

        var refused = await Assert.ThrowsAsync<OfferNoteInvalidException>(() => Service().SaveAsync(application.Id, Offer(-5m, "EURO"), User, None));

        Assert.Equal(["basePay", "currency"], refused.Problems.Keys.Order());
        Assert.Null(await Service().SaveAsync(Guid.NewGuid(), Offer(), User, None));
        Assert.Empty(await offers.ListAsync(None));
        Assert.Empty(auditStore.Events);
    }

    [Fact]
    public async Task ADeletedNote_IsGone_AndAuditedOnce()
    {
        var application = await InterviewingAsync();
        await Service().SaveAsync(application.Id, Offer(), User, None);

        Assert.True(await Service().DeleteAsync(application.Id, User, None));
        Assert.False(await Service().DeleteAsync(application.Id, User, None));

        Assert.Null(await Service().GetAsync(application.Id, None));
        Assert.Equal(["OFFER_NOTE_SAVED", "OFFER_NOTE_DELETED"], auditStore.Events.Select(e => e.Action));
    }

    [Fact]
    public async Task ANoteOfAnApplicationNoLongerOnFile_IsNeitherListedNorRead()
    {
        var application = await InterviewingAsync();
        await Service().SaveAsync(application.Id, Offer(), User, None);

        await applications.DeleteAsync(application.Id, None);

        Assert.Empty(await Service().ListAsync(None));
        Assert.Null(await Service().GetAsync(application.Id, None));
    }

    [Fact]
    public async Task DeletingTheJob_DeletesTheNotesOfItsApplications_AndNoNoteOfAnotherJob()
    {
        var gone = await InterviewingAsync();
        var kept = await InterviewingAsync();
        await Service().SaveAsync(gone.Id, Offer(), User, None);
        await Service().SaveAsync(kept.Id, Offer(), User, None);

        await new JobService(jobs, applications, Audit, NullLogger<JobService>.Instance, clock, offers).DeleteAsync(gone.JobId, User, None);

        Assert.Equal(kept.Id, Assert.Single(await offers.ListAsync(None)).ApplicationId);
        Assert.Equal(kept.Id, Assert.Single(await Service().ListAsync(None)).ApplicationId);
    }
}
