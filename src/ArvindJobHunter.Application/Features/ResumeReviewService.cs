using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <param name="Master">The paragraph of the master, as it reads.</param>
/// <param name="Tailored">The same paragraph in the copy, as the accepted changes leave it.</param>
/// <param name="ChangeIds">The accepted changes applied to it.</param>
public sealed record ResumeReviewParagraph(int Index, string? Style, string Master, string Tailored, bool Changed, IReadOnlyList<string> ChangeIds);

/// <param name="Outcome">
/// APPLIED: accepted, and in the copy. NOT_FOUND: accepted, but its original text is not in the resume by the time it
/// comes, so the copy does not have it. NOT_ACCEPTED: undecided or rejected, so the copy does not have it.
/// </param>
/// <param name="ParagraphIndex">The paragraph it changes; for one not accepted, the paragraph whose text it quotes. Null when none has it.</param>
public sealed record ResumeReviewChange(string Id, string Section, string? Decision, string Outcome, int? ParagraphIndex, string OldText, string NewText, IReadOnlyList<string> Evidence)
{
    public const string Applied = "APPLIED";
    public const string NotFound = "NOT_FOUND";
    public const string NotAccepted = "NOT_ACCEPTED";
}

/// <summary>
/// A resume version beside its master: every paragraph of both, aligned, the outcome of each change, and the estimate of
/// the master and of the copy. <paramref name="EstimateUnavailable"/> says why there is no estimate, when there is none.
/// </summary>
public sealed record ResumeReview(
    Guid ResumeVersionId,
    Guid JobId,
    string Status,
    IReadOnlyList<ResumeReviewParagraph> Paragraphs,
    IReadOnlyList<ResumeReviewChange> Changes,
    AtsEstimate? Before,
    AtsEstimate? After,
    string? EstimateUnavailable);

/// <summary>Builds the side-by-side review of a resume version. The master is only read, and no copy is written for it.</summary>
public sealed class ResumeReviewService(ResumeService resumes, IRepository<Job> jobs, AtsService ats)
{
    /// <exception cref="ResumeUnavailableException">The master resume of the version cannot be read.</exception>
    public async Task<ResumeReview?> ReviewAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var version = await resumes.GetAsync(versionId, cancellationToken);
        if (version is null) return null;

        var master = await ats.ReadMasterAsync(version.MasterPath, cancellationToken);
        var tailored = TailoredText.Apply(master.Paragraphs, version.AcceptedChanges());
        var appliedTo = tailored.Paragraphs.SelectMany(p => p.Changes.Select(change => (change.Id, p.Index)))
            .Where(pair => pair.Id is not null).GroupBy(pair => pair.Id!).ToDictionary(group => group.Key, group => group.First().Index);

        var changes = version.Changes.Select(change =>
        {
            int? index;
            string outcome;
            if (!change.IsAccepted())
            {
                outcome = ResumeReviewChange.NotAccepted;
                index = master.Paragraphs.FirstOrDefault(p => change.OldText.Length > 0 && p.Text.Contains(change.OldText, StringComparison.Ordinal))?.Index;
            }
            else if (change.Id is not null && appliedTo.TryGetValue(change.Id, out var at))
            {
                outcome = ResumeReviewChange.Applied;
                index = at;
            }
            else
            {
                outcome = ResumeReviewChange.NotFound;
                index = null;
            }

            return new ResumeReviewChange(change.Id ?? "", change.Section, change.Decision, outcome, index, change.OldText, change.NewText, change.Evidence);
        }).ToList();

        var paragraphs = tailored.Paragraphs.Select(p => new ResumeReviewParagraph(p.Index, p.Style, p.MasterText, p.Text, p.Changes.Count > 0,
            p.Changes.Select(change => change.Id ?? "").ToList())).ToList();

        var job = await jobs.GetAsync(version.JobId, cancellationToken);
        AtsEstimate? before = null, after = null;
        string? unavailable = null;
        if (job is null) unavailable = "The job of this resume version is no longer stored, so there is no posting to compare with.";
        else if (job.Analysis is null) unavailable = "Analyze the job to see the estimate before and after.";
        else
        {
            before = await ats.EstimateAsync(job, version, version.MasterPath, master, null, cancellationToken);
            after = await ats.EstimateAsync(job, version, version.MasterPath, master, tailored, cancellationToken);
        }

        return new ResumeReview(version.Id, version.JobId, version.Status.ToString(), paragraphs, changes, before, after, unavailable);
    }
}
