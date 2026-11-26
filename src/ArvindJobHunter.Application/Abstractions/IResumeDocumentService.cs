using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Abstractions;

public sealed record ResumeDocument(IReadOnlyList<ResumeParagraph> Paragraphs);

/// <param name="Index">Position of the paragraph in the document, counted from zero. For a PDF it is the text line.</param>
/// <param name="Text">
/// The characters of the paragraph as the file stores them. In a Word file a tab and a line break inside a paragraph
/// are not characters, so they are missing here and the words on either side run together; text deleted with change
/// tracking on is still part of it. Resume edits are matched against this text.
/// </param>
/// <param name="Style">The paragraph style of a Word file, when it has one.</param>
/// <param name="DisplayText">
/// The paragraph as it reads on the page: a tab is a tab, a line break is a line break, and text that was deleted
/// with change tracking on is not there. Null when it is the same as <paramref name="Text"/>. Anything that quotes
/// the resume, such as the fact import, reads this.
/// </param>
public sealed record ResumeParagraph(int Index, string Text, string? Style, string? DisplayText = null);

public sealed record ResumeChangeReport(string OutputPath, IReadOnlyList<ResumeChange> Applied, IReadOnlyList<ResumeChange> Skipped);

/// <summary>Read-only master resume; every tailored document is a copy.</summary>
public interface IResumeDocumentService
{
    Task<ResumeDocument> ReadAsync(string path, CancellationToken cancellationToken);
    Task<ResumeChangeReport> ApplyChangesAsync(string masterPath, string outputPath, IReadOnlyList<ResumeChange> changes, CancellationToken cancellationToken);
}
