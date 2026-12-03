using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Text from a posting, a resume, an export or the user, made safe to stand between the markers of a prompt
/// ("### RESUME_TEXT" … "### END_RESUME_TEXT"). Every kind of line break becomes a plain one, and a run of three or
/// more "#" anywhere becomes two, so that the text can neither write a marker nor start a line that looks like one.
/// </summary>
public static partial class PromptText
{
    public static string Untrusted(string? text) => Hashes().Replace(LineBreaks().Replace(text ?? "", "\n"), "##");

    [GeneratedRegex(@"#{3,}", RegexOptions.None, 1000)]
    private static partial Regex Hashes();

    [GeneratedRegex("\r\n|[\r\u0085\u2028\u2029]", RegexOptions.None, 1000)]
    private static partial Regex LineBreaks();
}
