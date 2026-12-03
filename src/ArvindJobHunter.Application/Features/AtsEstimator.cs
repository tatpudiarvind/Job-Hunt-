using System.Text.RegularExpressions;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Works out an <see cref="AtsEstimate"/> by fixed rules: which terms of the posting a resume's text has as whole
/// words (<see cref="AtsKeywordMap"/>), each counted once however often it stands, and checks of the structure, each
/// saying what it reads. Pure and deterministic; it makes no claim about how any particular employer's system works.
/// </summary>
public static partial class AtsEstimator
{
    public const string RulesVersion = "ats-estimate-1";

    /// <summary>From how many places a term is flagged as repeated. Repeating a term raises nothing.</summary>
    public const int RepeatedFrom = 6;

    public const string BeforeAnyHeading = "Top of the resume";

    private static readonly string[] KnownSections = ["Summary", "Experience", "Skills", "Education", "Languages", "Referees", "Personal Details"];

    /// <param name="Paragraphs">The text of the resume, paragraph by paragraph, as it reads, with the paragraph style where the file has one.</param>
    /// <param name="Layout">Null when the file's layout is not read.</param>
    public sealed record Input(
        IReadOnlyList<AtsKeywordMap.Term> Terms,
        IReadOnlyList<(string Text, string? Style)> Paragraphs,
        IReadOnlyList<CandidateFact> VerifiedFacts,
        CountryProfile Country,
        ResumeLayout? Layout,
        string FileName);

    public static AtsEstimate Estimate(Input input, string source, Guid? resumeVersionId, DateTimeOffset at)
    {
        var sections = SectionsOf(input.Paragraphs);
        var terms = input.Terms.Select(term => TermIn(term, input.Paragraphs, sections, input.VerifiedFacts)).ToList();
        var required = Coverage(terms, AtsTerm.RequiredImportance);
        var preferred = Coverage(terms, AtsTerm.PreferredImportance);
        return new AtsEstimate(RulesVersion, source, resumeVersionId, input.FileName, required, preferred, Score(required, preferred), terms, Checks(input, terms), at);
    }

    /// <summary>75% for the share of required terms and 25% for the preferred ones; one share alone when the posting names one kind only.</summary>
    public static int? Score(AtsCoverage required, AtsCoverage preferred)
    {
        if (required.Total == 0 && preferred.Total == 0) return null;
        if (preferred.Total == 0) return required.Percent;
        if (required.Total == 0) return preferred.Percent;
        return (int)Math.Round(75.0 * required.Found / required.Total + 25.0 * preferred.Found / preferred.Total, MidpointRounding.AwayFromZero);
    }

    private static AtsCoverage Coverage(IReadOnlyList<AtsTerm> terms, string importance) =>
        new(terms.Count(t => t.Importance == importance && t.Found), terms.Count(t => t.Importance == importance));

    private static AtsTerm TermIn(AtsKeywordMap.Term term, IReadOnlyList<(string Text, string? Style)> paragraphs, IReadOnlyList<string> sections, IReadOnlyList<CandidateFact> facts)
    {
        var foundAs = new List<string>();
        var where = new List<string>();
        var occurrences = 0;
        for (var i = 0; i < paragraphs.Count; i++)
        {
            var here = Find(term, paragraphs[i].Text);
            if (here.Count == 0) continue;
            occurrences += here.Count;
            foundAs.AddRange(here);
            if (!where.Contains(sections[i], StringComparer.OrdinalIgnoreCase)) where.Add(sections[i]);
        }

        var evidence = facts.Where(fact => Find(term, $"{fact.Name}\n{fact.Value}").Count > 0)
            .Select(fact => fact.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
        string? advice = null;
        if (occurrences == 0)
            advice = evidence.Count > 0
                ? $"Not in this resume, though your verified fact “{evidence[0]}” states it. If it matters for this job, say so in your own words."
                : "Do not add unless true: no verified fact states it.";
        return new AtsTerm(term.Name, term.Importance, occurrences > 0, foundAs.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), where, occurrences,
            occurrences >= RepeatedFrom, evidence, advice);
    }

