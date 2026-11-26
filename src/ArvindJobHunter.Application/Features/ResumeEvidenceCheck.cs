using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// A resume change rests on the verified facts it names as evidence. They are checked when the change is proposed,
/// but a fact can lose its verification afterwards: the user withdraws or rewords it, an import replaces its value,
/// or a backup is restored. The same check therefore runs again each time the change moves towards the resume: when
/// it is put up for approval, when the user approves it and when the approved change is applied.
/// </summary>
public sealed class ResumeEvidenceCheck(IRepository<ResumeVersion> resumes, CandidateFactService facts)
{
    private const int MaxNamesShown = 5;
    private const int MaxNameLength = 80;

    /// <summary>Why the resume changes behind this approval may not go ahead now. Null when they may, or when the approval is for something else.</summary>
    public async Task<string?> ProblemAsync(ApprovalRequest approval, CancellationToken cancellationToken)
    {
        if (approval.ActionType != ApprovalActionType.APPLY_RESUME_CHANGES) return null;
        return await resumes.GetAsync(approval.TargetId, cancellationToken) is { } version ? await ProblemAsync(version, cancellationToken) : null;
    }

    /// <summary>Why the changes of this resume version may not go ahead now, or null when they may.</summary>
    public async Task<string?> ProblemAsync(ResumeVersion version, CancellationToken cancellationToken) =>
        Problem(version.Changes, await facts.ListVerifiedAsync(cancellationToken));

    /// <summary>
    /// Every change must name evidence, and everything it names must be a fact that is verified now. Evidence stored
    /// by an earlier version, which names no fact, does not count: nothing checked it.
    /// </summary>
    public static string? Problem(IReadOnlyList<ResumeChange> changes, IReadOnlyList<CandidateFact> verifiedFacts)
    {
        var verified = verifiedFacts.Select(f => f.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var notVerified = new List<string>();
        var withoutEvidence = 0;
        foreach (var change in changes)
        {
            var named = (change.Evidence ?? []).Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
            if (named.Count == 0) withoutEvidence++;
            foreach (var reference in named)
            {
                var name = reference.Trim();
                var isFact = name.StartsWith(ResumeChange.FactReferencePrefix, StringComparison.OrdinalIgnoreCase);
                if (isFact) name = name[ResumeChange.FactReferencePrefix.Length..].Trim();
                if (!isFact || !verified.Contains(name)) notVerified.Add(name.Length > MaxNameLength ? name[..MaxNameLength] + "…" : name);
            }
        }

        if (withoutEvidence == 0 && notVerified.Count == 0) return null;

        var reasons = new List<string>();
        if (notVerified.Count > 0)
        {
            var names = notVerified.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var shown = string.Join(", ", names.Take(MaxNamesShown).Select(n => $"“{n}”")) + (names.Count > MaxNamesShown ? $" and {names.Count - MaxNamesShown} more" : "");
            reasons.Add($"the evidence {shown} is not a verified fact now");
        }
        if (withoutEvidence > 0) reasons.Add($"{withoutEvidence} change(s) name no evidence");

        return $"These resume changes cannot go ahead: {string.Join(", and ", reasons)}. " +
               "Verify the fact again on the Profile page, or choose “Prepare application” again so that the changes rest on what is verified now.";
    }
}
