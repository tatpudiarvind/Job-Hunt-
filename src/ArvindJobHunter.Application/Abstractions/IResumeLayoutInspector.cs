namespace ArvindJobHunter.Application.Abstractions;

/// <summary>
/// What a resume file holds besides its paragraphs: tables, text boxes, text set in columns, and the text of its page
/// headers and footers. Programs that read resumes can read these out of order or not at all.
/// </summary>
public sealed record ResumeLayout(int Tables, int TextBoxes, int ColumnSections, string HeaderFooterText);

public interface IResumeLayoutInspector
{
    /// <summary>The layout of a Word document; null for a file whose layout is not read (a PDF), or one that cannot be read.</summary>
    ResumeLayout? Inspect(string path);
}
