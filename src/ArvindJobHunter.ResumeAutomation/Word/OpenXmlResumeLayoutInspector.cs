using ArvindJobHunter.Application.Abstractions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace ArvindJobHunter.ResumeAutomation.Word;

/// <summary>
/// Reads the layout of a Word resume, opened read-only: its tables, text boxes, sections set in columns, and the text
/// of its page headers and footers. A PDF has no layout read here.
/// </summary>
public sealed class OpenXmlResumeLayoutInspector : IResumeLayoutInspector
{
    public ResumeLayout? Inspect(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || OpenXmlResumeDocumentService.IsPdf(path)) return null;

        using var document = WordprocessingDocument.Open(path, isEditable: false);
        var main = document.MainDocumentPart;
        var body = main?.Document?.Body;
        if (main is null || body is null) return null;

        // Word stores a text box twice, as a drawing and as a fallback for older readers; the fallback is not counted.
        var textBoxes = body.Descendants<TextBoxContent>().Count(box => !box.Ancestors<AlternateContentFallback>().Any());
        var columns = body.Descendants<SectionProperties>().Count(section => section.GetFirstChild<Columns>()?.ColumnCount?.Value > 1);
        var headerFooter = string.Join("\n",
            main.HeaderParts.Select(part => part.Header?.InnerText ?? "").Concat(main.FooterParts.Select(part => part.Footer?.InnerText ?? ""))
                .Where(text => !string.IsNullOrWhiteSpace(text)));
        return new ResumeLayout(body.Descendants<Table>().Count(), textBoxes, columns, headerFooter);
    }
}
