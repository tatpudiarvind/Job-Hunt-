using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Checks a drafted cover letter or email with <see cref="ClaimEvidence"/>, one sentence at a time. A sentence that
/// states what the evidence does not is left out, and named, so the user can add the fact and draft again. Only the
/// greeting ("Dear Hiring Team,") and the line of the sign-off ("Kind regards,") are not checked; the lines under the
/// sign-off are, because a title or contact details there would be claims as well.
/// </summary>
public static partial class LetterEvidence
{
    /// <param name="Body">The letter without the sentences that were left out.</param>
    /// <param name="LeftOut">The sentences that were left out, as the draft wrote them.</param>
    /// <param name="SentencesKept">How many checked sentences are left: none means there is no letter.</param>
    public sealed record Checked(string Body, IReadOnlyList<string> LeftOut, int SentencesKept);

    /// <param name="body">The drafted letter.</param>
    /// <param name="evidence">The verified facts it was written from, the candidate's name and the profile's current role.</param>
    /// <param name="vocabulary">Technology names (<see cref="ClaimEvidence.Vocabulary"/>).</param>
    /// <param name="jobTitle">The role applied for, which the letter may name as the role applied for.</param>
    /// <param name="employer">The employer of that role, which the letter may name beside it or as the one to join ("join Contoso").</param>
    public static Checked Check(string body, IEnumerable<string?> evidence, IEnumerable<string> vocabulary, string? jobTitle, string? employer)
    {
        var support = evidence.ToList();
        var terms = vocabulary.ToList();
        string[] roles = string.IsNullOrWhiteSpace(jobTitle) ? [] : [jobTitle];
        string[] employers = string.IsNullOrWhiteSpace(employer) ? [] : [employer];
        bool Supported(string text) => ClaimEvidence.Find(text, support, terms, roles, employers).None;

        var lines = LineBreaks().Replace(body ?? "", "\n").Split('\n');
        var first = Array.FindIndex(lines, line => line.Trim().Length > 0);
        var greeting = first >= 0 && IsGreeting(lines[first], jobTitle, employer) ? first : -1;
        var signOff = Array.FindIndex(lines, greeting + 1, line => SignOff().IsMatch(line.Trim()));

        var kept = new List<string>();
        var leftOut = new List<string>();
        var sentencesKept = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (index == greeting || index == signOff || line.Trim().Length == 0)
            {
                kept.Add(line);
                continue;
            }

            if (signOff >= 0 && index > signOff)
            {
                // A line of the signature is checked as a whole: a name, a title, an address.
                if (Supported(line)) kept.Add(line);
                else leftOut.Add(line.Trim());
                continue;
            }

            var keep = new List<string>();
            foreach (var sentence in SentenceBreak().Split(line.Trim()).Where(sentence => sentence.Length > 0))
            {
                if (Supported(sentence))
                {
                    keep.Add(sentence);
                    sentencesKept++;
                }
                else
                {
                    leftOut.Add(sentence);
                }
            }

            if (keep.Count > 0) kept.Add(string.Join(" ", keep));
        }

        var text = BlankLines().Replace(string.Join("\n", kept), "\n\n").Trim();
        return new Checked(text, leftOut, sentencesKept);
    }

    /// <summary>Whether a line is only a greeting. The job and its employer count as one word each: "Dear Hiring Team at Demo Software GmbH,".</summary>
    private static bool IsGreeting(string line, string? jobTitle, string? employer)
    {
        var text = line.Trim();
        foreach (var name in new[] { employer, jobTitle }.Where(name => !string.IsNullOrWhiteSpace(name)).OrderByDescending(name => name!.Length))
            text = text.Replace(name!.Trim(), "Name", StringComparison.OrdinalIgnoreCase);
        return Greeting().IsMatch(text);
    }

    [GeneratedRegex("\r\n|[\r\u0085\u2028\u2029]", RegexOptions.None, 1000)]
    private static partial Regex LineBreaks();

    // A line that is only a greeting: "Dear Hiring Team,", "Hello Jane,", "Dear Ms. Smith,", "To whom it may concern:". After
    // the greeting word come at most a title and five words without a digit, and nothing after the closing mark, so that
    // "Hi Jane, Senior Engineer here with 12 years at Google!" is checked like any other line.
    [GeneratedRegex(@"^(?:dear|hello|hi|hey|good (?:morning|afternoon|evening)|greetings|to whom it may concern)\b(?:\s+(?:mr|mrs|ms|mx|dr|prof)\.)?(?:\s+[^\s\d.!?,:;]+){0,5}\s*[,:!]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Greeting();

    // A line that is only the words of a sign-off.
    [GeneratedRegex(@"^(kind regards|best regards|warm regards|warmest regards|regards|best wishes|all the best|best|sincerely|yours sincerely|yours faithfully|yours truly|respectfully|thank you|thanks|many thanks|thanks again|cheers)[,.!]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SignOff();

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[\p{Lu}\p{N}""“(])", RegexOptions.None, 1000)]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"\n{3,}", RegexOptions.None, 1000)]
    private static partial Regex BlankLines();
}
