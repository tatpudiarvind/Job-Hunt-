using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

public sealed class JobService(IRepository<Job> jobs, IRepository<JobApplication> applications, AuditService audit, ILogger<JobService> logger, TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public async Task<IReadOnlyList<Job>> ListAsync(CancellationToken cancellationToken) =>
        (await jobs.ListAsync(cancellationToken)).OrderByDescending(j => j.CreatedAt).Select(WithCurrentSponsorship).ToList();

    public async Task<Job?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await jobs.GetAsync(id, cancellationToken) is { } job ? WithCurrentSponsorship(job) : null;

    public async Task<Job> CreateAsync(string title, string company, string? location, string? source, string? url, string description, Guid userId, CancellationToken cancellationToken)
    {
        var job = Job.Create(title, company, location ?? "", source ?? "MANUAL", url, description);
        job = job with { Sponsorship = SponsorshipClassifier.Classify(job.Title, job.Description, job.Location, job.Source, job.Url, time.GetUtcNow()) };
        await jobs.UpsertAsync(job, cancellationToken);
        await applications.UpsertAsync(JobApplication.Create(job.Id), cancellationToken);
        logger.LogInformation("Job {JobId} created for {Company}: {Title} (source={Source})", job.Id, job.Company, job.Title, job.Source);
        await audit.RecordAsync(userId, "JOB_CREATED", "Job", job.Id.ToString(), "SUCCESS", $"{job.Title} @ {job.Company}", cancellationToken);
        return job;
    }

    public async Task SaveAsync(Job job, CancellationToken cancellationToken)
    {
        await jobs.UpsertAsync(job, cancellationToken);
        logger.LogInformation("Job {JobId} saved with status {Status}", job.Id, job.Status);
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
        var job = await GetAsync(id, cancellationToken);
        if (job is null) return null;
        var now = time.GetUtcNow();
        var before = job.Sponsorship!;
        var after = status is { } chosen
            ? before.CorrectedTo(chosen, userId, note, now)
            : SponsorshipClassifier.Classify(job.Title, job.Description, job.Location, job.Source, job.Url, now);
        var updated = job with { Sponsorship = after, UpdatedAt = now };
        await jobs.UpsertAsync(updated, cancellationToken);
        logger.LogInformation("Job {JobId} sponsorship status set to {Status} ({Origin})", id, after.Status, status is null ? "read from the posting" : "chosen by the user");
        await audit.RecordAsync(userId, status is null ? "SPONSORSHIP_CORRECTION_REMOVED" : "SPONSORSHIP_CORRECTED", "Job", id.ToString(), "SUCCESS",
            status is null
                ? $"{before.Status} -> {after.Status}, as the posting reads"
                : $"{before.Status} -> {after.Status}; the posting reads {after.Correction!.ReadFromPosting}{(after.Correction.Note is null ? "" : "; note recorded")}",
            cancellationToken);
        return updated;
    }

    /// <summary>Records a recruiter contact the user found themselves. Contacts are never guessed or scraped.</summary>
    public async Task<Job?> SetRecruiterContactAsync(Guid id, RecruiterContactStatus status, string? name, string? email, string? source, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(id, cancellationToken);
        if (job is null) return null;
        var updated = job with { Recruiter = RecruiterContact.Create(status, name, email, source), UpdatedAt = DateTimeOffset.UtcNow };
        await jobs.UpsertAsync(updated, cancellationToken);
        await audit.RecordAsync(userId, "RECRUITER_CONTACT_RECORDED", "Job", id.ToString(), "SUCCESS", $"Status={status}; Source={updated.Recruiter!.Source}", cancellationToken);
        return updated;
    }

    public async Task<Job?> SetCountryAsync(Guid id, string? countryCode, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(id, cancellationToken);
        if (job is null) return null;
        var updated = job.WithCountry(countryCode);
        await jobs.UpsertAsync(updated, cancellationToken);
        logger.LogInformation("Job {JobId} country set to {Country}", id, updated.CountryCode ?? "(none)");
        await audit.RecordAsync(userId, "JOB_COUNTRY_SET", "Job", id.ToString(), "SUCCESS", updated.CountryCode, cancellationToken);
        return updated;
    }

    public async Task<Job?> DismissAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(id, cancellationToken);
        if (job is null)
        {
            logger.LogWarning("Job {JobId} could not be dismissed because it was not found", id);
            return null;
        }
        var dismissed = job.Dismiss();
        await jobs.UpsertAsync(dismissed, cancellationToken);
        logger.LogInformation("Job {JobId} dismissed", id);
        await audit.RecordAsync(userId, "JOB_DISMISSED", "Job", id.ToString(), "SUCCESS", null, cancellationToken);
        return dismissed;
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
            deletedApplications++;
        }

        logger.LogInformation("Job {JobId} deleted along with {DeletedApplications} linked application(s)", id, deletedApplications);
        await audit.RecordAsync(userId, "JOB_DELETED", "Job", id.ToString(), "SUCCESS", null, cancellationToken);
        return true;
    }
}
