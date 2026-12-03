using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>What a search knows of a posting at its source: the name it has there, when it was published, and when the search found it.</summary>
public sealed record PostingSighting(string? ExternalId, DateTimeOffset? PostedAt, DateTimeOffset SeenAt);

/// <param name="offers">The offer notes of the applications, deleted with their job.</param>
/// <param name="interviewPlans">The interview plans of the jobs, deleted with their job.</param>
public sealed class JobService(IRepository<Job> jobs, IRepository<JobApplication> applications, AuditService audit, ILogger<JobService> logger, TimeProvider? clock = null,
    IRepository<OfferNote>? offers = null, IRepository<InterviewPlan>? interviewPlans = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public async Task<IReadOnlyList<Job>> ListAsync(CancellationToken cancellationToken) =>
        (await jobs.ListAsync(cancellationToken)).OrderByDescending(j => j.CreatedAt).Select(WithCurrentSponsorship).ToList();

    public async Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await jobs.GetAsync(id, cancellationToken) is { } job ? WithCurrentSponsorship(job) : null;

    /// <summary>
    /// Stores a new job. <paramref name="found"/> is what a search knows of the posting at its source; a job that is
    /// added by hand has none. <paramref name="roleFamily"/> is the user's role the title matched, when a search
    /// found it. An address that is no web address is refused (ArgumentException).
    /// </summary>
    public async Task<Job> CreateAsync(string title, string company, string? location, string? source, string? url, string description, Guid userId, CancellationToken cancellationToken,
        PostingSighting? found = null, string? roleFamily = null)
    {
        var job = Job.Create(title, company, location ?? "", source ?? "MANUAL", url, description);
        if (found is not null) job = job.Sighted(found.SeenAt, null, found.ExternalId, found.PostedAt);
        job = job with
        {
            Sponsorship = SponsorshipClassifier.Classify(job.Title, job.Description, job.Location, job.Source, job.Url, time.GetUtcNow(), job.Company),
            RoleFamily = string.IsNullOrWhiteSpace(roleFamily) ? null : roleFamily.Trim()
        };
        await jobs.UpsertAsync(job, cancellationToken);
        await applications.UpsertAsync(JobApplication.Create(job.Id), cancellationToken);
        logger.LogInformation("Job {JobId} created for {Company}: {Title} (source={Source})", job.Id, job.Company, job.Title, job.Source);
        await audit.RecordAsync(userId, "JOB_CREATED", "Job", job.Id.ToString(), "SUCCESS", $"{job.Title} @ {job.Company}", cancellationToken);
        return job;
    }

    /// <summary>
    /// The job that has this address already, or null. Two addresses that differ only in what does not name a posting
    /// are the same (<see cref="JobUrl"/>). The oldest such job is given.
    /// </summary>
    public async Task<Job?> FindByAddressAsync(string? url, CancellationToken cancellationToken) =>
        JobUrl.Canonical(url) is null
            ? null
            : (await jobs.ListAsync(cancellationToken)).Where(job => JobUrl.Same(job.Url, url)).OrderBy(job => job.CreatedAt).FirstOrDefault();

    /// <summary>
    /// Records for every stored job what a search found out about its posting (<see cref="Job.Sighted"/>), in one
    /// step. Returns how many jobs it changed.
    /// </summary>
    public Task<int> SightAllAsync(Func<Job, Job> sighted, CancellationToken cancellationToken) => jobs.UpdateAllAsync(sighted, cancellationToken);

    /// <summary>
    /// Changes a job as it is stored now, and saves it. Whoever worked on a job for a while (an analysis that waited
    /// for the model, a discovery run) writes its result through this, so that what was saved meanwhile, such as a
    /// status the user set, is not overwritten by an earlier copy of the job. Returns null when the job is gone.
    /// </summary>
    public async Task<Job?> UpdateAsync(Guid id, Func<Job, Job> change, CancellationToken cancellationToken)
    {
        var updated = await jobs.UpdateAsync(id, change, cancellationToken);
        if (updated is null) return null;
        logger.LogInformation("Job {JobId} saved with status {Status}", updated.Id, updated.Status);
        return WithCurrentSponsorship(updated);
    }

    /// <summary>
    /// What the stored job says about sponsorship, read by the current rules. A job saved by an earlier version is
    /// read again here, in memory; the file changes only when the job is next saved.
    /// </summary>
    private Job WithCurrentSponsorship(Job job)
    {
        var evidence = SponsorshipClassifier.For(job, time.GetUtcNow());
        return ReferenceEquals(evidence, job.Sponsorship) ? job : job with { Sponsorship = evidence };
    }

    /// <summary>
    /// Replaces what was read from the posting with the user's own status, or, without a status, goes back to what
    /// the posting says. The user's status is kept when the posting is read again.
    /// </summary>
    public async Task<Job?> SetSponsorshipAsync(Guid id, SponsorshipStatus? status, string? note, Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        SponsorshipEvidence? before = null;
        var changed = false;
        // Applied to the job as it is stored at this moment, so that nothing saved meanwhile is lost.
        var updated = await jobs.UpdateAsync(id, stored =>
        {
            before = SponsorshipClassifier.For(stored, now);
            // Going back to what the posting says changes nothing when the user had set no status.
            if (status is null && before.Correction is null) return stored;
            changed = true;
            var chosenOrRead = status is { } chosen
                ? before.CorrectedTo(chosen, userId, note, now)
                : SponsorshipClassifier.Classify(stored.Title, stored.Description, stored.Location, stored.Source, stored.Url, now, stored.Company);
            return stored with { Sponsorship = chosenOrRead, UpdatedAt = now };
        }, cancellationToken);
        if (updated is null) return null;
        if (!changed) return WithCurrentSponsorship(updated);
        var after = updated.Sponsorship!;
        logger.LogInformation("Job {JobId} sponsorship status set to {Status} ({Origin})", id, after.Status, status is null ? "read from the posting" : "chosen by the user");
        await audit.RecordAsync(userId, status is null ? "SPONSORSHIP_CORRECTION_REMOVED" : "SPONSORSHIP_CORRECTED", "Job", id.ToString(), "SUCCESS",
            status is null
                ? $"{before!.Status} -> {after.Status}, as the posting reads"
                : $"{before!.Status} -> {after.Status}; the posting reads {after.Correction!.ReadFromPosting}{(after.Correction.Note is null ? "" : "; note recorded")}",
            cancellationToken);
        return updated;
    }

    /// <summary>Records a recruiter contact the user found themselves. Contacts are never guessed or scraped.</summary>
    public async Task<Job?> SetRecruiterContactAsync(Guid id, RecruiterContactStatus status, string? name, string? email, string? source, Guid userId, CancellationToken cancellationToken)
    {
        var updated = await jobs.UpdateAsync(id, stored => stored with { Recruiter = RecruiterContact.Create(status, name, email, source), UpdatedAt = DateTimeOffset.UtcNow }, cancellationToken);
        if (updated is null) return null;
        await audit.RecordAsync(userId, "RECRUITER_CONTACT_RECORDED", "Job", id.ToString(), "SUCCESS", $"Status={status}; Source={updated.Recruiter!.Source}", cancellationToken);
        return WithCurrentSponsorship(updated);
    }

    public async Task<Job?> SetCountryAsync(Guid id, string? countryCode, Guid userId, CancellationToken cancellationToken)
    {
        var updated = await jobs.UpdateAsync(id, stored => stored.WithCountry(countryCode), cancellationToken);
        if (updated is null) return null;
        logger.LogInformation("Job {JobId} country set to {Country}", id, updated.CountryCode ?? "(none)");
        await audit.RecordAsync(userId, "JOB_COUNTRY_SET", "Job", id.ToString(), "SUCCESS", updated.CountryCode, cancellationToken);
        return WithCurrentSponsorship(updated);
    }

    /// <summary>
    /// Dismisses a job, with the reason the user gave (<see cref="OutcomeReasons.Dismissal"/>) or none. Dismissing a
    /// dismissed job again replaces its reason.
    /// </summary>
    /// <exception cref="ArgumentException">The reason is not one of the list, or its note is too long. Nothing is changed.</exception>
    public async Task<Job?> DismissAsync(Guid id, Guid userId, CancellationToken cancellationToken, string? reasonCode = null, string? note = null)
    {
        if (string.IsNullOrWhiteSpace(reasonCode) && !string.IsNullOrWhiteSpace(note))
            throw new ArgumentException("A note goes with a reason: choose the reason first.", nameof(note));
        var reason = string.IsNullOrWhiteSpace(reasonCode) ? null : OutcomeReasons.Given(OutcomeReasons.Dismissal, reasonCode, note, time.GetUtcNow());
        var dismissed = await jobs.UpdateAsync(id, stored => stored.Dismiss(reason), cancellationToken);
        if (dismissed is null)
        {
            logger.LogWarning("Job {JobId} could not be dismissed because it was not found", id);
            return null;
        }

        logger.LogInformation("Job {JobId} dismissed ({Reason})", id, reason?.Code ?? "no reason given");
        // The reason is recorded; what the user wrote beside it stays in the job, not in the audit log.
        await audit.RecordAsync(userId, "JOB_DISMISSED", "Job", id.ToString(), "SUCCESS",
            reason is null ? null : $"Reason: {reason.Code}{(reason.Note is null ? "" : "; note recorded")}", cancellationToken);
        return WithCurrentSponsorship(dismissed);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var deleted = await jobs.DeleteAsync(id, cancellationToken);
        if (!deleted)
        {
            logger.LogWarning("Job {JobId} delete requested but the job was not found", id);
            return false;
        }

        var deletedApplications = 0;
        foreach (var app in (await applications.ListAsync(cancellationToken)).Where(a => a.JobId == id))
        {
            await applications.DeleteAsync(app.Id, cancellationToken);
            // What the user noted of an offer goes with the application: pay is nothing to keep for a job that is gone.
            if (offers is not null) await offers.DeleteAsync(app.Id, cancellationToken);
            deletedApplications++;
        }

        // The questions, notes and interviews of the job go with it.
        if (interviewPlans is not null) await interviewPlans.DeleteAsync(id, cancellationToken);

        logger.LogInformation("Job {JobId} deleted along with {DeletedApplications} linked application(s)", id, deletedApplications);
        await audit.RecordAsync(userId, "JOB_DELETED", "Job", id.ToString(), "SUCCESS", null, cancellationToken);
        return true;
    }
}
