using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Proposes a follow-up e-mail for each reminder that has fallen due: one local draft for each due time, written with
/// the fixed template of <see cref="FollowUpDraftService"/>. It asks for no approval and sends nothing; the user reads
/// the draft, edits it and asks for approval on the Emails page, as for any draft.
/// </summary>
public sealed class FollowUpProposalService(
    IRepository<JobApplication> applications,
    FollowUpDraftService drafts,
    AuditService audit,
    ILogger<FollowUpProposalService> logger,
    TimeProvider? clock = null)
{
    /// <summary>Writes a draft for each reminder due now that has none for its due time, and returns the drafts written.</summary>
    public async Task<IReadOnlyList<EmailDraft>> ProposeDueAsync(CancellationToken cancellationToken)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var proposed = new List<EmailDraft>();
        foreach (var application in (await applications.ListAsync(cancellationToken)).Where(a => a.NeedsFollowUpProposal(now)))
        {
            if (await ProposeAsync(application.Id, now, cancellationToken) is { } draft) proposed.Add(draft);
        }

        if (proposed.Count > 0) logger.LogInformation("Proposed {Count} follow-up draft(s) for reminders due by {Now:u}", proposed.Count, now);
        return proposed;
    }

    private async Task<EmailDraft?> ProposeAsync(Guid applicationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Claimed on the application as it is stored now: two checks at once, or a reminder moved or cleared meanwhile,
        // never give a second draft for one due time, nor a draft for a reminder that is no longer due.
        JobApplication? claimed = null;
        await applications.UpdateAsync(applicationId, stored =>
        {
            if (!stored.NeedsFollowUpProposal(now)) return stored;
            claimed = stored;
            return stored.MarkFollowUpProposed();
        }, cancellationToken);
        if (claimed is null) return null;
        var (dueAt, previous) = (claimed.FollowUpDueAt!.Value, claimed.FollowUpProposedFor);

        FollowUpContent content;
        try
        {
            content = await drafts.ComposeAsync(applicationId, cancellationToken)
                ?? throw new KeyNotFoundException("The application is no longer on file.");
        }
        catch (Exception ex)
        {
            // Nothing was written: the claim is given back, so that the next check tries again.
            await applications.UpdateAsync(applicationId, stored =>
                stored.FollowUpProposedFor == dueAt ? stored with { FollowUpProposedFor = previous } : stored, CancellationToken.None);
            if (ex is OperationCanceledException && cancellationToken.IsCancellationRequested) throw;
            logger.LogWarning(ex, "No follow-up draft could be proposed for application {ApplicationId}; the next check tries again", applicationId);
            return null;
        }

        // From here on the draft may be on file, so the claim is kept whatever fails, and the writes are not cancelled
        // halfway: a missing draft can still be written by hand, a second draft for one reminder could not be told apart
        // from a new one.
        EmailDraft draft;
        try
        {
            draft = await drafts.CreateAsync(content, LocalUser.Id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The follow-up draft of application {ApplicationId} may not have been written, and the reminder due {DueAt:u} is not proposed again; "
                + "if the Emails page has no such draft, use Draft email under the application's follow-up reminder on the Applications page", applicationId, dueAt);
            return null;
        }

        try
        {
            await audit.RecordAsync(LocalUser.Id, "FOLLOW_UP_PROPOSED", nameof(JobApplication), applicationId.ToString(), "DRAFTED",
                $"Follow-up draft {draft.Id} proposed for the reminder due {dueAt:u}. Nothing was sent, and no approval was asked for.", CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Follow-up draft {DraftId} was proposed for application {ApplicationId}, but the audit log could not record it", draft.Id, applicationId);
        }

        logger.LogInformation("Follow-up draft {DraftId} proposed for application {ApplicationId}, reminder due {DueAt:u}", draft.Id, applicationId, dueAt);
        return draft;
    }
}
