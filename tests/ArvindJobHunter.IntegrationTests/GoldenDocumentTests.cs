using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Xml.Linq;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.ResumeAutomation.Word;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>
/// Golden documents (Phase 4, step 4.6). A master resume stored under <c>Golden/</c>, made once from code
/// (<see cref="WriteMaster"/>) and kept, gets the changes of each case applied by the document writer. The document part
/// of the result must equal the expected one stored beside it, every other part must equal the master's, and the master
/// itself must not change. Parts are compared as XML, without the revision ids Word adds.
/// <para>
/// To accept a deliberate change of the writer: run these tests with <c>AJH_UPDATE_GOLDEN=1</c>, which writes the
/// expected files again from what the writer makes now, and review the difference before committing it.
/// <c>AJH_UPDATE_GOLDEN=master</c> makes the master again as well.
/// </para>
/// </summary>
public sealed class GoldenDocumentTests : IDisposable
{
    private static readonly string Golden = Path.Combine(SourceDirectory(), "Golden");
    private static readonly string MasterPath = Path.Combine(Golden, "master.docx");
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-golden-{Guid.NewGuid():N}");

    public GoldenDocumentTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private static string SourceDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    private static string? Update => Environment.GetEnvironmentVariable("AJH_UPDATE_GOLDEN");

    private const string Summary = "Backend engineer with nine years of experience building payment services for European banks.";

    private static ResumeChange Change(string section, string oldText, string newText) => new(section, oldText, newText, ["CandidateFact:C#"]);

    /// <summary>The changes each case writes: those a version's user accepted, as execution writes them.</summary>
    private static IReadOnlyList<ResumeChange> ChangesOf(string name) => name switch
    {
        // The original text runs across three runs, the middle one in italics.
        "summary-across-runs" => [Change("SUMMARY", "nine years of experience building", "nine years of experience designing and building")],
        "bullet-keeps-numbering" => [Change("EXPERIENCE", "Built payment APIs in C# on Azure.", "Built and ran payment APIs in C# on Azure.")],
        "bold-title-keeps-tab" => [Change("EXPERIENCE", "Senior Software Engineer", "Lead Software Engineer")],
        "reordered-skills" => [Change("SKILLS", "C#, Azure, Docker", "Azure, C#, Docker")],
        // The user accepted the first change and rejected the second, which names a skill no fact states.
        "rejected-change-not-written" => ResumeVersion.Propose(Guid.NewGuid(), MasterPath,
            [
                Change("EXPERIENCE", "Led the migration to Docker containers.", "Led the team's migration to Docker containers."),
                Change("SKILLS", "C#, Azure, Docker", "C#, Azure, Docker, Kubernetes")
            ])
            .WithDecision("c1", ResumeChange.Accepted, DateTimeOffset.UtcNow)
            .WithDecision("c2", ResumeChange.Rejected, DateTimeOffset.UtcNow)
            .AcceptedChanges(),
        "unfound-change-skipped" => [Change("SUMMARY", "A sentence this resume does not have.", "Anything at all.")],
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    public static TheoryData<string> Cases => new()
    {
        "summary-across-runs", "bullet-keeps-numbering", "bold-title-keeps-tab", "reordered-skills", "rejected-change-not-written", "unfound-change-skipped"
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task EachCase_WritesTheExpectedDocument_LeavesEveryOtherPartAsTheMastersIs_AndTheMasterUnchanged(string name)
    {
        EnsureMaster();
        var before = SHA256.HashData(File.ReadAllBytes(MasterPath));
        var output = Path.Combine(directory, $"{name}.docx");

        var report = await new OpenXmlResumeDocumentService().ApplyChangesAsync(MasterPath, output, ChangesOf(name), CancellationToken.None);

        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(MasterPath)));
        var expectedPath = Path.Combine(Golden, "expected", $"{name}.document.xml");
        var written = Canonical(Part(output, "word/document.xml"));
        if (Update is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(expectedPath)!);
            File.WriteAllText(expectedPath, XDocument.Parse(written).ToString() + Environment.NewLine);
        }

