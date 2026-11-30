using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// The text of a tailored copy, worked out without writing one. As the document writer does, each change in turn
/// replaces the first place its original text stands, in the first paragraph that has it as the earlier changes left
/// it; a change whose original text stands nowhere is skipped. The master is only read.
/// </summary>
public static class TailoredText
{
    /// <param name="MasterText">The paragraph of the master, as it reads on the page.</param>
    /// <param name="Text">The paragraph of the copy: the master's text, or the text the changes made of it.</param>
    /// <param name="Changes">The changes applied to it, in their order.</param>
    public sealed record Paragraph(int Index, string? Style, string MasterText, string Text, IReadOnlyList<ResumeChange> Changes);

    /// <param name="Skipped">Changes whose original text no paragraph has by the time they come: the copy does not have them.</param>
    public sealed record Result(IReadOnlyList<Paragraph> Paragraphs, IReadOnlyList<ResumeChange> Skipped);

    public static Result Apply(IReadOnlyList<ResumeParagraph> master, IReadOnlyList<ResumeChange> changes)
    {
        // Matched against the text as stored, as the writer matches it; shown as it reads.
        var texts = master.Select(p => p.Text).ToList();
        var applied = master.Select(_ => new List<ResumeChange>()).ToList();
        var skipped = new List<ResumeChange>();
        foreach (var change in changes)
        {
            var target = string.IsNullOrEmpty(change.OldText) ? -1 : texts.FindIndex(text => text.Contains(change.OldText, StringComparison.Ordinal));
            if (target < 0)
            {
                skipped.Add(change);
                continue;
            }

            var at = texts[target].IndexOf(change.OldText, StringComparison.Ordinal);
            texts[target] = texts[target][..at] + change.NewText + texts[target][(at + change.OldText.Length)..];
            applied[target].Add(change);
        }

        var paragraphs = master.Select((p, i) =>
        {
            var reads = p.DisplayText ?? p.Text;
            return new Paragraph(p.Index, p.Style, reads, applied[i].Count == 0 ? reads : texts[i], applied[i]);
        }).ToList();
        return new Result(paragraphs, skipped);
    }
}
