using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <param name="Reset">Document facts that were verified without the user and are unverified again.</param>
/// <param name="Confirmed">Document facts the audit trail shows the user verified; they now carry that user.</param>
/// <param name="BackupPath">Copy of the facts taken before anything changed, when a change was needed.</param>
public sealed record AutoVerifiedFactMigrationResult(int Reset, int Confirmed, string? BackupPath);

/// <summary>
/// Earlier versions marked every fact read from a resume as verified without asking. This puts those facts back to
/// unverified so the user can review them, and leaves everything the user decided alone.
/// <para>
/// It looks at document facts that are marked verified and name no user. Such a fact is already left unused
/// (<see cref="CandidateFact.IsTrusted"/>); this makes the stored data say so. If the last thing the audit trail
/// records for the fact is a FACT_VERIFIED event, which only the user's own action ever wrote, the user verified it:
/// it stays verified and now names that user. Otherwise it is set to unverified. Facts the user typed in, unverified
/// facts and the profile are never touched. Running it again changes nothing, so it runs at every start and after
/// a data import.
/// </para>
/// </summary>
public sealed class AutoVerifiedFactMigration(
    IRepository<CandidateFact> facts,
    IAuditStore auditStore,
    ICandidateFactBackup backup,
    AuditService audit,
    ILogger<AutoVerifiedFactMigration> logger)
{
    public const string BackupLabel = "pre-fact-review";

    // Every event that says what the user, or this migration, last decided about a fact's verification.
    private static readonly HashSet<string> VerificationDecisions = new(StringComparer.Ordinal)
    {
        "FACT_VERIFIED", "FACT_INVALIDATED", "FACT_VALUE_REPLACED", "FACT_EDITED", "FACT_VERIFICATION_RESET"
    };

    public async Task<AutoVerifiedFactMigrationResult> RunAsync(Guid userId, CancellationToken cancellationToken)
    {
        var unconfirmed = (await facts.ListAsync(cancellationToken))
            .Where(f => f.IsVerified && !f.IsTrusted())
            .ToList();
        if (unconfirmed.Count == 0) return new AutoVerifiedFactMigrationResult(0, 0, null);

        // A verification counts only while it is the latest decision: one that was withdrawn later proves nothing.
        var lastDecision = (await auditStore.ListAsync(cancellationToken))
            .Where(e => e.TargetType == "CandidateFact" && e.Outcome == "SUCCESS" && VerificationDecisions.Contains(e.Action))
            .GroupBy(e => e.TargetId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.At).Last(), StringComparer.OrdinalIgnoreCase);

        var backupPath = await backup.CreateAsync(BackupLabel, cancellationToken);
        var reset = 0;
        var confirmed = 0;

        foreach (var fact in unconfirmed)
        {
            if (lastDecision.TryGetValue(fact.Id.ToString(), out var decision) && decision.Action == "FACT_VERIFIED")
            {
                await facts.UpsertAsync(fact.WithVerifier(decision.UserId), cancellationToken);
                confirmed++;
                continue;
            }

            await facts.UpsertAsync(fact.SetVerification(false), cancellationToken);
            await audit.RecordAsync(userId, "FACT_VERIFICATION_RESET", "CandidateFact", fact.Id.ToString(), "SUCCESS",
                $"{fact.FactType}:{fact.Name} was marked verified without a user action; it is unverified until reviewed", cancellationToken);
            reset++;
        }

        if (reset > 0)
        {
            logger.LogWarning("{Reset} fact(s) read from a document had been marked verified without a user action and are unverified again; {Confirmed} verified by the user were kept. Backup: {Backup}",
                reset, confirmed, backupPath ?? "(none)");
            await audit.RecordAsync(userId, "AUTO_VERIFIED_FACTS_RESET", "CandidateFact", "all", "SUCCESS",
                $"Reset {reset} fact(s) to unverified for review; kept {confirmed} verified by the user; backup {backupPath ?? "not needed"}", cancellationToken);
        }
        else
        {
            logger.LogInformation("{Confirmed} document fact(s) verified by the user now record who verified them", confirmed);
        }

        return new AutoVerifiedFactMigrationResult(reset, confirmed, backupPath);
    }
}
