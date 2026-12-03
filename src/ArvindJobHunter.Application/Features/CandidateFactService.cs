using System.Text.RegularExpressions;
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

    /// <summary>
    /// Stores a fact the user accepted from a document. It is unverified until the user verifies it.
    /// <paramref name="inTheUsersWords"/> records that the user reworded it before accepting it; the evidence keeps
    /// the document's own text.
    /// </summary>
    public async Task<CandidateFact> AddImportedAsync(string factType, string name, string value, string sourceType, FactProvenance source, Guid userId, CancellationToken cancellationToken, bool inTheUsersWords = false)
    {
        var fact = CandidateFact.CreateImported(factType, name, value, sourceType, source);
        await repository.UpsertAsync(fact, cancellationToken);
        logger.LogInformation("Candidate fact {FactId} imported unverified from {Document}: {FactType} / {FactName}", fact.Id, source.DocumentName, fact.FactType, fact.Name);
        await audit.RecordAsync(userId, "FACT_CREATED", "CandidateFact", fact.Id.ToString(), "SUCCESS",
            $"{fact.FactType}:{fact.Name} (imported from {source.DocumentName}{(inTheUsersWords ? " in your words" : "")}; unverified)", cancellationToken);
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

    /// <summary>
    /// Removes a fact the user rejects. The audit trail keeps what it said, whether it was verified and where it was
    /// read from, so that the user can still tell later what was removed.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var existing = await repository.GetAsync(id, cancellationToken);
        var deleted = existing is not null && await repository.DeleteAsync(id, cancellationToken);
        if (deleted)
        {
            logger.LogInformation("Candidate fact {FactId} deleted", id);
            await audit.RecordAsync(userId, "FACT_DELETED", "CandidateFact", id.ToString(), "SUCCESS", Describe(existing!), cancellationToken);
        }
        else
        {
            logger.LogWarning("Candidate fact {FactId} delete requested but the fact was not found", id);
        }
        return deleted;
    }

    /// <summary>
    /// The user's decision that two facts are one claim: <paramref name="otherId"/> is removed, and the documents it
    /// was read from are recorded with <paramref name="keptId"/>. The kept fact's wording and verification stay as
    /// they are (<see cref="CandidateFact.MergeFrom"/>), so a merge never makes a fact trusted. Null when either fact
    /// is not found.
    /// </summary>
    /// <exception cref="FactMergeException">The two are one fact, or facts of different types.</exception>
    public async Task<CandidateFact?> MergeAsync(Guid keptId, Guid otherId, Guid userId, CancellationToken cancellationToken)
    {
        if (keptId == otherId) throw new FactMergeException("A fact cannot be merged with itself.");
        var kept = await repository.GetAsync(keptId, cancellationToken);
        var other = await repository.GetAsync(otherId, cancellationToken);
        if (kept is null || other is null) return null;
        // Checked before anything is written, so that a refused merge changes nothing.
        if (!string.Equals(kept.FactType, other.FactType, StringComparison.OrdinalIgnoreCase))
            throw new FactMergeException($"Only facts of one type can be merged: “{kept.Name}” is {kept.FactType} and “{other.Name}” is {other.FactType}.");

        var merged = await repository.UpdateAsync(keptId, stored => stored.MergeFrom(other), cancellationToken);
        if (merged is null) return null;
        await repository.DeleteAsync(otherId, cancellationToken);
        var added = merged.Provenance.Count(source => !kept.HasSourceDocument(source.DocumentHash));
        logger.LogInformation("Candidate fact {OtherId} merged into {FactId}: {Added} source(s) added; verification unchanged", otherId, keptId, added);
        await audit.RecordAsync(userId, "FACT_MERGED", "CandidateFact", keptId.ToString(), "SUCCESS",
            Cap($"{Describe(other)} -> merged into {merged.FactType}:{merged.Name}, which stays {(merged.IsTrusted() ? "verified" : "unverified")}; {added} source(s) added"),
            cancellationToken);
        return merged;
    }

    /// <summary>
    /// Pairs of facts that may be one claim written twice (<see cref="SimilarFacts"/>). A hint for the user, who
    /// decides; nothing is merged here.
    /// </summary>
    public async Task<IReadOnlyList<(CandidateFact First, CandidateFact Second)>> ListSimilarAsync(CancellationToken cancellationToken) =>
        SimilarFacts.Find(await repository.ListAsync(cancellationToken));

    private const int MaxAuditDetail = 600;

    /// <summary>A fact as the audit trail keeps it once it is gone: what it said, whether it was in use, and where it came from.</summary>
    private static string Describe(CandidateFact fact)
    {
        var origin = fact.Provenance.Count > 0
            ? "read from " + string.Join(", ", fact.Provenance.Select(Where))
            : string.IsNullOrWhiteSpace(fact.SourceReference) ? "typed in" : $"typed in; source: {fact.SourceReference}";
        return Cap($"{fact.FactType}:{fact.Name}; {(fact.IsTrusted() ? "verified" : "unverified")}; {origin}");
    }

    // "resume.docx, paragraph 5": positions are stored from zero and named from one, as the pages show them.
    private static string Where(FactProvenance source) =>
        source.Paragraph is { } position
            ? $"{source.DocumentName}, {(source.DocumentName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "line" : "paragraph")} {position + 1}"
            : source.DocumentName;

    private static string Cap(string text) => text.Length <= MaxAuditDetail ? text : text[..(MaxAuditDetail - 1)] + "…";
}