        Assert.True(File.Exists(expectedPath), $"No expected document for {name}. Run the tests with AJH_UPDATE_GOLDEN=1 once, and review what it writes.");
        Assert.Equal(Canonical(File.ReadAllText(expectedPath)), written);
        // The writer changes the text of the body and nothing else: styles, numbering, the header and the section stay.
        var masterParts = Parts(MasterPath);
        var outputParts = Parts(output);
        Assert.Equal(masterParts.Keys.Order(), outputParts.Keys.Order());
        foreach (var (part, content) in masterParts.Where(pair => pair.Key != "word/document.xml"))
            Assert.True(content == outputParts[part], $"The part {part} differs from the master's.");
        Assert.Equal(name == "unfound-change-skipped" ? 1 : 0, report.Skipped.Count);
    }

    [Fact]
    public async Task AChangeTheUserRejected_IsNeverWritten_AndOneTheyAcceptedIs()
    {
        EnsureMaster();
        var output = Path.Combine(directory, "decided.docx");

        await new OpenXmlResumeDocumentService().ApplyChangesAsync(MasterPath, output, ChangesOf("rejected-change-not-written"), CancellationToken.None);

        var text = string.Concat(XDocument.Parse(Part(output, "word/document.xml")).Descendants(W + "t").Select(t => t.Value));
        Assert.Contains("Led the team's migration to Docker containers.", text);
        Assert.DoesNotContain("Kubernetes", text);
        Assert.Contains("C#, Azure, Docker", text);
    }

    [Fact]
    public void TheMaster_HasWhatTheCasesRelyOn()
    {
        EnsureMaster();
        var parts = Parts(MasterPath);
        var body = XDocument.Parse(Part(MasterPath, "word/document.xml"));

        Assert.Contains("word/styles.xml", parts.Keys);
        Assert.Contains("word/numbering.xml", parts.Keys);
        Assert.Contains(parts.Keys, part => part.StartsWith("word/header", StringComparison.Ordinal));
        Assert.Equal(2, body.Descendants(W + "numPr").Count());
        Assert.Contains(body.Descendants(W + "r"), run => run.Element(W + "rPr")?.Element(W + "i") is not null);
        Assert.Contains(Summary, string.Concat(body.Descendants(W + "t").Select(t => t.Value)));
    }

    /// <summary>The XML of a part, without revision ids and formatting, so that two equal parts compare equal.</summary>
    private static string Canonical(string xml)
    {
        var document = XDocument.Parse(xml);
        foreach (var attribute in document.Descendants().Attributes().Where(a => a.Name.Namespace == W && a.Name.LocalName.StartsWith("rsid", StringComparison.Ordinal)).ToList())
            attribute.Remove();
        return document.ToString(SaveOptions.DisableFormatting);
    }

    private static string Part(string path, string name)
    {
        using var archive = ZipFile.OpenRead(path);
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    /// <summary>Every part of a package, as canonical XML, or as Base64 for a part that is no XML.</summary>
    private static Dictionary<string, string> Parts(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        return archive.Entries.Where(entry => !entry.FullName.EndsWith('/')).ToDictionary(entry => entry.FullName, entry =>
        {
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var bytes = memory.ToArray();
            return entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)
                ? Canonical(System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'))
                : Convert.ToBase64String(bytes);
        });
    }

    /// <summary>The master is stored once and kept; it is made again only on request, as its bytes are what the cases rest on.</summary>
    private static void EnsureMaster()
    {
        lock (MasterLock)
        {
            if (File.Exists(MasterPath) && (Update != "master" || masterMade)) return;
            Directory.CreateDirectory(Golden);
            WriteMaster(MasterPath);
            masterMade = true;
        }
    }

    private static readonly object MasterLock = new();
    private static bool masterMade;

    /// <summary>
    /// A resume as Word writes one: styles, a bulleted list, a header, a section with A4 pages, bold and italic runs, a
    /// tab between a title and its dates, and a sentence that runs across three runs. Part ids are fixed, so that the
    /// master comes out the same each time it is made.
    /// </summary>
    private static void WriteMaster(string path)
    {
        {
            using var document = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
            var main = document.AddMainDocumentPart();

            var styles = main.AddNewPart<StyleDefinitionsPart>("rIdStyles");
            styles.Styles = new Styles(
                ParagraphStyle("Normal", "Normal", new RunProperties(new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri" }, new FontSize { Val = "21" }), isDefault: true),
                ParagraphStyle("Title", "Title", new RunProperties(new Bold(), new FontSize { Val = "36" })),
                ParagraphStyle("Heading1", "heading 1", new RunProperties(new Bold(), new Color { Val = "1F5FBF" }, new FontSize { Val = "26" })),
                ParagraphStyle("ListBullet", "List Bullet", new RunProperties()));
            styles.Styles.Save();

            var numbering = main.AddNewPart<NumberingDefinitionsPart>("rIdNumbering");
            numbering.Numbering = new Numbering(
                new AbstractNum(new Level(new NumberingFormat { Val = NumberFormatValues.Bullet }, new LevelText { Val = "•" },
                    new PreviousParagraphProperties(new Indentation { Left = "360", Hanging = "360" })) { LevelIndex = 0 }) { AbstractNumberId = 1 },
                new NumberingInstance(new AbstractNumId { Val = 1 }) { NumberID = 1 });
            numbering.Numbering.Save();

            var header = main.AddNewPart<HeaderPart>("rIdHeader");
            header.Header = new Header(new Paragraph(new Run(new Text("Jordan Avery · Curriculum Vitae"))));
            header.Header.Save();

            main.Document = new Document(new Body(
                Styled("Title", Plain("Jordan Avery")),
                new Paragraph(Bold("Email: "), Plain("jordan@example.com"), new Run(new TabChar()), Plain("Berlin, Germany")),
                Styled("Heading1", Plain("Summary")),
                new Paragraph(Plain("Backend engineer with nine "), Italic("years of experience"), Plain(" building payment services for European banks.")),
                Styled("Heading1", Plain("Experience")),
                new Paragraph(Bold("Senior Software Engineer"), Plain(", Contoso GmbH"), new Run(new TabChar()), Plain("03/2021 – 05/2024")),
                Bullet("Built payment APIs in C# on Azure."),
                Bullet("Led the migration to Docker containers."),
                Styled("Heading1", Plain("Skills")),
                new Paragraph(Plain("C#, Azure, Docker")),
                Styled("Heading1", Plain("Education")),
                new Paragraph(Plain("BSc Computer Science, 2016")),
                new SectionProperties(
                    new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(header) },
                    new PageSize { Width = 11906, Height = 16838 },
                    new PageMargin { Top = 1134, Right = 1134, Bottom = 1134, Left = 1134, Header = 567, Footer = 567, Gutter = 0 })));
            main.Document.Save();
        }

        static Style ParagraphStyle(string id, string name, RunProperties run, bool isDefault = false) =>
            new(new StyleName { Val = name }, run) { Type = StyleValues.Paragraph, StyleId = id, Default = isDefault ? new OnOffValue(true) : null };

        static Run Plain(string text) => new(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        static Run Bold(string text) => new(new RunProperties(new Bold()), new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        static Run Italic(string text) => new(new RunProperties(new Italic()), new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        static Paragraph Styled(string style, Run run) => new(new ParagraphProperties(new ParagraphStyleId { Val = style }), run);
        static Paragraph Bullet(string text) =>
            new(new ParagraphProperties(new ParagraphStyleId { Val = "ListBullet" }, new NumberingProperties(new NumberingLevelReference { Val = 0 }, new NumberingId { Val = 1 })), Plain(text));
    }
}
