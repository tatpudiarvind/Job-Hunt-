namespace ArvindJobHunter.Domain.Entities;

public sealed record ResumeVersion(
    Guid Id,
    Guid JobId,
    string MasterPath,
    string? OutputPath,
    ResumeVersionStatus Status,
    IReadOnlyList<ResumeChange> Changes,
    Guid? ApprovalId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? PdfPath = null,
    string? PdfSha256 = null,
    string? CountryCode = null,
    ResumeTemplateChoice Template = ResumeTemplateChoice.KeepMasterTemplate)
{
    public static ResumeVersion Propose(Guid jobId, string masterPath, IReadOnlyList<ResumeChange> changes, string? countryCode = null)
    {
        var now = DateTimeOffset.UtcNow;
        // Every change waits for the user's decision. Only the changes the user accepts are put up for approval and written.
        var proposed = changes.Select(change => change with { Decision = ResumeChange.Proposed, DecidedAt = null }).ToList();
        return new ResumeVersion(Guid.NewGuid(), jobId, masterPath, null, ResumeVersionStatus.PROPOSED, proposed, null, now, now, CountryCode: countryCode).WithChangeIds();
    }

    /// <summary>The changes the user accepted, in their order. These, and only these, are approved and written.</summary>
    public IReadOnlyList<ResumeChange> AcceptedChanges() => Changes.Where(change => change.IsAccepted()).ToList();

    // The template line is only added for non-default choices so approvals made before templates existed keep their hash.
    // Only accepted changes are in it, written as before; a version stored before changes had decisions counts every
    // change as accepted, so the approvals of that time keep their hash too.
    public string PayloadForApproval() =>
        string.Join("\n", AcceptedChanges().Select(c => $"{c.Section}|{c.OldText}|{c.NewText}")) +
        (Template == ResumeTemplateChoice.KeepMasterTemplate ? "" : $"\nTEMPLATE|{Template}|{CountryCode}|{MasterPath}");

    /// <summary>
    /// The same version with an id for each change: c1, c2… in their order. A version stored by an earlier version of
    /// the app has none; the ids are worked out the same way each time it is read.
    /// </summary>
    public ResumeVersion WithChangeIds()
    {
        if (Changes.All(change => !string.IsNullOrWhiteSpace(change.Id))) return this;
        var used = Changes.Select(change => change.Id).Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.Ordinal);
        var next = 0;
        string NextId()
        {
            string id;
            do id = $"c{++next}"; while (!used.Add(id));
            return id;
        }

        return this with { Changes = Changes.Select(change => string.IsNullOrWhiteSpace(change.Id) ? change with { Id = NextId() } : change).ToList() };
    }

    /// <summary>
    /// Records the user's decision on one change: <see cref="ResumeChange.Accepted"/>, <see cref="ResumeChange.Rejected"/>
    /// or <see cref="ResumeChange.Proposed"/> (undecided again). When that changes which changes are accepted, an
    /// approval asked for earlier covered other changes, so the version waits for a new one.
    /// </summary>
    /// <exception cref="ArgumentException">Not one of the three decisions.</exception>
    /// <exception cref="KeyNotFoundException">The version has no change with this id.</exception>
    public ResumeVersion WithDecision(string changeId, string decision, DateTimeOffset at)
    {
        if (decision is not (ResumeChange.Accepted or ResumeChange.Rejected or ResumeChange.Proposed))
            throw new ArgumentException($"A change is {ResumeChange.Accepted}, {ResumeChange.Rejected} or {ResumeChange.Proposed}, not “{decision}”.", nameof(decision));
        var versioned = WithChangeIds();
        if (!versioned.Changes.Any(change => change.Id == changeId)) throw new KeyNotFoundException($"This resume version has no change {changeId}.");
        var decided = versioned with
        {
            Changes = versioned.Changes.Select(change => change.Id == changeId
                ? change with { Decision = decision, DecidedAt = decision == ResumeChange.Proposed ? null : at }
                : change).ToList(),
            UpdatedAt = at
        };
        return decided.PayloadForApproval() == PayloadForApproval() ? decided : decided with { Status = ResumeVersionStatus.PROPOSED, ApprovalId = null };
    }

    public ResumeVersion WithTemplate(ResumeTemplateChoice template, string masterPath) =>
        this with { Template = template, MasterPath = masterPath, Status = ResumeVersionStatus.PROPOSED, ApprovalId = null, UpdatedAt = DateTimeOffset.UtcNow };

    public ResumeVersion WithApproval(Guid approvalId) =>
        this with { ApprovalId = approvalId, UpdatedAt = DateTimeOffset.UtcNow };

    public ResumeVersion MarkApproved() => this with { Status = ResumeVersionStatus.APPROVED, UpdatedAt = DateTimeOffset.UtcNow };

    public ResumeVersion MarkRejected() => this with { Status = ResumeVersionStatus.REJECTED, UpdatedAt = DateTimeOffset.UtcNow };

    public ResumeVersion MarkGenerated(string outputPath) =>
        this with { Status = ResumeVersionStatus.GENERATED, OutputPath = outputPath, UpdatedAt = DateTimeOffset.UtcNow };

    public ResumeVersion WithPdf(string pdfPath, string sha256) =>
        this with { PdfPath = pdfPath, PdfSha256 = sha256, UpdatedAt = DateTimeOffset.UtcNow };
}

/// <summary>Keep the user's own master layout, or use the master uploaded for the job's country.</summary>
public enum ResumeTemplateChoice { KeepMasterTemplate, CountryTemplate }

/// <summary>
/// One replacement in the resume. <see cref="Evidence"/> names the candidate facts the new text rests on, each as
/// <see cref="FactReferencePrefix"/> followed by the fact's name. <see cref="Decision"/> is the user's: a change is
/// written only once the user accepts it. A change stored before changes had decisions has none, and counts as
/// accepted: the approval of its time covered every change of its version.
/// </summary>
/// <param name="StartsSentence">
/// Whether the original text begins a sentence, a line or a bullet of its paragraph, so that a capital at the start of
/// the new text says nothing by itself. Null for a change stored before it was recorded: the start is then read as the
/// middle of a sentence. It is not part of the approval's payload.
/// </param>
public sealed record ResumeChange(
    string Section,
    string OldText,
    string NewText,
    IReadOnlyList<string> Evidence,
    string? Id = null,
    string? Decision = null,
    DateTimeOffset? DecidedAt = null,
    bool? StartsSentence = null)
{
    public const string FactReferencePrefix = "CandidateFact:";
    public const string Proposed = "PROPOSED";
    public const string Accepted = "ACCEPTED";
    public const string Rejected = "REJECTED";

    public bool IsAccepted() => Decision is null || Decision == Accepted;
}
