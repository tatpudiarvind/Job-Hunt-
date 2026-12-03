using System.Security.Cryptography;
using ArvindJobHunter.ResumeAutomation.Word;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Vml = DocumentFormat.OpenXml.Vml;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>The layout of a Word resume, read without changing the file.</summary>
public sealed class OpenXmlResumeLayoutInspectorTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-layout-{Guid.NewGuid():N}");

    public OpenXmlResumeLayoutInspectorTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private static Paragraph P(string text) => new(new Run(new Text(text)));

    private static Run TextBox(string text) => new(new Picture(new Vml.Shape(new Vml.TextBox(new TextBoxContent(P(text))))));

    private string Write(string name, Action<MainDocumentPart> fill)
    {
        var path = Path.Combine(directory, name);
        using var document = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = document.AddMainDocumentPart();
        main.Document = new Document(new Body());
        main.Document.AddNamespaceDeclaration("mc", "http://schemas.openxmlformats.org/markup-compatibility/2006");
        main.Document.AddNamespaceDeclaration("v", "urn:schemas-microsoft-com:vml");
        fill(main);
        main.Document.Save();
        return path;
    }

    [Fact]
    public void TablesTextBoxesColumnsAndTheTextOfHeadersAndFooters_AreRead_AndTheFileIsNotChanged()
    {
        var path = Write("layout.docx", main =>
        {
            var body = main.Document.Body!;
            body.Append(P("Jordan Avery"));
            body.Append(new Table(new TableRow(new TableCell(P("Skills")), new TableCell(P("C#, Azure")))));
            body.Append(new Paragraph(TextBox("Contact")));
            // Word keeps a text box twice: as a drawing, and as a fallback for older readers. It is one text box.
            body.Append(new Paragraph(new Run(new AlternateContent(
                new AlternateContentChoice(new Picture(new Vml.Shape(new Vml.TextBox(new TextBoxContent(P("Drawn")))))) { Requires = "v" },
                new AlternateContentFallback(new Picture(new Vml.Shape(new Vml.TextBox(new TextBoxContent(P("Drawn"))))))))));
            body.Append(new SectionProperties(new Columns { ColumnCount = 2 }));
            var header = main.AddNewPart<HeaderPart>();
            header.Header = new Header(P("jordan@example.com"));
            header.Header.Save();
            var footer = main.AddNewPart<FooterPart>();
            footer.Footer = new Footer(P("+49 151 2345 6789"));
            footer.Footer.Save();
        });
        var before = SHA256.HashData(File.ReadAllBytes(path));

        var layout = new OpenXmlResumeLayoutInspector().Inspect(path)!;

        Assert.Equal((1, 2, 1), (layout.Tables, layout.TextBoxes, layout.ColumnSections));
        Assert.Contains("jordan@example.com", layout.HeaderFooterText);
        Assert.Contains("+49 151 2345 6789", layout.HeaderFooterText);
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(path)));
    }

    [Fact]
    public void APlainResume_HasNoneOfThem()
    {
        var path = Write("plain.docx", main => main.Document.Body!.Append(P("Jordan Avery"), P("Experience"), new SectionProperties(new Columns { ColumnCount = 1 })));

        Assert.Equal(new ArvindJobHunter.Application.Abstractions.ResumeLayout(0, 0, 0, ""), new OpenXmlResumeLayoutInspector().Inspect(path));
    }

    [Fact]
    public void APdfOrAMissingFile_HasNoLayoutReadHere()
    {
        var pdf = Path.Combine(directory, "resume.pdf");
        File.WriteAllBytes(pdf, [0x25, 0x50, 0x44, 0x46]);

        Assert.Null(new OpenXmlResumeLayoutInspector().Inspect(pdf));
        Assert.Null(new OpenXmlResumeLayoutInspector().Inspect(Path.Combine(directory, "missing.docx")));
    }
}