    /// <summary>
    /// Each place the text has a form of the term, as written there. The longest form is looked for first, and what it
    /// covers is set aside, so that "REST" inside "REST API" is not counted a second time.
    /// </summary>
    private static List<string> Find(AtsKeywordMap.Term term, string text)
    {
        var found = new List<string>();
        foreach (var form in term.Variants)
        {
            var matches = RoleMatcher.Occurrences(text, form, term.OwnCase.Contains(form));
            if (matches.Count == 0) continue;
            var chars = text.ToCharArray();
            foreach (var (index, length) in matches)
            {
                found.Add(text.Substring(index, length));
                Array.Fill(chars, ' ', index, length);
            }

            text = new string(chars);
        }

        return found;
    }

    /// <summary>For each paragraph, the heading it stands under.</summary>
    private static IReadOnlyList<string> SectionsOf(IReadOnlyList<(string Text, string? Style)> paragraphs)
    {
        var current = BeforeAnyHeading;
        var sections = new List<string>(paragraphs.Count);
        foreach (var (text, style) in paragraphs)
        {
            if (IsHeading(text, style)) current = text.Trim().TrimEnd(':').Trim();
            sections.Add(current);
        }

        return sections;
    }

    /// <summary>A heading style, or a short line that names a part of a resume ("Work experience", "SKILLS").</summary>
    public static bool IsHeading(string text, string? style)
    {
        var line = text.Trim();
        if (line.Length is 0 or > 40 || line.EndsWith('.')) return false;
        if (style is not null && (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) || style.Equals("Title", StringComparison.OrdinalIgnoreCase))) return true;
        return line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4 && KnownSections.Any(section => CountryResumeAdvisor.IsHeadingFor(line, section));
    }

    private static IReadOnlyList<AtsCheck> Checks(Input input, IReadOnlyList<AtsTerm> terms)
    {
        var texts = input.Paragraphs.Select(p => p.Text).ToList();
        var body = string.Join("\n", texts);
        var country = input.Country;
        var checks = new List<AtsCheck>();

        var expected = country.RequiredSections;
        var headingsRestOn = $"The sections a resume usually has{(country.Code == CountryProfiles.DefaultCode ? "" : $" {CountryProfiles.In(country)}")}: {string.Join(", ", expected)}.";
        var missing = expected.Where(section => !texts.Any(text => CountryResumeAdvisor.IsHeadingFor(text, section))).ToList();
        checks.Add(missing.Count == 0
            ? new AtsCheck("headings", "Section headings", AtsCheck.Ok, "Each of these sections has a heading.", headingsRestOn)
            : new AtsCheck("headings", "Section headings", AtsCheck.Warn, $"No heading found for: {string.Join(", ", missing)}. Plain headings help a reader, and a program, find each part.", headingsRestOn));

        const string datesRestOn = "Dates of a month and a year in the text: “March 2021”, “03/2021”, “03.2021” or “2021-03”.";
        var formats = DateFormats(body);
        var usual = country.DateFormat == "MM/yyyy" ? "MM/yyyy" : "month name and year";
        checks.Add(formats.Count switch
        {
            0 => new AtsCheck("dates", "Dates", AtsCheck.Info, "No dates of a month and a year found.", datesRestOn),
            1 => new AtsCheck("dates", "Dates", AtsCheck.Ok,
                $"Dates are written one way ({formats[0]}).{(formats[0] == usual || country.Code == CountryProfiles.DefaultCode ? "" : $" {Capitalised(CountryProfiles.In(country))} {usual} is usual; either reads well.")}", datesRestOn),
            _ => new AtsCheck("dates", "Dates", AtsCheck.Warn, $"Dates are written {formats.Count} ways ({string.Join(", ", formats)}). One way throughout is easier to read.", datesRestOn)
        });

        var headerFooter = input.Layout?.HeaderFooterText ?? "";
        checks.Add(Contact("email", "E-mail address", "e-mail address", Email().IsMatch(body), Email().IsMatch(headerFooter)));
        checks.Add(Contact("phone", "Telephone number", "telephone number", HasPhone(body), HasPhone(headerFooter)));

        if (input.Layout is { } layout)
        {
            const string layoutRestOn = "The structure of the Word document: its tables, text boxes and sections.";
            checks.Add(layout.Tables == 0
                ? new AtsCheck("tables", "Tables", AtsCheck.Ok, "No tables.", layoutRestOn)
                : new AtsCheck("tables", "Tables", AtsCheck.Warn, $"{layout.Tables} table(s). Some programs that read resumes read the text of a table out of order.", layoutRestOn));
            checks.Add(layout.TextBoxes == 0
                ? new AtsCheck("textBoxes", "Text boxes", AtsCheck.Ok, "No text boxes.", layoutRestOn)
                : new AtsCheck("textBoxes", "Text boxes", AtsCheck.Warn, $"{layout.TextBoxes} text box(es). Some programs that read resumes skip their text or read it out of order.", layoutRestOn));
            checks.Add(layout.ColumnSections == 0
                ? new AtsCheck("columns", "Columns", AtsCheck.Ok, "The text runs in one column.", layoutRestOn)
                : new AtsCheck("columns", "Columns", AtsCheck.Warn, $"{layout.ColumnSections} section(s) set in columns. Some programs read across columns instead of down each one.", layoutRestOn));
        }
        else
        {
            checks.Add(new AtsCheck("layout", "Tables, text boxes and columns", AtsCheck.Info, "Not checked: the layout is read for Word documents only.", "The structure of a Word document."));
        }

        checks.Add(FileType(input.FileName));

        var repeated = terms.Where(term => term.Repeated).ToList();
        if (repeated.Count > 0)
        {
            checks.Add(new AtsCheck("repetition", "Repeated terms", AtsCheck.Info,
                $"{string.Join(", ", repeated.Select(term => $"“{term.Term}” stands {term.Occurrences} times"))}. A term counts once in this estimate, however often it stands.",
                $"How often each term of the posting stands in the resume; flagged from {RepeatedFrom} times."));
        }

        return checks;
    }

    private static string Capitalised(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static AtsCheck Contact(string key, string label, string what, bool inText, bool inHeaderOrFooter)
    {
        const string restsOn = "The text of the resume, and of its page headers and footers.";
        if (inText) return new AtsCheck(key, label, AtsCheck.Ok, "In the text.", restsOn);
        return inHeaderOrFooter
            ? new AtsCheck(key, label, AtsCheck.Warn, "Only in a page header or footer. Some programs that read resumes leave those out, so the text is the safer place.", restsOn)
            : new AtsCheck(key, label, AtsCheck.Warn, $"No {what} found.", restsOn);
    }

    private static AtsCheck FileType(string fileName)
    {
        const string restsOn = "The extension of the resume file.";
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension switch
        {
            ".docx" => new AtsCheck("fileType", "File type", AtsCheck.Ok, "A Word document (.docx), a format employers commonly accept. Check what the employer asks for.", restsOn),
            ".pdf" => new AtsCheck("fileType", "File type", AtsCheck.Info, "A PDF, commonly accepted when its text can be selected; some employers ask for a Word document. Check what the employer asks for.", restsOn),
            _ => new AtsCheck("fileType", "File type", AtsCheck.Warn, $"A “{extension}” file. Employers most often ask for a Word document or a PDF.", restsOn)
        };
    }

    private static IReadOnlyList<string> DateFormats(string text)
    {
        var formats = new List<string>();
        if (MonthNameYear().IsMatch(text)) formats.Add("month name and year");
        if (SlashMonthYear().IsMatch(text)) formats.Add("MM/yyyy");
        if (DotMonthYear().IsMatch(text)) formats.Add("MM.yyyy");
        if (YearDashMonth().IsMatch(text)) formats.Add("yyyy-MM");
        return formats;
    }

    // Nine to fifteen digits, with spaces, dots, dashes and brackets between them: "+49 151 2345 6789", "(555) 123-4567".
    private static bool HasPhone(string text) =>
        Phone().Matches(text).Any(match => match.Value.Count(char.IsDigit) is >= 9 and <= 15);

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.None, 1000)]
    private static partial Regex Email();

    [GeneratedRegex(@"(?<![\w/.])\+?\(?\d[\d ().\-]{7,}\d(?![\w/])", RegexOptions.None, 1000)]
    private static partial Regex Phone();

    [GeneratedRegex(@"\b(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]{0,6}\.?\s(?:19|20)\d{2}\b", RegexOptions.None, 1000)]
    private static partial Regex MonthNameYear();

    [GeneratedRegex(@"\b(?:0?[1-9]|1[0-2])/(?:19|20)\d{2}\b", RegexOptions.None, 1000)]
    private static partial Regex SlashMonthYear();

    [GeneratedRegex(@"\b(?:0?[1-9]|1[0-2])\.(?:19|20)\d{2}\b", RegexOptions.None, 1000)]
    private static partial Regex DotMonthYear();

    [GeneratedRegex(@"\b(?:19|20)\d{2}-(?:0[1-9]|1[0-2])\b", RegexOptions.None, 1000)]
    private static partial Regex YearDashMonth();
}
