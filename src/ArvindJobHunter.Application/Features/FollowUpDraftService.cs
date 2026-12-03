using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>What a follow-up e-mail of an application says, from the fixed template, before it is written anywhere.</summary>
public sealed record FollowUpContent(Guid JobId, string To, string Subject, string Body);

/// <summary>
/// Drafts a polite follow-up email for an application. It only creates a local draft;
/// sending still requires the normal email approval and execution.
/// </summary>
public sealed class FollowUpDraftService(
    IRepository<JobApplication> applications,
    IRepository<Job> jobs,
    CandidateProfileService profiles,
    EmailDraftService emails)
{
    public async Task<EmailDraft?> DraftAsync(Guid applicationId, Guid userId, CancellationToken cancellationToken) =>
        await ComposeAsync(applicationId, cancellationToken) is { } content ? await CreateAsync(content, userId, cancellationToken) : null;

    /// <summary>What the follow-up of an application would say. Nothing is written. Null when there is no such application.</summary>
    /// <exception cref="KeyNotFoundException">The job of the application is no longer on file.</exception>
    public async Task<FollowUpContent?> ComposeAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await applications.GetAsync(applicationId, cancellationToken);
        if (application is null) return null;
        var job = await jobs.GetAsync(application.JobId, cancellationToken) ?? throw new KeyNotFoundException("Job not found.");
        var profile = await profiles.GetCurrentAsync(cancellationToken);
        var (subject, body) = Compose(job, application, profile?.Name);
        return new FollowUpContent(job.Id, job.Recruiter?.Email ?? "", subject, body);
    }

    /// <summary>Writes the follow-up as a local draft. It is sent only through an approval.</summary>
    public Task<EmailDraft> CreateAsync(FollowUpContent content, Guid userId, CancellationToken cancellationToken) =>
        emails.CreateAsync(content.JobId, "FOLLOW_UP", content.To, content.Subject, content.Body, userId, cancellationToken);

    public static (string Subject, string Body) Compose(Job job, JobApplication application, string? candidateName)
    {
        var greeting = string.IsNullOrWhiteSpace(job.Recruiter?.Name) ? "Hello" : $"Hello {job.Recruiter!.Name}";
        var appliedOn = application.History.LastOrDefault(h => h.To == ApplicationStatus.APPLIED)?.At ?? application.UpdatedAt;
        var name = string.IsNullOrWhiteSpace(candidateName) ? "" : $"\n{candidateName}";
        var subject = $"Following up: {job.Title} application";
        var body =
            $"{greeting},\n\n" +
            $"I applied for the {job.Title} role at {job.Company} on {appliedOn:d MMMM yyyy} and wanted to follow up. " +
            "I remain very interested in the position and would be glad to share any further information that would help.\n\n" +
            $"Thank you for your time.\n\nKind regards,{name}";
        return (subject, body);
    }
}
