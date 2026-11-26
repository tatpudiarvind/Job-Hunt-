using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// The only place a fact's verification changes. <see cref="SetVerificationAsync"/> is reached from the user's own
/// action and is audited; importing adds facts, sources and values but never verifies anything.
/// </summary>
public sealed class CandidateFactService(IRepository<CandidateFact> repository, AuditService audit, ILogger<CandidateFactService> logger)
{
    public Task<IReadOnlyList<CandidateFact>> ListAsync(CancellationToken cancellationToken) => repository.ListAsync(cancellationToken);

    /// <summary>
    /// The facts that may be used. A document fact marked verified without naming the user who verified it is left
    /// out: nobody verified it. Matching, discovery, tailoring and form answers all read facts through this method.
    /// </summary>
    public async Task<IReadOnlyList<CandidateFact>> ListVerifiedAsync(CancellationToken cancellationToken) =>
        (await repository.ListAsync(cancellationToken)).Where(f => f.IsTrusted()).ToList();

    /// <summary>Document facts the user has not verified yet. They are stored but not used anywhere.</summary>
    public async Task<int> CountNeedingReviewAsync(CancellationToken cancellationToken) =>
        (await repository.ListAsync(cancellationToken)).Count(f => f.NeedsReview());

    public async Task<CandidateFact> AddAsync(string factType, string name, string value, string? sourceReference, Guid userId, CancellationToken cancellationToken)
    {
        var fact = CandidateFact.Create(factType, name, value, sourceReference ?? "");
        await repository.UpsertAsync(fact, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} created: {FactType} / {FactName}", fact.Id, fact.FactType, fact.Name);
        await audit.RecordAsync(userId, "FACT_CREATED", "CandidateFact", fact.Id.ToString(), "SUCCESS", $"{fact.FactType}:{fact.Name}", cancellationToken);
        return fact;
    }

    /// <summary>Stores a fact the user accepted from a document. It is unverified until the user verifies it.</summary>
    public async Task<CandidateFact> AddImportedAsync(string factType, string name, string value, string sourceType, FactProvenance source, Guid userId, CancellationToken cancellationToken)
    {
        var fact = CandidateFact.CreateImported(factType, name, value, sourceType, source);
        await repository.UpsertAsync(fact, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} imported unverified from {Document}: {FactType} / {FactName}", fact.Id, source.DocumentName, fact.FactType, fact.Name);
        await audit.RecordAsync(userId, "FACT_CREATED", "CandidateFact", fact.Id.ToString(), "SUCCESS",
            $"{fact.FactType}:{fact.Name} (imported from {source.DocumentName}; unverified)", cancellationToken);
        return fact;
    }

    /// <summary>Records a document as evidence for an existing fact. The claim and its verification stay as they are.</summary>
    public async Task<CandidateFact?> AddSourceAsync(Guid id, FactProvenance source, Guid userId, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAsync(id, cancellationToken);
        if (existing is null) return null;
        var updated = existing.WithSource(source);
        if (ReferenceEquals(updated, existing)) return existing;
        await repository.UpsertAsync(updated, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} now lists {Document} as a source", id, source.DocumentName);
        await audit.RecordAsync(userId, "FACT_SOURCE_ADDED", "CandidateFact", id.ToString(), "SUCCESS", source.DocumentName, cancellationToken);
        return updated;
    }

    /// <summary>
    /// Replaces a fact's value with the one in a document, at the user's request. The fact becomes unverified and
    /// counts as read from that document, so it waits for the user's review.
    /// </summary>
    public async Task<CandidateFact?> ReplaceValueFromSourceAsync(Guid id, string value, string sourceType, FactProvenance source, Guid userId, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAsync(id, cancellationToken);
        if (existing is null) return null;
        var updated = existing.ReplaceValue(value, sourceType, source);
        await repository.UpsertAsync(updated, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} value replaced from {Document}; verification withdrawn", id, source.DocumentName);
        await audit.RecordAsync(userId, "FACT_VALUE_REPLACED", "CandidateFact", id.ToString(), "SUCCESS",
            $"{existing.FactType}:{existing.Name} from {source.DocumentName}; {(existing.IsTrusted() ? "verification withdrawn" : "unverified")}", cancellationToken);
        return updated;
    }

    /// <summary>
    /// Rewords a fact at the user's request. A reworded claim is not the one that was verified, so it becomes
    /// unverified and is left out of everything until the user verifies it again. Nothing changes, and nothing is
    /// recorded, when the wording is the same.
    /// </summary>
    public async Task<CandidateFact?> EditAsync(Guid id, string name, string value, Guid userId, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAsync(id, cancellationToken);
        if (existing is null) return null;
        var updated = existing.Edit(name, value);
        if (ReferenceEquals(updated, existing)) return existing;
        await repository.UpsertAsync(updated, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} reworded by the user; {Verification}", id, existing.IsTrusted() ? "verification withdrawn" : "it was unverified");
        await audit.RecordAsync(userId, "FACT_EDITED", "CandidateFact", id.ToString(), "SUCCESS",
            $"{existing.FactType}:{existing.Name} -> {updated.Name}; {(existing.IsTrusted() ? "verification withdrawn" : "unverified")}", cancellationToken);
        return updated;
    }

    public async Task<CandidateFact?> SetVerificationAsync(Guid id, bool verified, Guid userId, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAsync(id, cancellationToken);
        if (existing is null)
        {
            logger.LogWarning("Candidate fact {FactId} could not be {Operation} because it was not found", id, verified ? "verified" : "invalidated");
            return null;
        }
        var updated = existing.SetVerification(verified, userId);
        await repository.UpsertAsync(updated, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} marked as {State}", id, verified ? "verified" : "unverified");
        await audit.RecordAsync(userId, verified ? "FACT_VERIFIED" : "FACT_INVALIDATED", "CandidateFact", id.ToString(), "SUCCESS", null, cancellationToken);
        return updated;
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var deleted = await repository.DeleteAsync(id, cancellationToken);
        if (deleted)
        {
            logger.LogInformation("Candidate fact {FactId} deleted", id);
            await audit.RecordAsync(userId, "FACT_DELETED", "CandidateFact", id.ToString(), "SUCCESS", null, cancellationToken);
        }
        else
        {
            logger.LogWarning("Candidate fact {FactId} delete requested but the fact was not found", id);
        }
        return deleted;
    }
}
