using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>One line of a resume and the section it stands under.</summary>
public sealed record ResumeLine(int Paragraph, string Text, string SectionKey, string? SectionTitle);

/// <summary>A piece of resume text proposed as a fact, with the line it was read from.</summary>
public sealed record ExtractedResumeItem(string FactType, string Text, int Paragraph, string? Section, string Excerpt);

/// <summary>A proposed profile field, with the line it was read from.</summary>
public sealed record ExtractedResumeField(string Text, int Paragraph, string? Section, string Excerpt);

public sealed record ExtractedResumeText(
    ExtractedResumeField? Name,
    ExtractedResumeField? CurrentRole,
    ExtractedResumeField? CurrentCompany,
    IReadOnlyList<ExtractedResumeItem> Items);

/// <summary>
/// Reads facts out of resume text with fixed rules and no model. Every item is a piece of the text and keeps the
/// line it came from. Certifications and preferences are read only from a section with that heading: a word that
/// merely appears somewhere in the resume ("remote", "Azure") is never turned into one.
/// </summary>
public static partial class ResumeTextExtractor
{
    public const string HeaderSection = "HEADER";
    public const string SkillsSection = "SKILLS";
    public const string ExperienceSection = "EXPERIENCE";
    public const string EducationSection = "EDUCATION";
    public const string CertificationsSection = "CERTIFICATIONS";
    public const string PreferencesSection = "PREFERENCES";
    public const string OtherSection = "OTHER";

    /// <summary>
    /// Lines that stand under a line such as "Not open to:". Nothing is read from them and they are evidence for
    /// nothing; they are kept only so that the user can be told why something was left out.
    /// </summary>
    public const string RuledOutSection = "RULED_OUT";

    // Without a section for it, a line is only guessed to be a job or a degree, so few of them are proposed.
    private const int MaxGuessedExperienceLines = 4;
    private const int MaxGuessedEducationLines = 3;

    // A heading is a short line; a longer one is content even if it reads like a heading.
    private const int MaxHeadingLength = 40;

