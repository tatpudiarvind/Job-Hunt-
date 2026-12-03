using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// A resume change rests on the verified facts it names as evidence. They are checked when the change is proposed,
/// but a fact can lose its verification afterwards: the user withdraws or rewords it, an import replaces its value,
/// or a backup is restored. The same check therefore runs again each time the change moves towards the resume: when
/// it is put up for approval, when the user approves it and when the approved change is applied.
/// <para>
/// Only the changes the user accepted are checked: only they are approved and written. Besides naming verified facts,
/// a change may state only what those facts or the text it replaces state (<see cref="ClaimEvidence"/>): a number,
/// a name, a technology, a title. It may name the job it is written for as that job ("… targeting the Backend
/// Engineer position at Contoso"). Its new text stands where its original text stands, so a capital at its start
/// says nothing by itself only where the original text begins a sentence (<see cref="ResumeChange.StartsSentence"/>).
/// </para>
/// </summary>
public sealed class ResumeEvidenceCheck(IRepository<ResumeVersion> resumes, CandidateFactService facts, IRepository<Job>? jobs = null)
{
    private const int MaxNamesShown = 5;
    private const int MaxNameLength = 80;

    /// <summary>Why the resume changes behind this approval may not go ahead now. Null when they may, or when the approval is for something else.</summary>
    public async Task<string?> ProblemAsync(ApprovalRequest approval, CancellationToken cancellationToken)
    {
        if (approval.ActionType != ApprovalActionType.APPLY_RESUME_CHANGES) return null;
        return await resumes.GetAsync(approval.TargetId, cancellationToken) is { } version ? await ProblemAsync(version, cancellationToken) : null;
    }

    /// <summary>Why the accepted changes of this resume version may not go ahead now, or null when they may.</summary>
    public async Task<string?> ProblemAsync(ResumeVersion version, CancellationToken cancellationToken) =>
        Problem(version.AcceptedChanges(), await facts.ListVerifiedAsync(cancellationToken), await JobAsync(version.JobId, cancellationToken));

    /// <summary>Why this one change may not be accepted now, or null when it may.</summary>
    public async Task<string?> ProblemAsync(ResumeVersion version, ResumeChange change, CancellationToken cancellationToken) =>
        Problem([change], await facts.ListVerifiedAsync(cancellationToken), await JobAsync(version.JobId, cancellationToken));

    private async Task<Job?> JobAsync(Guid jobId, CancellationToken cancellationToken) =>
        jobs is null ? null : await jobs.GetAsync(jobId, cancellationToken);

    /// <summary>
    /// Every change must name evidence, everything it names must be a fact that is verified now, and its new text may
    /// state only what those facts and the text it replaces state. Evidence stored by an earlier version, which names
    /// no fact, does not count: nothing checked it.
    /// </summary>
    /// <param name="job">The job the changes are written for; it may be named as that job. Null when it is not known.</param>
    public static string? Problem(IReadOnlyList<ResumeChange> changes, IReadOnlyList<CandidateFact> verifiedFacts, Job? job = null)
    {
        var verified = verifiedFacts.Select(f => f.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var vocabulary = ClaimEvidence.Vocabulary(verifiedFacts.Where(f => f.FactType == "SKILL").Select(f => f.Name)
            .Concat(job?.Analysis?.RequiredSkills ?? []).Concat(job?.Analysis?.NiceToHaveSkills ?? []));
        string[] roles = job is null ? [] : [job.Title];
        string[] employers = job is null ? [] : [job.Company];
        var notVerified = new List<string>();
        var overstated = new List<string>();
        var withoutEvidence = 0;
        foreach (var change in changes)
        {
            var named = (change.Evidence ?? []).Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
            if (named.Count == 0) withoutEvidence++;
            var cited = new List<string>();
            var allVerified = named.Count > 0;
            foreach (var reference in named)
            {
                var name = reference.Trim();
                var isFact = name.StartsWith(ResumeChange.FactReferencePrefix, StringComparison.OrdinalIgnoreCase);
                if (isFact) name = name[ResumeChange.FactReferencePrefix.Length..].Trim();
                if (!isFact || !verified.Contains(name))
                {
                    notVerified.Add(name.Length > MaxNameLength ? name[..MaxNameLength] + "…" : name);
                    allVerified = false;
                }
                else cited.Add(name);
            }

            // What the change says is compared with its facts only once they are all verified: until then the reason above stands.
            if (!allVerified) continue;
            var support = verifiedFacts.Where(f => cited.Contains(f.Name.Trim(), StringComparer.OrdinalIgnoreCase))
                .SelectMany(f => new[] { f.Name, f.Value }).Append(change.OldText);
            var claims = ClaimEvidence.Find(change.NewText ?? "", support, vocabulary, roles, employers, change.StartsSentence ?? false);
            if (!claims.None)
                overstated.Add($"the change to “{Shorten(change.Section)}” states {Quote(claims.Numbers.Concat(claims.Names))}, which neither the facts it names nor the text it replaces state");
        }

        if (withoutEvidence == 0 && notVerified.Count == 0 && overstated.Count == 0) return null;

        var reasons = new List<string>();
        if (notVerified.Count > 0)
        {
            var names = notVerified.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var shown = string.Join(", ", names.Take(MaxNamesShown).Select(n => $"“{n}”")) + (names.Count > MaxNamesShown ? $" and {names.Count - MaxNamesShown} more" : "");
            reasons.Add($"the evidence {shown} is not a verified fact now");
        }
        if (withoutEvidence > 0) reasons.Add($"{withoutEvidence} change(s) name no evidence");
        reasons.AddRange(overstated.Take(MaxNamesShown));
        if (overstated.Count > MaxNamesShown) reasons.Add($"{overstated.Count - MaxNamesShown} more change(s) state what their facts do not");

        var advice = notVerified.Count > 0 || withoutEvidence > 0
            ? "Verify the fact again on the Profile page, or choose “Prepare application” again so that the changes rest on what is verified now."
            : overstated.Count == 1
                ? "Reject that change, or add and verify the fact that states it on the Profile page and choose “Prepare application” again."
                : "Reject those changes, or add and verify the facts that state them on the Profile page and choose “Prepare application” again.";
        return $"These resume changes cannot go ahead: {string.Join(", and ", reasons)}. {advice}";
    }

    private static string Quote(IEnumerable<string> values) => string.Join(", ", values.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxNamesShown).Select(value => $"“{value}”"));

    private static string Shorten(string? text) => string.IsNullOrWhiteSpace(text) ? "GENERAL" : text.Length > MaxNameLength ? text[..MaxNameLength] + "…" : text.Trim();
}
