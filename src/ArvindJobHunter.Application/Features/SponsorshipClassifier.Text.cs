using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>How the text of a posting is taken apart: lines, list items with their headings, sentences, and parts of long runs.</summary>
public static partial class SponsorshipClassifier
{
    private const int MaxRawLength = 400_000;
    private const int MaxTextLength = 200_000;
    private const int MaxSentenceLength = 1_000;
    // How far a rule looks from the words it found: for a word that asks or doubts before them, and for what takes
    // them back after them. The same in a sentence and in a part of a long run, so that both are read alike.
    private const int Reach = 200;
    // A run longer than a sentence may be is not cut at fixed places. Each word that could matter is read with what
    // stands around it: the same stretch before and after, wherever the run begins. What is found in such a part
    // counts when it lies around that word, where a statement has its Reach on both sides: a statement may begin up
    // to CoreBefore characters before the word, and its last word stand up to StatementTail characters after the
    // word of its own that could matter. A part begins and ends between words, which may take WindowEdge from it.
    private const int CoreBefore = 160;
    private const int CoreAfter = 120;
    private const int StatementTail = 100;
    private const int WindowEdge = 40;
    private const int WindowBefore = CoreBefore + Reach + WindowEdge;
    private const int WindowAfter = CoreAfter + StatementTail + Reach + WindowEdge;
    // No rule needs more than a fraction of this. It is a bound for a text that no rule was written for.
    private const int TimeoutMs = 2_000;

    /// <summary>
    /// A part of a long run: whether the run goes on before and after it, and where in it the word stands that it was
    /// cut out for.
    /// </summary>
    private readonly record struct Part(string Text, bool CutBefore = false, bool CutAfter = false, int CoreStart = 0, int CoreEnd = int.MaxValue);

    /// <summary>A line of the text: whether it began with a list mark, holds list marks inside, and is short.</summary>
    private sealed record Line(string Text, bool Bullet, bool Inline, bool Short);

    /// <summary>A sentence or a list item, with the heading of the list it stands in.</summary>
    private sealed record Unit(string Text, Heading? Heading);

