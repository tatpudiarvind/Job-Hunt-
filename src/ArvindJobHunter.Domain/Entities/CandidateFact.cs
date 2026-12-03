namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// One claim about the candidate. A fact is trusted (used for matching, tailoring, emails and application forms) only
/// while <see cref="IsTrusted"/> is true, and only a user action can make it so. Importing never does.
/// </summary>
public sealed record CandidateFact(
    Guid Id,
    string FactType,
    string Name,
    string Value,
    string SourceType,
    string SourceReference,
    bool IsVerified,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public const string ManualSource = "MANUAL";
    public const string ResumeSource = "RESUME";

    /// <summary>The most recent source documents are kept; older ones are dropped beyond this number.</summary>
    public const int MaxSources = 10;

    private readonly IReadOnlyList<FactProvenance> provenance = [];

    /// <summary>The user who verified the fact. Empty for unverified facts and for data written by earlier versions.</summary>
    public Guid? VerifiedBy { get; init; }

    /// <summary>Documents the fact was found in, oldest first. Empty for facts the user typed in and for older data.</summary>
    public IReadOnlyList<FactProvenance> Provenance
    {
        get => provenance;
        init => provenance = value ?? [];
    }

    public static CandidateFact Create(string factType, string name, string value, string sourceReference, string sourceType = ManualSource)
    {
        if (string.IsNullOrWhiteSpace(factType)) throw new ArgumentException("Fact type is required.", nameof(factType));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Fact name is required.", nameof(name));
        var now = DateTimeOffset.UtcNow;
        return new CandidateFact(Guid.NewGuid(), factType.Trim().ToUpperInvariant(), name.Trim(), value.Trim(), sourceType, sourceReference.Trim(), false, null, now, now);
    }

    /// <summary>A fact read from a document. It starts unverified and carries the evidence it was read from.</summary>
    public static CandidateFact CreateImported(string factType, string name, string value, string sourceType, FactProvenance source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Create(factType, name, value, source.DocumentName, DocumentSourceType(sourceType)) with { Provenance = [source] };
    }

    /// <summary>
    /// Records the user's decision. Verifying names the user who decided; a document fact that is marked verified
    /// without one is not trusted (<see cref="IsTrusted"/>) and is set back to unverified when the application starts.
    /// </summary>
    public CandidateFact SetVerification(bool verified, Guid? verifiedBy = null)
    {
        var now = DateTimeOffset.UtcNow;
        return this with { IsVerified = verified, VerifiedAt = verified ? now : null, VerifiedBy = verified ? verifiedBy : null, UpdatedAt = now };
    }

    /// <summary>
    /// Names the user who verified a fact that is already verified. Only for data written before a verification
    /// recorded its user, when the audit trail shows who it was. It never verifies anything.
    /// </summary>
    public CandidateFact WithVerifier(Guid userId) => IsVerified && VerifiedBy is null ? this with { VerifiedBy = userId } : this;

    /// <summary>Adds a document the fact was found in. The claim and its verification do not change.</summary>
    public CandidateFact WithSource(FactProvenance source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (HasSourceDocument(source.DocumentHash)) return this;
        var sources = Provenance.Append(source).ToList();
        if (sources.Count > MaxSources) sources = sources.Skip(sources.Count - MaxSources).ToList();
        return this with { Provenance = sources, UpdatedAt = DateTimeOffset.UtcNow };
    }

    /// <summary>
    /// Replaces the claim with the wording of a document. The claim changed, so an earlier verification no longer
    /// applies and is withdrawn, and from then on the fact counts as read from that kind of document: it needs the
    /// user's review like any other imported fact.
    /// </summary>
    public CandidateFact ReplaceValue(string value, string sourceType, FactProvenance source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var replaced = SetVerification(false) with { Value = value.Trim(), SourceType = DocumentSourceType(sourceType) };
        return replaced.WithSource(source);
    }

    /// <summary>
    /// Rewords the claim at the user's request. The claim is no longer the one that was verified, so an earlier
    /// verification is withdrawn; the user verifies the new wording like any other fact. Type, source and recorded
    /// evidence stay, so a fact read from a document still shows the text it was read from beside the new wording.
    /// </summary>
    public CandidateFact Edit(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Fact name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Fact value is required.", nameof(value));
        var (newName, newValue) = (name.Trim(), value.Trim());
        if (string.Equals(newName, Name, StringComparison.Ordinal) && string.Equals(newValue, Value, StringComparison.Ordinal)) return this;
        return SetVerification(false) with { Name = newName, Value = newValue };
    }

    /// <summary>
    /// Takes in another fact that the user says is the same claim. The documents the other was read from are
    /// recorded with this fact, oldest first and at most <see cref="MaxSources"/>; a document both were read from is
    /// listed once, as this fact recorded it. The wording, the type and the verification are this fact's own: the
    /// claim in these words is the one the user did or did not verify, so a merge never makes a fact trusted.
    /// Returns this fact unchanged when the other adds no document.
    /// </summary>
    public CandidateFact MergeFrom(CandidateFact other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Id == Id) throw new ArgumentException("A fact cannot be merged with itself.", nameof(other));
        if (!string.Equals(FactType, other.FactType, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Only facts of one type can be merged: this is {FactType}, the other {other.FactType}.", nameof(other));

        var added = other.Provenance
            .Where(source => !HasSourceDocument(source.DocumentHash))
            .DistinctBy(source => source.DocumentHash, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (added.Count == 0) return this;
        var sources = Provenance.Concat(added).OrderBy(source => source.ImportedAt).ToList();
        if (sources.Count > MaxSources) sources = sources.Skip(sources.Count - MaxSources).ToList();
        return this with { Provenance = sources, UpdatedAt = DateTimeOffset.UtcNow };
    }

    /// <summary>True when the user typed the fact in, as opposed to it being read from a document.</summary>
    public bool IsManual() => string.Equals(SourceType, ManualSource, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the fact may be used for matching, tailoring, emails and forms. It must be verified, and a fact read
    /// from a document must also name the user who verified it: such a fact marked verified without a user was
    /// verified by nobody. Everything that uses facts asks this, not <see cref="IsVerified"/>.
    /// </summary>
    public bool IsTrusted() => IsVerified && (VerifiedBy is not null || IsManual());

    /// <summary>A fact read from a document that the user has not verified yet.</summary>
    public bool NeedsReview() => !IsManual() && !IsTrusted();

    /// <summary>Type and name identify a fact; letter case and spacing do not matter.</summary>
    public bool Matches(string factType, string name) =>
        string.Equals(FactType, factType.Trim(), StringComparison.OrdinalIgnoreCase)
        && string.Equals(Normalize(Name), Normalize(name), StringComparison.OrdinalIgnoreCase);

    public bool HasValue(string value) => string.Equals(Normalize(Value), Normalize(value), StringComparison.OrdinalIgnoreCase);

    public bool HasSourceDocument(string documentHash) =>
        Provenance.Any(source => string.Equals(source.DocumentHash, documentHash, StringComparison.OrdinalIgnoreCase));

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string DocumentSourceType(string sourceType)
    {
        if (string.IsNullOrWhiteSpace(sourceType) || string.Equals(sourceType.Trim(), ManualSource, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A fact read from a document needs a source type other than MANUAL.", nameof(sourceType));
        return sourceType.Trim().ToUpperInvariant();
    }
}
