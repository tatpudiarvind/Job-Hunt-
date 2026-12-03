using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// The text of a posting that a source gives as HTML, with its lines kept: a paragraph, a heading and a list item
/// each stand on a line of their own, and a list item begins with "- ". A posting often says by its form what it
/// means ("Benefits" above a list of items), and a text that was run together into one line has lost that.
/// <para>
/// The text is read in one pass for each kind of markup, whatever it holds: no tag is looked for further than the
/// next angle bracket, and what a page hides is cut out by searching for its end once.
/// </para>
/// </summary>
public static partial class PostingText
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const int TimeoutMs = 2_000;

    /// <summary>The text as a reader of the page would see it, line by line. Never markup, and never null.</summary>
    public static string FromHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var text = html;
        try
        {
            // Some sources give the markup escaped ("&lt;p&gt;"). Unescaped once, it is markup like any other.
            if (!text.Contains('<') && EscapedTag().IsMatch(text)) text = WebUtility.HtmlDecode(text);
            text = WithoutHidden(text);
            text = ListItem().Replace(text, "\n- ");
            text = Block().Replace(text, "\n");
            text = Tag().Replace(text, " ");
        }
        catch (RegexMatchTimeoutException)
        {
            // Not expected of these rules. A text that cannot be read is no posting.
            return string.Empty;
        }

        text = WebUtility.HtmlDecode(text);

        var lines = new StringBuilder(text.Length);
        var itemOpen = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = Tidy(raw);
            if (line.Length == 0) continue;
            // "<li><p>Visa sponsorship</p></li>": the mark of the item stands alone, and the item follows on the next line.
            if (line == "-")
            {
                itemOpen = true;
                continue;
            }

            if (itemOpen && !line.StartsWith("- ", StringComparison.Ordinal)) line = "- " + line;
            itemOpen = false;
            if (lines.Length > 0) lines.Append('\n');
            lines.Append(line);
        }

        return lines.ToString();
    }

    /// <summary>
    /// The markup without what a page carries and does not show: scripts, styles, templates and comments. One that
    /// is never closed hides everything after it, as it does in a browser.
    /// </summary>
    private static string WithoutHidden(string text)
    {
        StringBuilder? shown = null;
        var position = 0;
        while (position < text.Length)
        {
            var start = HiddenStart().Match(text, position);
            if (!start.Success) break;
            shown ??= new StringBuilder(text.Length);
            shown.Append(text, position, start.Index - position).Append(' ');
            var comment = start.Groups["name"].Length == 0;
            var end = text.IndexOf(comment ? "-->" : $"</{start.Groups["name"].Value}", start.Index + start.Length, StringComparison.OrdinalIgnoreCase);
            if (end < 0)
            {
                position = text.Length;
                break;
            }

            var close = comment ? end + 2 : text.IndexOf('>', end);
            position = close < 0 ? text.Length : close + 1;
        }

        return shown is null ? text : shown.Append(text, position, text.Length - position).ToString();
    }

    /// <summary>
    /// One line without what the markup left behind: no blank at its ends, one between words, none before a comma or
    /// inside a bracket, and no character that has no width.
    /// </summary>
    private static string Tidy(string line)
    {
        var builder = new StringBuilder(line.Length);
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            // Zero-width blanks and soft hyphens are not part of a word.
            if (char.GetUnicodeCategory(ch) == UnicodeCategory.Format) continue;
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                // No blank after an opening bracket: "(<b>required</b>)".
                if (builder.Length > 0 && builder[^1] is not (' ' or '(')) builder.Append(' ');
                continue;
            }

            // "<b>C#</b>, Azure" would otherwise read "C# , Azure". A full stop closes only at the end of a word:
            // ".NET" keeps the blank before it. The blank after a list mark stays.
            var closes = ch is ',' or ';' or ':' or '!' or '?' or ')' || (ch == '.' && (i + 1 == line.Length || char.IsWhiteSpace(line[i + 1])));
            if (closes && builder.Length > 1 && builder[^1] == ' ' && builder[^2] != '-') builder.Length--;
            builder.Append(ch);
        }

        return builder.ToString().Trim();
    }

    [GeneratedRegex(@"&lt;/?[a-z][a-z0-9]*\b", Options, TimeoutMs)]
    private static partial Regex EscapedTag();

    [GeneratedRegex(@"<(?<name>script|style|noscript|template)\b|<!--", Options, TimeoutMs)]
    private static partial Regex HiddenStart();

    // A tag ends at the next angle bracket, of either kind: none is looked for beyond it.
    [GeneratedRegex(@"<li\b[^<>]*>", Options, TimeoutMs)]
    private static partial Regex ListItem();

    // Elements that begin or end a line of their own.
    [GeneratedRegex(@"</?(?:p|div|br|ul|ol|li|h[1-6]|tr|table|thead|tbody|section|article|header|footer|blockquote|hr|dl|dt|dd|pre|figure|figcaption)\b[^<>]*>", Options, TimeoutMs)]
    private static partial Regex Block();

    // A tag begins with a letter, a slash or an exclamation mark. "a < b" is text.
    [GeneratedRegex(@"</?[a-z][^<>]*>|<![^<>]*>", Options, TimeoutMs)]
    private static partial Regex Tag();
}