    /// <summary>
    /// The title, then the description sentence by sentence and item by item, then the location, each of them already
    /// without its tags. Each piece is given the heading of the list it stands in, and what follows it when that is a
    /// bare value.
    /// </summary>
    private static IEnumerable<Segment> Segments(string title, string description, string location)
    {
        foreach (var heading in title.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            foreach (var part in Windows(heading)) yield return new Segment(part.Text, IsTitle: true, CutBefore: part.CutBefore, CutAfter: part.CutAfter, CoreStart: part.CoreStart, CoreEnd: part.CoreEnd);

        var units = Units(Lines(description));
        for (var i = 0; i < units.Count; i++)
        {
            // What follows may be the value of this line ("Visa sponsorship" / "No"). Two values one after the other
            // ("Yes" / "No") are the choices of a form, and neither of them is an answer.
            // Only a line that speaks of the matter is read at all, so only for such a line is the next one looked at.
            var next = i + 1 < units.Count && Topical(units[i].Text) && IsValue(units[i + 1].Text) && !(i + 2 < units.Count && IsValue(units[i + 2].Text)) ? units[i + 1].Text : null;
            foreach (var window in Windows(units[i].Text))
                yield return new Segment(window.Text, Heading: units[i].Heading, Next: next, CutBefore: window.CutBefore, CutAfter: window.CutAfter, CoreStart: window.CoreStart, CoreEnd: window.CoreEnd);
        }

        foreach (var place in location.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            foreach (var part in Windows(place)) yield return new Segment(part.Text, CutBefore: part.CutBefore, CutAfter: part.CutAfter, CoreStart: part.CoreStart, CoreEnd: part.CoreEnd);
    }

    private static bool IsValue(string text)
    {
        var value = AnswerMark().Replace(text, "");
        return NegativeValue().IsMatch(value) || PositiveValue().IsMatch(value) || PossibleValue().IsMatch(value) || UnknownValue().IsMatch(value);
    }

    /// <summary>
    /// The sentences and list items of the lines, each with the heading that introduces it. A heading holds for the
    /// line right after it and for the list that line begins: the items that follow when it is an item, and otherwise
    /// the short lines that follow. It does not hold for the next list.
    /// </summary>
    private static List<Unit> Units(List<Line> lines)
    {
        var units = new List<Unit>();
        Heading? current = null;
        var headingAt = -1;
        var items = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var next = i + 1 < lines.Count ? lines[i + 1] : null;
            if (current is not null)
            {
                if (i == headingAt + 1) items = line.Bullet;
                else if (items ? !line.Bullet : !line.Short) current = null;
            }

            var parts = SentenceEnd().Split(line.Text).Select(part => part.Trim().TrimStart('-', '–', '—', '*', '•', ' ')).Where(part => part.Length > 0).ToList();
            var heading = current;
            for (var p = 0; p < parts.Count; p++)
            {
                units.Add(new Unit(parts[p], p == 0 ? current : heading));
                // "We do not offer: • Remote work • Visa sponsorship": what stands before the first mark introduces the
                // rest of the line. Under a heading that says what is not offered, it is one of the things not offered.
                if (p == 0 && line.Inline && !line.Bullet && parts.Count > 1 && current is not { Kind: HeadingKind.Refusing } && (parts[0].EndsWith(':') || KindOf(parts[0]) != HeadingKind.Neutral))
                    heading = new Heading(parts[0], KindOf(parts[0]));
            }

            if (parts.Count > 0 && next is not null && Introduces(line, parts[^1], next))
            {
                current = new Heading(parts[^1], KindOf(parts[^1]));
                headingAt = i;
            }
        }

        return units;
    }

    /// <summary>
    /// Whether a line introduces what follows it: it ends in a colon, it says by its form that something is not
    /// offered ("What we don't offer", "We cannot offer the following."), it says what is offered ("Benefits", "What's
    /// in it for you?", and "We offer a great package." right before a list), or it stands without a full stop right
    /// before a list. A question or a sentence that says neither introduces nothing, and neither does a list item
    /// that is no heading.
    /// </summary>
    private static bool Introduces(Line line, string last, Line next)
    {
        if (WordCount(last) == 0) return false;
        if (last.EndsWith(':')) return true;
        var kind = KindOf(last);
        if (kind == HeadingKind.Refusing) return true;
        if (line.Bullet) return false;
        var offers = kind is HeadingKind.Offering or HeadingKind.Qualified;
        // A question that names what is offered is a heading. A sentence that does so is one for the list right after it.
        if (last[^1] == '?') return offers;
        if (last[^1] is '.' or '!') return next.Bullet && offers;
        // "Responsibilities" stands over what the person hired does, whether or not those lines are list items.
        return next.Bullet || offers || kind == HeadingKind.Duties;
    }

    private static List<Line> Lines(string text)
    {
        var raw = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<Line>(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            // A list mark on a line of its own belongs to the line after it ("<li><p>Visa sponsorship</p></li>").
            if (i + 1 < raw.Length && OnlyMark().IsMatch(raw[i])) { raw[i + 1] = $"• {raw[i + 1]}"; continue; }
            var mark = ListMark().Match(raw[i]);
            var body = mark.Success ? raw[i][mark.Length..] : raw[i];
            // A sentence broken over two lines is one sentence: the first part does not end, and the second begins in lower case.
            while (i + 1 < raw.Length && body.Length <= MaxSentenceLength && Unfinished().IsMatch(body) && Continuation().IsMatch(raw[i + 1]))
                body += " " + raw[++i];
            if (body.Length == 0) continue;
            var words = WordCount(body);
            lines.Add(new Line(body, mark.Success, InlineMark().IsMatch(body), words > 0 && words <= MaxItemWords));
        }

        return lines;
    }

    /// <summary>
    /// The text as it is when it is short enough. Of a longer run, the parts around the words that could matter: one
    /// part for each such word, unless it stands close behind the one before it and is read with that one. A run
    /// full of them gives at most one part for every CoreAfter characters. The beginning of the run is given in any
    /// case, because the run follows the sentence before it there.
    /// </summary>
    private static IEnumerable<Part> Windows(string text)
    {
        if (text.Length <= MaxSentenceLength)
        {
            if (text.Length > 0) yield return new Part(text);
            yield break;
        }

        var readUpTo = -1;
        var at = NextTopicWord(text, 0);
        if (at < 0 || at > WindowBefore)
        {
            var end = text.LastIndexOf(' ', Reach - 1, WindowEdge) is >= 0 and var blank ? blank : Reach;
            yield return new Part(text[..end], CutAfter: true, CoreEnd: end);
        }

        for (; at >= 0; at = NextTopicWord(text, at + 1))
        {
            if (at <= readUpTo) continue;
            var from = Math.Max(0, at - WindowBefore);
            var to = Math.Min(text.Length, at + WindowAfter);
            // A part begins and ends between words where a blank is near.
            if (from > 0 && text.IndexOf(' ', from, WindowEdge) is >= 0 and var first) from = first + 1;
            if (to < text.Length && text.LastIndexOf(' ', to - 1, WindowEdge) is >= 0 and var last) to = last;
            yield return new Part(text[from..to], from > 0, to < text.Length, Math.Max(0, at - CoreBefore - from), at + CoreAfter - from);
            readUpTo = at + CoreAfter;
        }
    }

    private static int NextTopicWord(string text, int start)
    {
        if (start >= text.Length) return -1;
        var found = text.AsSpan(start).IndexOfAny(TopicWords);
        return found < 0 ? -1 : start + found;
    }

    /// <summary>
    /// The text without tags, with every run of blanks as one blank and every line break as one line break. Done in
    /// one pass over the characters, so that the time does not grow faster than the text. A text longer than is read
    /// is cut, and <paramref name="cut"/> says so: what was not read must not be taken for silence.
    /// </summary>
    private static string Clean(string? text, out bool cut)
    {
        cut = false;
        if (string.IsNullOrWhiteSpace(text)) return "";
        if (text.Length > MaxRawLength)
        {
            text = text[..MaxRawLength];
            cut = true;
        }

        // Some sources give the tags themselves as entities ("&lt;li&gt;"), so what is left after the tags have been
        // taken out and the entities read is looked at once more.
        var plain = WebUtility.HtmlDecode(WithoutTags(text));
        if (plain.Contains('<') && Tag().IsMatch(plain)) plain = WebUtility.HtmlDecode(WithoutTags(plain));
        var builder = new StringBuilder(Math.Min(plain.Length, MaxTextLength));
        bool blank = false, lineBreak = false;
        foreach (var raw in plain)
        {
            // A blank that has no width, and the mark some files begin with, are no blanks to .NET.
            var ch = raw switch { '\u2019' or '\u2018' => '\'', '\u200B' or '\uFEFF' => ' ', _ => raw };
            if (ch is '\n' or '\r' or '\u2028' or '\u2029' or '\f' or '\v') { lineBreak = true; continue; }
            if (char.IsWhiteSpace(ch)) { blank = true; continue; }
            if (builder.Length >= MaxTextLength)
            {
                cut = true;
                break;
            }

            if (builder.Length > 0) builder.Append(lineBreak ? "\n" : blank ? " " : "");
            blank = lineBreak = false;
            builder.Append(ch);
        }

        return builder.ToString();
    }

    /// <summary>
    /// A tag that begins a list item begins a line with a list mark, one that ends a block ends a line, and any other
    /// stands inside a line. A picture is read by the words it carries for those who cannot see it, and stands as an
    /// object without words when it has none: in the cell beside a benefit, it may be a tick or a cross. What is
    /// struck out is marked as a box that is not ticked.
    /// </summary>
    private static string WithoutTags(string text)
    {
        if (text.Contains('<'))
        {
            text = Picture().Replace(text, static picture => AltText().Match(picture.Value) is { Success: true } alt && alt.Groups["words"].Value.Trim() is { Length: > 0 } words ? $" {words} " : $" {NoWords} ");
            text = StruckOut().Replace(text, $" {NotTicked} ");
        }

        return Tag().Replace(BlockTag().Replace(ItemTag().Replace(text, "\n• "), "\n"), " ");
    }

    // The character that stands for an object in a text, here for a picture without words.
    private const char NoWords = '\uFFFC';
    private const char NotTicked = '☐';

    [GeneratedRegex(@"<img\b[^>]{0,2000}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex Picture();

    [GeneratedRegex(@"\balt\s*=\s*(?:""(?<words>[^""<>]{0,100})""|'(?<words>[^'<>]{0,100})')", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex AltText();

    [GeneratedRegex(@"<(?:s|strike|del)\b[^>]{0,200}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex StruckOut();

    // "A: No.", "Answer - yes": what marks a line as an answer is not part of it.
    [GeneratedRegex(@"^\W*(?:a|ans|answer)\s*[:.)-]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex AnswerMark();

    [GeneratedRegex(@"^\W*(?:q|question|faq)\s*[:.)-]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex QuestionMark();

    [GeneratedRegex(@"<li\b[^>]{0,200}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex ItemTag();

    [GeneratedRegex(@"</?(?:p|br|li|ul|ol|div|h[1-6]|tr|td|th|table|section|article|header|footer|blockquote|dt|dd|dl)\b[^>]{0,200}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"</?[a-zA-Z][^>]{0,200}>", RegexOptions.None, TimeoutMs)]
    private static partial Regex Tag();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}.'#+/&-]*", RegexOptions.None, TimeoutMs)]
    private static partial Regex WordToken();

    // The mark that begins a list item. A tick or a cross is not one: it says something, and stays in the text.
    [GeneratedRegex(@"^(?:[-–—*•·●▪■◦‣▸►○]+|\d{1,2}[.)])\s+", RegexOptions.None, TimeoutMs)]
    private static partial Regex ListMark();

    [GeneratedRegex(@"^(?:[•·●▪■◦‣▸►○]+|[-–—*])$", RegexOptions.None, TimeoutMs)]
    private static partial Regex OnlyMark();

    [GeneratedRegex(@"[•·●▪■◦‣▸►]", RegexOptions.None, TimeoutMs)]
    private static partial Regex InlineMark();

    // A line of some length that does not end where a sentence or a heading ends.
    [GeneratedRegex(@"^(?=.{20})(?=(?:\S+\s+){3}).*[^.!?:;)\]]$", RegexOptions.None, TimeoutMs)]
    private static partial Regex Unfinished();

    [GeneratedRegex(@"^\p{Ll}", RegexOptions.None, TimeoutMs)]
    private static partial Regex Continuation();

    // Inside a line: a full stop, question mark or exclamation mark before a new sentence, a list mark, or a semicolon.
    // No sentence ends after a single letter with a full stop ("U.S. visa", "e.g. visas") or after one of the usual
    // abbreviations ("incl. visas"); "No." is an abbreviation only before a number ("No. 5"), and otherwise an answer.
    [GeneratedRegex(@"(?<=[.!?])(?<!\b\p{L}\.)(?<!\b(?i:etc|incl|approx|inc|ltd|co|corp|mr|ms|mrs|dr|st|vs)\.)(?<!\b(?i:no)\.(?=\s+\p{N}))\s+(?=[\p{Lu}\p{N}""'(\[])|\s*[•·●▪■◦‣▸►]\s*|;\s+", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex SentenceEnd();
}