    // Keys are headings in the form HeadingKey gives them: upper case, letters only, without the word "and".
    private static readonly Dictionary<string, string> FactHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SKILLS"] = SkillsSection, ["TECHNICAL SKILLS"] = SkillsSection, ["CORE SKILLS"] = SkillsSection, ["KEY SKILLS"] = SkillsSection,
        ["PROFESSIONAL SKILLS"] = SkillsSection, ["IT SKILLS"] = SkillsSection, ["DIGITAL SKILLS"] = SkillsSection, ["SOFT SKILLS"] = SkillsSection,
        ["SKILL SET"] = SkillsSection, ["SKILLS SUMMARY"] = SkillsSection, ["TECHNICAL EXPERTISE"] = SkillsSection, ["CORE COMPETENCIES"] = SkillsSection,
        ["KEY COMPETENCIES"] = SkillsSection, ["TECHNOLOGIES"] = SkillsSection, ["TOOLS TECHNOLOGIES"] = SkillsSection, ["SKILLS TOOLS"] = SkillsSection,
        ["EXPERIENCE"] = ExperienceSection, ["WORK EXPERIENCE"] = ExperienceSection, ["PROFESSIONAL EXPERIENCE"] = ExperienceSection, ["EMPLOYMENT HISTORY"] = ExperienceSection,
        ["WORK HISTORY"] = ExperienceSection, ["CAREER HISTORY"] = ExperienceSection, ["EMPLOYMENT"] = ExperienceSection, ["RELEVANT EXPERIENCE"] = ExperienceSection,
        ["PROFESSIONAL BACKGROUND"] = ExperienceSection,
        ["EDUCATION"] = EducationSection, ["ACADEMIC BACKGROUND"] = EducationSection, ["EDUCATIONAL BACKGROUND"] = EducationSection,
        ["ACADEMIC QUALIFICATIONS"] = EducationSection, ["EDUCATIONAL QUALIFICATIONS"] = EducationSection, ["EDUCATION TRAINING"] = EducationSection,
        ["CERTIFICATIONS"] = CertificationsSection, ["CERTIFICATION"] = CertificationsSection, ["CERTIFICATES"] = CertificationsSection,
        ["LICENSES"] = CertificationsSection, ["LICENCES"] = CertificationsSection,
        ["PROFESSIONAL CERTIFICATIONS"] = CertificationsSection, ["LICENSES CERTIFICATIONS"] = CertificationsSection, ["CERTIFICATIONS LICENSES"] = CertificationsSection,
        ["LICENCES CERTIFICATIONS"] = CertificationsSection, ["CERTIFICATIONS LICENCES"] = CertificationsSection,
        ["TRAINING CERTIFICATIONS"] = CertificationsSection, ["CERTIFICATIONS TRAINING"] = CertificationsSection,
        ["COURSES CERTIFICATIONS"] = CertificationsSection, ["CERTIFICATIONS COURSES"] = CertificationsSection,
        ["PREFERENCES"] = PreferencesSection, ["JOB PREFERENCES"] = PreferencesSection, ["WORK PREFERENCES"] = PreferencesSection,
        ["CAREER PREFERENCES"] = PreferencesSection, ["WORK AUTHORIZATION"] = PreferencesSection, ["WORK AUTHORISATION"] = PreferencesSection
    };

    // Headings that end the section above them. Their own content is not read as facts.
    private static readonly HashSet<string> OtherHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        "SUMMARY", "PROFESSIONAL SUMMARY", "CAREER SUMMARY", "EXECUTIVE SUMMARY", "PROFILE", "PROFESSIONAL PROFILE", "PERSONAL PROFILE",
        "OBJECTIVE", "CAREER OBJECTIVE", "ABOUT ME", "PROJECTS", "KEY PROJECTS", "ACADEMIC PROJECTS", "PERSONAL PROJECTS",
        "LANGUAGES", "LANGUAGES KNOWN", "LANGUAGE SKILLS", "PERSONAL SKILLS", "COMMUNICATION SKILLS",
        "AWARDS", "HONOURS", "HONORS", "HONOURS AWARDS", "HONORS AWARDS", "AWARDS HONOURS", "AWARDS HONORS",
        "ACHIEVEMENTS", "KEY ACHIEVEMENTS", "ACCOMPLISHMENTS", "KEY ACCOMPLISHMENTS", "HIGHLIGHTS", "CAREER HIGHLIGHTS",
        "PUBLICATIONS", "PATENTS", "TRAINING", "COURSES", "INTERESTS", "HOBBIES",
        "HOBBIES INTERESTS", "INTERESTS HOBBIES", "ACTIVITIES", "EXTRACURRICULAR ACTIVITIES", "REFERENCES", "REFEREES", "CONTACT",
        "CONTACT DETAILS", "CONTACT INFORMATION", "PERSONAL DETAILS", "PERSONAL INFORMATION", "PERSONAL DATA", "ADDITIONAL INFORMATION",
        "OTHER INFORMATION", "STRENGTHS", "DECLARATION", "VOLUNTEERING", "VOLUNTEER EXPERIENCE", "VOLUNTEER WORK"
    };

    // Under an Experience heading these are labels inside a job, with or without a colon.
    private static readonly HashSet<string> JobLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "RESPONSIBILITIES", "KEY RESPONSIBILITIES", "ROLES RESPONSIBILITIES", "DUTIES"
    };

    // These can also be sections of their own, so under Experience they are labels only when written as one: "Projects:".
    private static readonly HashSet<string> JobLabelsWrittenWithAColon = new(StringComparer.OrdinalIgnoreCase)
    {
        "ACHIEVEMENTS", "KEY ACHIEVEMENTS", "ACCOMPLISHMENTS", "KEY ACCOMPLISHMENTS", "PROJECTS", "KEY PROJECTS", "HIGHLIGHTS"
    };

    private static readonly string[] KnownSkills =
    [
        "C#", ".NET", "ASP.NET Core", "Azure", "AWS", "SQL", "SQL Server", "PostgreSQL", "Docker", "Kubernetes", "Microservices",
        "REST", "gRPC", "Entity Framework", "Angular", "React", "TypeScript", "JavaScript", "Python", "Java", "Redis", "Kafka",
        "RabbitMQ", "CI/CD", "Git", "DevOps", "Terraform", "Blazor", "WPF", "OpenAI", "LLM", "LLMs", "RAG"
    ];

    private static readonly char[] ItemSeparators = [',', ';', '|', '•', '·'];

    // Whitespace and list bullets around a line. Whitespace is one space by the time they are trimmed.
    private static readonly char[] LineEdges = [' ', '-', '•', '|', '·'];

    /// <summary>
    /// Splits paragraphs into content lines and assigns each to the section whose heading stands above it. A line
    /// break inside a paragraph starts a new line, which keeps the paragraph's number. Headings and lines that only
    /// announce what follows are not content. What a line such as "Not open to:" announces is filed under
    /// <see cref="RuledOutSection"/>, which nothing is read from.
    /// </summary>
    public static IReadOnlyList<ResumeLine> ReadLines(IEnumerable<(int Paragraph, string Text)> paragraphs)
    {
        var texts = paragraphs
            .SelectMany(p => LineBreakRegex().Split(p.Text ?? string.Empty).Select(part => (p.Paragraph, Text: Clean(part))))
            .Where(line => line.Text.Length > 0)
            .ToList();

        // Where a resume marks its sections with headings on their own line, "Skills: C#, Azure" inside a section is
        // a label for that one line (many resumes list the skills used in each job that way). Only a resume without
        // such headings uses the "Heading: content" form to start a section.
        var headingsOnOwnLine = texts.Any(line => TryReadHeading(line.Text, out var key, out _) && key != OtherSection);

        var lines = new List<ResumeLine>();
        var sectionKey = HeaderSection;
        string? sectionTitle = null;

        // Set by a line such as "Not open to:". Where the things it rules out end cannot be told, so nothing is read
        // until the next heading or the next line that announces something: those lines go under a section of their
        // own that no rule reads.
        var ruledOut = false;

        foreach (var (paragraph, text) in texts)
        {
            if (IsLabelWithinAJob(sectionKey, text))
            {
                ruledOut = false;
            }
            else if (TryReadHeading(text, out var key, out var title))
            {
                sectionKey = key;
                sectionTitle = title;
                ruledOut = false;
            }
            else if (TryReadLabelledLine(text, out key, out title, out var rest) && (key != OtherSection || !headingsOnOwnLine))
            {
                if (!headingsOnOwnLine)
                {
                    sectionKey = key;
                    sectionTitle = title;
                }

                ruledOut = false;
                if (rest.Length > 0) lines.Add(new ResumeLine(paragraph, rest, key, title));
            }
            else if (text.EndsWith(':') && RulesSomethingOut(text))
            {
                ruledOut = true;
            }
            else if (IsAnnouncement(text))
            {
                ruledOut = false;
            }
            else
            {
                lines.Add(new ResumeLine(paragraph, text, ruledOut ? RuledOutSection : sectionKey, sectionTitle));
            }
        }

        return lines;
    }

    public static IReadOnlyList<ResumeLine> ReadLines(IEnumerable<string> lines) =>
        ReadLines(lines.Select((text, index) => (index, text)));

    public static ExtractedResumeText Extract(IReadOnlyList<ResumeLine> lines)
    {
        // The name is looked for in the first three lines, and the role in the lines after it, before any heading.
        var header = lines.Where(l => l.SectionKey == HeaderSection).ToList();
        var nameAt = header.Take(3).ToList().FindIndex(l => LooksLikeNameOrTitle(l.Text, 80));
        var name = nameAt < 0 ? null : header[nameAt];
        var role = name is null ? null : header.Skip(nameAt + 1).FirstOrDefault(l => LooksLikeNameOrTitle(l.Text, 120));

        var items = new List<ExtractedResumeItem>();
        items.AddRange(Skills(lines));
        items.AddRange(SectionOrGuessed(lines, "EXPERIENCE", ExperienceSection, LooksLikeDatedJob, MaxGuessedExperienceLines));
        items.AddRange(SectionOrGuessed(lines, "EDUCATION", EducationSection, LooksLikeEducation, MaxGuessedEducationLines));
        items.AddRange(InSection(lines, CertificationsSection).Select(l => Item("CERTIFICATION", l.Text, l)));
        items.AddRange(InSection(lines, PreferencesSection).SelectMany(Preferences));

        return new ExtractedResumeText(
            name is null ? null : Field(name.Text, name),
            role is null ? null : Field(role.Text, role),
            CurrentCompany(lines),
            items.GroupBy(i => (i.FactType, Text: i.Text.ToUpperInvariant())).Select(g => g.First()).ToList());
    }

    /// <summary>The first LinkedIn address written in the resume, with the line it stands on.</summary>
    public static ExtractedResumeField? FindLinkedInUrl(IReadOnlyList<ResumeLine> lines)
    {
        foreach (var line in lines.Where(l => l.SectionKey != RuledOutSection))
        {
            var match = LinkedInUrlRegex().Match(line.Text);
            if (!match.Success) continue;
            var url = match.Value.TrimEnd('.', ';', ',', ')');
            if (url.Length > 0) return Field(url, line);
        }

        return null;
    }

    /// <summary>The phrase as the text writes it, or null when it is not there as whole words ("Java" is not in "JavaScript").</summary>
    private static string? FindPhrase(string text, string phrase)
    {
        var match = Regex.Match(text, $@"(?<![\p{{L}}\p{{N}}.]){Regex.Escape(phrase)}(?![\p{{L}}\p{{N}}+#])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Value : null;
    }

    /// <summary>
    /// A line as it is compared and stored: runs of whitespace become one space, and whitespace and list bullets are
    /// removed from both ends. Cleaning a cleaned line changes nothing.
    /// </summary>
    public static string Clean(string? value) =>
        value is null ? string.Empty : WhitespaceRegex().Replace(value, " ").Trim(LineEdges);

    /// <summary>
    /// True when the text rules something out: it says "no", "not", "without", "except" or the like. Such a line is
    /// never taken apart and is not evidence for a name, because a name or an item taken out of it can say the
    /// opposite of what the line says ("Java" in "No Java experience", "Paris" in "Anywhere except London, Paris").
    /// A word such as "no-code" or "non-profit" is a name of its own and does not count.
    /// </summary>
    public static bool RulesSomethingOut(string text) => RulingOutRegex().IsMatch(text);

    /// <summary>
    /// True when the line cannot support a name: it rules something out itself, or it stands under a line that does
    /// ("Rust, Go" under "No commercial experience yet:").
    /// </summary>
    public static bool IsRuledOut(ResumeLine line) => line.SectionKey == RuledOutSection || RulesSomethingOut(line.Text);

    /// <summary>
    /// The items of a line that is a plain list, such as "Remote, UK, Europe". Empty when the line has to be kept
    /// whole because a part of it can say something else than the line does: a sentence, a line with a label in
    /// front ("Unavailable: nights, weekends"), one that rules something out ("Not remote, hybrid"), or one with a
    /// part that is only a number.
    /// </summary>
    public static IReadOnlyList<string> ShortListItems(string line)
    {
        if (line.Contains(':') || RulesSomethingOut(line)) return [];
        var parts = SplitParts(line);
        return parts.Count > 1 && parts.All(part => HasLetter(part) && part.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 3) ? parts : [];
    }

    private static IEnumerable<ExtractedResumeItem> Skills(IReadOnlyList<ResumeLine> lines)
    {
        var section = lines.Where(l => l.SectionKey == SkillsSection).ToList();
        if (section.Count > 0)
        {
            // "Not yet used in production: Rust, Go" stays one item, so the user reads what the line says.
            return section.SelectMany(line => RulesSomethingOut(line.Text)
                ? [Item("SKILL", line.Text, line)]
                : SplitParts(WithoutLabel(line.Text)).Where(HasLetter).Select(skill => Item("SKILL", skill, line)));
        }

        // No skills section: a skill is proposed only where its name is written, in the resume's own spelling, and
        // the line is kept as the evidence. A line that rules something out is not evidence for a skill.
        var found = new List<ExtractedResumeItem>();
        foreach (var skill in KnownSkills)
        {
            foreach (var line in lines.Where(l => !IsRuledOut(l)))
            {
                var written = FindPhrase(line.Text, skill);
                if (written is null) continue;
                found.Add(Item("SKILL", written, line));
                break;
            }
        }

        return found;
    }

    /// <summary>
    /// Every line of the section with that heading. Only when the resume has no such section are a few lines that
    /// look like one proposed instead, and only from the part before the first heading: what stands under another
    /// heading (a summary, personal details) is not read as facts.
    /// </summary>
    private static IEnumerable<ExtractedResumeItem> SectionOrGuessed(
        IReadOnlyList<ResumeLine> lines, string factType, string sectionKey, Func<string, bool> looksLikeOne, int maxGuessed)
    {
        var section = InSection(lines, sectionKey).ToList();
        var source = section.Count > 0
            ? section
            : lines.Where(l => l.SectionKey == HeaderSection && looksLikeOne(l.Text)).Take(maxGuessed);
        return source.Select(l => Item(factType, l.Text, l));
    }

    private static IEnumerable<ExtractedResumeItem> Preferences(ResumeLine line)
    {
        // "Remote, UK, Europe" is a list; a sentence stays whole.
        var items = ShortListItems(line.Text);
        return items.Count > 0 ? items.Select(item => Item("PREFERENCE", item, line)) : [Item("PREFERENCE", line.Text, line)];
    }

    private static ExtractedResumeField? CurrentCompany(IReadOnlyList<ResumeLine> lines)
    {
        // Only a line whose dates say that the job goes on supports a current employer, and not one that rules
        // something out ("Not at Contoso since 2020").
        foreach (var line in InSection(lines, ExperienceSection))
        {
            if (!CurrentJobRegex().IsMatch(line.Text) || RulesSomethingOut(line.Text)) continue;
            var match = EmployerRegex().Match(line.Text);
            // "at Contoso 2021 - Present", "at Contoso since 2021": the name ends where the dates begin.
            var company = match.Success ? Clean(EmployerEndRegex().Split(match.Groups[1].Value, 2)[0]) : string.Empty;
            if (company.Length > 1) return Field(company, line);
        }

        return null;
    }

    // A line without a letter, such as a row of dashes or a bare year, says nothing by itself.
    private static IEnumerable<ResumeLine> InSection(IReadOnlyList<ResumeLine> lines, string sectionKey) =>
        lines.Where(l => l.SectionKey == sectionKey && HasLetter(l.Text));

    /// <summary>A heading on its own line, such as "Work Experience" or "SKILLS:".</summary>
    private static bool TryReadHeading(string text, out string key, out string title)
    {
        key = title = string.Empty;
        if (text.Length > MaxHeadingLength) return false;

        var whole = HeadingKey(text);
        // "Certifications (not completed)" is still a heading, but what stands under it is not read as facts.
        if (FactHeadings.TryGetValue(whole, out var factKey)) key = RulesSomethingOut(text) ? OtherSection : factKey;
        else if (OtherHeadings.Contains(whole)) key = OtherSection;
        else return false;

        title = HeadingTitle(text);
        return true;
    }

    /// <summary>A line that names what it holds, such as "Skills: C#, Azure": the heading and the content after it.</summary>
    private static bool TryReadLabelledLine(string text, out string key, out string title, out string rest)
    {
        key = title = rest = string.Empty;
        var colon = text.IndexOf(':');
        if (colon is <= 0 or > MaxHeadingLength) return false;

        // A label that rules something out ("Skills (not used professionally): Rust, Go") is part of what the line
        // says, so the line stays as it is.
        var label = text[..colon];
        if (RulesSomethingOut(label)) return false;

        var labelKey = HeadingKey(label);
        if (FactHeadings.TryGetValue(labelKey, out var factKey)) key = factKey;
        else if (OtherHeadings.Contains(labelKey)) key = OtherSection;
        else return false;

        title = HeadingTitle(label);
        rest = Clean(text[(colon + 1)..]);
        return true;
    }

    /// <summary>
    /// Under "Experience", "Responsibilities" and "Key achievements:" are labels inside a job: not facts, and not
    /// the end of the section. "Projects" or "Achievements" without a colon is a section of its own.
    /// </summary>
    private static bool IsLabelWithinAJob(string sectionKey, string text)
    {
        if (sectionKey != ExperienceSection || text.Length > MaxHeadingLength) return false;
        var key = HeadingKey(text);
        return JobLabels.Contains(key) || (text.EndsWith(':') && JobLabelsWrittenWithAColon.Contains(key));
    }

    /// <summary>
    /// A short line that only announces what follows, such as "Tools:" or "Key strengths:". It says nothing itself.
    /// A longer line that ends with a colon ("Engineer at Contoso, 2019 - Present:") is content.
    /// </summary>
    private static bool IsAnnouncement(string text) =>
        text.EndsWith(':')
        && text.Length <= MaxHeadingLength
        && text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 3
        && !text.Any(c => char.IsDigit(c) || c is ',' or ';' or '|');

    // "Work Experience (10 years)" is the heading "Work Experience": a short remark in brackets is not part of it.
    // Brackets that hold a list, as in "Technical Skills (C#, Azure, SQL)", are content.
    private static string HeadingKey(string text) =>
        WhitespaceRegex().Replace(AndRegex().Replace(NonLetterRegex().Replace(BracketedRemarkRegex().Replace(text, " "), " "), " "), " ").Trim().ToUpperInvariant();

    private static string HeadingTitle(string text) => Clean(text.TrimEnd(':', ' '));

    /// <summary>"Languages: C#, Java" inside a skills section: the part before the colon is a label, not a skill.</summary>
    private static string WithoutLabel(string line)
    {
        var colon = line.IndexOf(':');
        if (colon <= 0 || colon == line.Length - 1) return line;
        var label = line[..colon];
        var isLabel = label.IndexOfAny(ItemSeparators) < 0 && label.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4;
        return isLabel ? line[(colon + 1)..] : line;
    }

    /// <summary>
    /// The parts of a list written with commas, semicolons, bars or bullets. A comma inside brackets or between two
    /// digits does not separate anything: "Kubernetes (1,000+ nodes), Docker" has two parts.
    /// </summary>
    private static List<string> SplitParts(string line)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth = Math.Max(0, depth - 1);
            else if (depth == 0 && IsSeparator(line, i))
            {
                parts.Add(line[start..i]);
                start = i + 1;
            }
        }

        parts.Add(line[start..]);
        return parts.Select(Clean).Where(part => part.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsSeparator(string line, int index) => line[index] switch
    {
        ';' or '|' or '•' or '·' => true,
        ',' => !(index > 0 && index + 1 < line.Length && char.IsDigit(line[index - 1]) && char.IsDigit(line[index + 1])),
        _ => false
    };

    private static bool HasLetter(string text) => text.Any(char.IsLetter);

    private static bool LooksLikeNameOrTitle(string line, int maxLength) =>
        line.Length > 3 && line.Length < maxLength && !HasAddress(line) && !ThreeDigitsRegex().IsMatch(line);

    /// <summary>A line with an e-mail or web address is a contact line. It is never a name, a title or a job.</summary>
    private static bool HasAddress(string line) =>
        line.Contains('@')
        || line.Contains("http", StringComparison.OrdinalIgnoreCase)
        || line.Contains("www.", StringComparison.OrdinalIgnoreCase);

    // Used only where the resume has no section for it. A job is recognised by its dates, a degree by its name.
    private static bool LooksLikeDatedJob(string line) => !HasAddress(line) && YearOrPresentRegex().IsMatch(line);

    private static bool LooksLikeEducation(string line) => !HasAddress(line) && EducationRegex().IsMatch(line);

    private static ExtractedResumeItem Item(string factType, string text, ResumeLine line) =>
        new(factType, Clean(text), line.Paragraph, line.SectionTitle, line.Text);

    private static ExtractedResumeField Field(string text, ResumeLine line) =>
        new(Clean(text), line.Paragraph, line.SectionTitle, line.Text);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    // A line break inside a paragraph, as a document reader hands it over (Word's own break is a vertical tab).
    [GeneratedRegex(@"[\r\n\v\f\u0085\u2028\u2029]+")]
    private static partial Regex LineBreakRegex();

    [GeneratedRegex(@"[^\p{L} ]")]
    private static partial Regex NonLetterRegex();

    [GeneratedRegex(@"\([^(),;|]*\)|\[[^\[\],;|]*\]")]
    private static partial Regex BracketedRemarkRegex();

    [GeneratedRegex(@"\band\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AndRegex();

    // A hyphen after the word makes it part of a name ("no-code", "non-profit", "not-for-profit").
    [GeneratedRegex(@"\b(?:no|not|non|none|never|neither|nor|without|except|exclud(?:e|es|ed|ing)|avoid(?:s|ing)?|lack(?:s|ing)?|cannot|unable|unwilling|unavailable)\b(?!-)|\bother\s+than\b|n['’]t\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RulingOutRegex();

    [GeneratedRegex(@"\d{3,}")]
    private static partial Regex ThreeDigitsRegex();

    [GeneratedRegex(@"\b(20\d{2}|19\d{2}|present|current)\b", RegexOptions.IgnoreCase)]
    private static partial Regex YearOrPresentRegex();

    // "Bachelor of Science", "Master's degree", "BSc", "B.Tech", "University of Leeds"; not "Scrum Master" or "mastered".
    [GeneratedRegex(@"\bbachelor(?:['’]?s)?\b|\bmaster(?:['’]?s)?\s+(?:of|in|degree)\b|(?<![\p{L}\p{N}.])(?:b\.?tech|m\.?tech|b\.?sc|m\.?sc|mba|bba|mca|bca|ph\.?d)(?![\p{L}\p{N}])|\b(?:university|college)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EducationRegex();

    // "2021 - Present", "Jan 2021 to date", "since 2021": the dates themselves say that the job goes on. The word
    // "current" elsewhere in a line ("maintained the current billing platform") does not.
    [GeneratedRegex(@"\b(?:19|20)\d{2}\s*(?:[-–—]|to|till|until)\s*(?:present|current|now|today|date|ongoing)\b|\bsince\s+(?:\p{L}+\.?\s+)?(?:19|20)\d{2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CurrentJobRegex();

    // The employer's name after "at". It ends at a comma, a bar, a bracket, or a dash that stands between spaces:
    // "Hewlett-Packard" is one name.
    [GeneratedRegex(@"\bat\s+((?:(?!\s[-–—]\s)[^,|(])+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmployerRegex();

    [GeneratedRegex(@"\s+(?:from|since|until|till)\b|\s*\b(?:19|20)\d{2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EmployerEndRegex();

    [GeneratedRegex(@"https?://(?:[a-z]{2,3}\.)?(?:www\.)?(?:linkedin\.com|lnkd\.in)/[^\s)>,]+", RegexOptions.IgnoreCase)]
    private static partial Regex LinkedInUrlRegex();
}
