using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>The place in a resume that supports a statement. It is always one line of the resume.</summary>
/// <param name="Paragraph">Paragraph the line stands in.</param>
/// <param name="Section">Heading the line stands under.</param>
/// <param name="Excerpt">The line.</param>
/// <param name="Text">
/// The only wording that may be stored as the fact, always the resume's own: a name as the resume spells it, or for a
/// sentence the whole line it stands in.
/// </param>
/// <param name="Written">The statement as the resume writes it, when it stands word for word in the line; otherwise null.</param>
public sealed record ResumeEvidence(int Paragraph, string? Section, string Excerpt, string Text, string? Written = null);

/// <summary>
/// Finds the text in a resume that supports a statement, for example one returned by a model. The statement itself is
/// never trusted and never stored: what comes back is a piece of the resume.
/// <list type="bullet">
/// <item>A name (a skill, a person, an employer) must stand word for word in one line, and comes back as written there.</item>
/// <item>
/// A sentence comes back as the whole line it stands in, never as a part of it: a part can say something else than
/// the line does ("visa sponsorship required" in "No visa sponsorship required"). If the sentence was reworded or put
/// together from up to three consecutive lines, those lines come back one by one, provided they say little more than
/// it does. Lines are never joined: joined text would be the reader's wording, not the resume's.
/// </item>
/// <item>A statement whose words are not in the resume has no evidence.</item>
/// </list>
/// </summary>
public static partial class ResumeEvidenceLocator
{
    /// <summary>Share of a statement's words that must stand together in the resume.</summary>
    public const double MinimumStatementCoverage = 0.75;

    /// <summary>Share of the resume lines' words that a reworded statement must account for.</summary>
    public const double MinimumEvidenceCoverage = 0.6;

    private const int MaxLinesPerStatement = 3;