/// <summary>Two facts cannot be merged as asked: they are one fact, or facts of different types. Nothing was changed.</summary>
public sealed class FactMergeException(string message) : InvalidOperationException(message);

/// <summary>
/// Facts that may be one claim written twice: of one type, with the same words once letter case, spacing, a full stop
/// at the end and a plural "s" are set aside, and, for a name of at most <see cref="MaxWordsForQualifiers"/> words, a
/// version or a note in brackets at its end: "Angular" and "Angular 17", "REST API" and "REST APIs", "C#" and
/// "C# (.NET)". Other words make another claim, however close: "Azure" and "Azure DevOps", "Java" and "JavaScript".
/// A hint for the user, who decides.
/// </summary>
public static partial class SimilarFacts
{
    public const int MaxWordsForQualifiers = 4;

    public static IReadOnlyList<(CandidateFact First, CandidateFact Second)> Find(IReadOnlyList<CandidateFact> facts)
    {
        var named = facts.Select(fact => (Fact: fact, Key: Key(fact.Name))).Where(entry => entry.Key.Length > 0).ToList();
        var pairs = new List<(CandidateFact, CandidateFact)>();
        for (var i = 0; i < named.Count; i++)
        {
            for (var j = i + 1; j < named.Count; j++)
            {
                if (!string.Equals(named[i].Fact.FactType, named[j].Fact.FactType, StringComparison.OrdinalIgnoreCase)) continue;
                if (SameWords(named[i].Key, named[j].Key)) pairs.Add((named[i].Fact, named[j].Fact));
            }
        }

        return pairs;
    }

    public static bool Similar(string first, string second)
    {
        var (a, b) = (Key(first), Key(second));
        return a.Length > 0 && b.Length > 0 && SameWords(a, b);
    }

    private static bool SameWords(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || PluralOf(a, b) || PluralOf(b, a);

    // "APIs" for "API": a lower-case "s" after a word of at least three characters that ends in a letter.
    private static bool PluralOf(string word, string plural) =>
        word.Length >= 3 && char.IsLetter(word[^1]) && plural.Length == word.Length + 1 && plural[^1] == 's'
        && plural.StartsWith(word, StringComparison.OrdinalIgnoreCase);

    private static string Key(string name)
    {
        var text = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ',', ';', ':').Trim();
        if (text.Split(' ').Length > MaxWordsForQualifiers) return text;
        // "Angular 17 (LTS)": the note, then the version.
        for (var round = 0; round < 2; round++)
        {
            var stripped = Qualifier().Replace(text, "").TrimEnd('.', ',', ';', ':').Trim();
            if (stripped.Length == 0 || stripped == text) break;
            text = stripped;
        }

        return text;
    }

    // A note in brackets, or a version ("17", "8.0", "v2", "3+"), at the end of a name.
    [GeneratedRegex(@"\s*\([^()]*\)$|\s+[vV]?\d+(?:\.\d+)*\+?$", RegexOptions.None, 1000)]
    private static partial Regex Qualifier();
}