using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <param name="applications">With <paramref name="resumes"/>, moves the application of a job along with the approval of its resume changes.</param>
public sealed class ApprovalService(IRepository<ApprovalRequest> repository, IRuntimeSettingsProvider settings, AuditService audit, ILogger<ApprovalService> logger, ResumeEvidenceCheck evidence,
    ApplicationService? applications = null, IRepository<ResumeVersion>? resumes = null)
{
    /// <summary>Why an approval was invalidated when a new one was asked for, for the same action on the same thing.</summary>
    public const string SupersededReason = "Superseded by a new approval request.";

    public async Task<IReadOnlyList<ApprovalRequest>> ListAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var items = await repository.ListAsync(cancellationToken);
        var result = new List<ApprovalRequest>(items.Count);
        foreach (var item in items)
        {
            if (item.Status == ApprovalStatus.PENDING && item.IsExpired(now))
            {
                var expired = item with { Status = ApprovalStatus.EXPIRED };
                await repository.UpsertAsync(expired, cancellationToken);
                logger.LogInformation("Approval {ApprovalId} ({Action}) expired unanswered at {ExpiresAt:u}", item.Id, item.ActionType, item.ExpiresAt);
                result.Add(expired);
            }
            else
            {
                result.Add(item);
            }
        }

        return result.OrderByDescending(a => a.RequestedAt).ToList();
    }

    public Task<ApprovalRequest?> GetAsync(Guid id, CancellationToken cancellationToken) => repository.GetAsync(id, cancellationToken);

    public async Task<ApprovalRequest> RequestAsync(ApprovalActionType action, string targetType, Guid targetId, string payload, string summary, Guid userId, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        foreach (var previous in (await repository.ListAsync(cancellationToken)).Where(a => a.TargetId == targetId && a.ActionType == action && a.Status is ApprovalStatus.PENDING or ApprovalStatus.APPROVED))
        {
            await repository.UpsertAsync(previous.Invalidate(SupersededReason), cancellationToken);
            logger.LogInformation("Approval {ApprovalId} ({Status}) superseded by a new {Action} request for {TargetType} {TargetId}", previous.Id, previous.Status, action, targetType, targetId);
        }

        var approval = ApprovalRequest.Create(action, targetType, targetId, payload, summary, current.Mode, userId, TimeSpan.FromHours(current.ApprovalTtlHours));
        await repository.UpsertAsync(approval, cancellationToken);
        await audit.RecordAsync(userId, "APPROVAL_REQUESTED", "ApprovalRequest", approval.Id.ToString(), "PENDING", $"{action} {targetType}:{targetId}", cancellationToken);
        return approval;
    }

    public async Task<ApprovalRequest?> DecideAsync(Guid id, bool approved, string? note, Guid userId, CancellationToken cancellationToken)
    {
        var approval = await repository.GetAsync(id, cancellationToken);
        if (approval is null) return null;
        // An approval says "yes" to the changes as they were shown, evidence included. When that evidence is no longer
        // verified, the approval is not recorded. Rejecting stays possible.
        if (approved && await evidence.ProblemAsync(approval, cancellationToken) is { } problem)
        {
            logger.LogWarning("Approval {ApprovalId} ({Action}) was not recorded: {Reason}", id, approval.ActionType, problem);
            await audit.RecordAsync(userId, "APPROVAL_BLOCKED", "ApprovalRequest", id.ToString(), "BLOCKED", problem, cancellationToken);
            throw new ApprovalViolationException(problem);
        }

        var decided = approval.Decide(approved, userId, note, DateTimeOffset.UtcNow);
        await repository.UpsertAsync(decided, cancellationToken);
        await audit.RecordAsync(userId, $"APPROVAL_{decided.Status}", "ApprovalRequest", id.ToString(), decided.Status.ToString(), note, cancellationToken);
        await MoveApplicationAsync(decided, userId, cancellationToken);
        return decided;
    }

    /// <summary>
    /// The application of a job moves with the approval of its resume changes: from AWAITING_APPROVAL to APPROVED when
    /// the user approves them, and back to RESUME_PREPARED when the user rejects them. Each move is checked against the
    /// table of allowed moves and audited, as any move; an application elsewhere in the pipeline stays where it is.
    /// </summary>
    private async Task MoveApplicationAsync(ApprovalRequest decided, Guid userId, CancellationToken cancellationToken)
    {
        if (applications is null || resumes is null || decided.ActionType != ApprovalActionType.APPLY_RESUME_CHANGES) return;
        // An approval decided after it expired is EXPIRED: nothing was decided, and the application stays.
        if (decided.Status is not (ApprovalStatus.APPROVED or ApprovalStatus.REJECTED)) return;
        if (await resumes.GetAsync(decided.TargetId, cancellationToken) is not { } version) return;
        if (await applications.GetByJobAsync(version.JobId, cancellationToken) is not { Status: ApplicationStatus.AWAITING_APPROVAL } application) return;
        // The application waits for the approval of the resume on it; an approval of an earlier version does not move it.
        if (!application.UsesResume(version.Id)) return;
        var (to, reason) = decided.Status == ApprovalStatus.APPROVED
            ? (ApplicationStatus.APPROVED, "You approved the resume changes.")
            : (ApplicationStatus.RESUME_PREPARED, "You rejected the resume changes; approval can be asked for again.");
        await applications.TryAdvanceAsync(application, to, reason, userId, cancellationToken);
    }

    public async Task InvalidateForTargetAsync(Guid targetId, string reason, Guid userId, CancellationToken cancellationToken)
    {
        foreach (var approval in (await repository.ListAsync(cancellationToken)).Where(a => a.TargetId == targetId && a.Status is ApprovalStatus.PENDING or ApprovalStatus.APPROVED))
        {
            await repository.UpsertAsync(approval.Invalidate(reason), cancellationToken);
            await audit.RecordAsync(userId, "APPROVAL_INVALIDATED", "ApprovalRequest", approval.Id.ToString(), "INVALIDATED", reason, cancellationToken);
        }
    }

    public async Task ConsumeAsync(ApprovalRequest approval, CancellationToken cancellationToken) =>
        await repository.UpsertAsync(approval.Consume(DateTimeOffset.UtcNow), cancellationToken);
}