    private static readonly HashSet<string> MinorWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "as", "at", "by", "for", "from", "in", "of", "on", "or", "the", "to", "with"
    };

    /// <summary>
    /// A name is either written in the resume or it is not: it must stand as whole words in a single line. Words that
    /// only meet across a line break ("Azure" at the end of one line, "DevOps" at the start of the next) are not it.
    /// A line that rules something out is not evidence for a name either ("Java" in "No Java experience"), unless
    /// <paramref name="includeLinesThatRuleSomethingOut"/> asks for such lines, which is only for telling the user
    /// why a name was left out.
    /// </summary>
    public static ResumeEvidence? LocateName(string name, IReadOnlyList<ResumeLine> lines, string? preferredSectionKey = null, bool includeLinesThatRuleSomethingOut = false)
    {
        var best = Best(Candidates(name, lines, preferredSectionKey, maxLines: 1)
            .Where(c => c.Written is not null)
            .Where(c => includeLinesThatRuleSomethingOut || !ResumeTextExtractor.IsRuledOut(lines[c.Start])));
        if (best is null) return null;

        var line = lines[best.Start];
        return new ResumeEvidence(line.Paragraph, line.SectionTitle, line.Text, best.Written!, best.Written);
    }

    /// <summary>
    /// The line a sentence stands in, or the two or three consecutive lines it was put together from, each on its
    /// own. Empty when the resume does not say it. A line that stands under one such as "Not open to:" is never
    /// evidence: taken as it is, it would say the opposite.
    /// </summary>
    public static IReadOnlyList<ResumeEvidence> LocateStatement(string statement, IReadOnlyList<ResumeLine> lines, string? preferredSectionKey = null)
    {
        var best = Best(Candidates(statement, lines, preferredSectionKey, MaxLinesPerStatement)
            .Where(c => c.Written is not null || c.AccountedFor >= MinimumEvidenceCoverage)
            .Where(c => Enumerable.Range(c.Start, c.Length).All(index => lines[index].SectionKey != ResumeTextExtractor.RuledOutSection)));
        if (best is null) return [];

        // Of several lines, only those the statement takes words from are its evidence.
        var words = SignificantWords(statement);
        return Enumerable.Range(best.Start, best.Length)
            .Select(index => lines[index])
            .Where(line => best.Length == 1 || Words(line.Text).Any(words.Contains))
            .Select(line => new ResumeEvidence(line.Paragraph, line.SectionTitle, line.Text, line.Text, best.Written))
            .ToList();
    }

    /// <summary>
    /// True when the resume still contains the text word for word, in one line or running over consecutive lines.
    /// Used only to tell the user which earlier facts a new resume no longer contains; nothing is stored from it.
    /// </summary>
    public static bool IsWritten(string text, IReadOnlyList<ResumeLine> lines)
    {
        if (SignificantWords(text).Count == 0) return false;

        // What the resume names only to rule it out, it does not say.
        var read = lines.Where(line => line.SectionKey != ResumeTextExtractor.RuledOutSection).ToList();
        for (var length = 1; length <= Math.Min(MaxLinesPerStatement, read.Count); length++)
        {
            for (var start = 0; start + length <= read.Count; start++)
            {
                var joined = string.Join(" ", Enumerable.Range(start, length).Select(index => read[index].Text));
                if (FindVerbatim(joined, text) is not null) return true;
            }
        }

        return false;
    }

    private static IEnumerable<Candidate> Candidates(string statement, IReadOnlyList<ResumeLine> lines, string? preferredSectionKey, int maxLines)
    {
        var words = SignificantWords(statement);
        if (words.Count == 0 || lines.Count == 0) yield break;

        var lineWords = lines.Select(line => Words(line.Text).ToHashSet(StringComparer.Ordinal)).ToList();

        for (var length = 1; length <= Math.Min(maxLines, lines.Count); length++)
        {
            for (var start = 0; start + length <= lines.Count; start++)
            {
                var span = Enumerable.Range(start, length).ToList();
                var found = words.Count(word => span.Any(index => lineWords[index].Contains(word)));
                var coverage = (double)found / words.Count;
                if (coverage < MinimumStatementCoverage) continue;

                // Word for word means within one line.
                var written = length == 1 ? FindVerbatim(lines[start].Text, statement) : null;
                var evidenceWords = span.SelectMany(index => lineWords[index]).Where(word => !MinorWords.Contains(word)).Distinct(StringComparer.Ordinal).ToList();
                var accountedFor = evidenceWords.Count == 0 ? 0 : (double)evidenceWords.Count(words.Contains) / evidenceWords.Count;

                yield return new Candidate(start, length, coverage, accountedFor, written,
                    preferredSectionKey is not null && lines[start].SectionKey == preferredSectionKey);
            }
        }
    }

    // Word for word beats reworded; then more of the statement, fewer lines, the expected section, the line that
    // says least beside the statement, the earliest place.
    private static Candidate? Best(IEnumerable<Candidate> candidates) => candidates
        .OrderByDescending(c => c.Written is not null)
        .ThenByDescending(c => c.Coverage)
        .ThenBy(c => c.Length)
        .ThenByDescending(c => c.Preferred)
        .ThenByDescending(c => c.AccountedFor)
        .ThenBy(c => c.Start)
        .FirstOrDefault();

    /// <summary>The statement as the text writes it (its own letter case), or null when it is not there as whole words.</summary>
    private static string? FindVerbatim(string text, string statement)
    {
        var parts = statement.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var pattern = $@"(?<![\p{{L}}\p{{N}}]){string.Join(@"\s+", parts.Select(Regex.Escape))}(?![\p{{L}}\p{{N}}+#])";
        var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Value : null;
    }

    private static List<string> SignificantWords(string text)
    {
        var all = Words(text).Distinct(StringComparer.Ordinal).ToList();
        var significant = all.Where(word => !MinorWords.Contains(word)).ToList();
        return significant.Count > 0 ? significant : all;
    }

    private static IEnumerable<string> Words(string text) =>
        WordRegex().Matches(text).Select(match => match.Value.ToLowerInvariant());

    // Keeps names such as C#, C++, .NET, ASP.NET and Node.js whole; everything else splits on punctuation.
    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}+#]*(?:[.'’][\p{L}\p{N}][\p{L}\p{N}+#]*)*|\.[\p{L}][\p{L}\p{N}+#]*")]
    private static partial Regex WordRegex();

    private sealed record Candidate(int Start, int Length, double Coverage, double AccountedFor, string? Written, bool Preferred);
}
