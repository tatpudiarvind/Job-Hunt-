using System.Text.RegularExpressions;
using ArvindJobHunter.Application.Abstractions;

namespace ArvindJobHunter.Application.Features;

/// <summary>How close a title is to a role the user looks for: the points it adds to a posting's rank, and the role or alias that was closest.</summary>
public readonly record struct RoleCloseness(int Points, string? Term, bool Full);

/// <summary>
/// The roles a search looks for, each name and each alias read once, to compare many titles with.
/// <para>
/// A title matches a role when it has every word that tells the role apart ("backend", ".net", "react"), and a word
/// for someone who builds software where the role has one: "engineer", "developer" and "programmer" are the same here.
/// Words for a level ("senior", "lead", "II") do not tell one role from another, what else the title says ("(m/f/d)",
/// the team, the place) is not looked at, and the usual spellings of one word are one word ("Full-Stack", "Full
/// Stack", "Fullstack"). Nothing else is derived: that a C# engineer is a .NET developer is something the user says
/// with an alias.
/// </para>
/// </summary>
public sealed class RoleSet
{
    private readonly List<(string Term, RoleMatcher.Words Words)> roles = [];

    public RoleSet(IEnumerable<string?> terms)
    {
        foreach (var term in terms)
        {
            if (string.IsNullOrWhiteSpace(term)) continue;
            var cleaned = term.Trim();
            if (roles.Any(role => role.Term.Equals(cleaned, StringComparison.OrdinalIgnoreCase))) continue;
            roles.Add((cleaned, RoleMatcher.Read(cleaned)));
        }
    }

    public int Count => roles.Count;

    /// <summary>The role or alias the title is closest to. The first one named wins among equals.</summary>
    public RoleCloseness Best(string? title)
    {
        if (string.IsNullOrWhiteSpace(title) || roles.Count == 0) return default;
        var offered = RoleMatcher.Read(title);
        var best = default(RoleCloseness);
        foreach (var (term, wanted) in roles)
        {
            var points = RoleMatcher.Compare(offered, wanted);
            if (points > best.Points) best = new RoleCloseness(points, term, points == RoleMatcher.FullPoints);
        }

        return best;
    }
}

public static partial class RoleMatcher
{
    /// <summary>The title has every word that tells the role apart.</summary>
    public const int FullPoints = 25;

    /// <summary>The title has at least half of them, or the role is as general as "Developer".</summary>
    public const int PartialPoints = 12;

    /// <summary>The words of a title or of a role: all of them, those that tell it apart, whether it builds software, and the word before "engineer".</summary>
    internal sealed record Words(HashSet<string> All, HashSet<string> Distinct, bool Builder, string? Trade);

    // Someone who builds software. A role that names one is matched only by a title that names one.
    private static readonly HashSet<string> Builders = new(StringComparer.Ordinal) { "engineer", "engineers", "developer", "developers", "programmer", "programmers", "dev", "coder" };

    // A level, a contract, a filler. They do not tell one role from another.
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        "junior", "mid", "middle", "intermediate", "senior", "staff", "principal", "lead", "associate", "intern", "internship", "graduate", "entry", "level", "trainee", "working", "student",
        "i", "ii", "iii", "iv", "v", "of", "and", "or", "the", "for", "in", "at", "a", "an", "with", "to", "on", "remote", "hybrid", "onsite", "team", "role", "position", "job",
        "contract", "permanent", "full", "part", "time", "fulltime", "parttime"
    };

    // "Sales Engineer", "Support Engineer": the word before "engineer" names another trade.
    private static readonly HashSet<string> OtherTrades = new(StringComparer.Ordinal) { "sales", "presales", "support", "solutions", "solution", "customer", "field" };

    // A word that says another one as well: an ASP.NET developer is a .NET developer.
    private static readonly Dictionary<string, string> AlsoMeans = new(StringComparer.Ordinal)
    {
        ["asp.net"] = ".net", ["react.js"] = "react", ["reactjs"] = "react", ["vue.js"] = "vue", ["vuejs"] = "vue", ["node.js"] = "node", ["nodejs"] = "node"
    };

    /// <summary>How close the title is to the closest of the roles. For many titles, make a <see cref="RoleSet"/> once.</summary>
    public static RoleCloseness Best(string? title, IEnumerable<string?> terms) => new RoleSet(terms).Best(title);

    internal static int Compare(Words offered, Words wanted)
    {
        if (wanted.Builder && !offered.Builder) return 0;
        if (offered.Trade is { } trade && OtherTrades.Contains(trade) && !wanted.All.Contains(trade)) return 0;
        // "Developer", "Senior Engineer": every title that builds software is close to it, and none is the same.
        if (wanted.Distinct.Count == 0) return wanted.Builder ? PartialPoints : 0;
        var found = wanted.Distinct.Count(offered.All.Contains);
        if (found == wanted.Distinct.Count) return FullPoints;
        return found > 0 && found * 2 >= wanted.Distinct.Count ? PartialPoints : 0;
    }

    internal static Words Read(string text)
    {
        var lowered = text.ToLowerInvariant();
        lowered = FullStack().Replace(lowered, "fullstack");
        lowered = FrontEnd().Replace(lowered, "frontend");
        lowered = BackEnd().Replace(lowered, "backend");
        lowered = DotNet().Replace(lowered, ".net");
        lowered = CSharp().Replace(lowered, "c#");
        lowered = DevOps().Replace(lowered, "devops");
        lowered = NodeJs().Replace(lowered, "node.js");
        lowered = Senior().Replace(lowered, "senior");
        lowered = Junior().Replace(lowered, "junior");

        var all = new HashSet<string>(StringComparer.Ordinal);
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        var builder = false;
        string? trade = null;
        string? previous = null;
        foreach (Match match in Token().Matches(lowered))
        {
            // A full stop belongs to a word only inside it or, for ".net", before it.
            var word = match.Value.TrimEnd('.');
            if (word.StartsWith('.') && !word.StartsWith(".net", StringComparison.Ordinal)) word = word.TrimStart('.');
            if (word.Length == 0) continue;
            all.Add(word);
            if (AlsoMeans.TryGetValue(word, out var also)) all.Add(also);
            if (Builders.Contains(word))
            {
                if (!builder) trade = previous;
                builder = true;
            }
            else if (!Ignored.Contains(word) && !word.All(char.IsDigit))
            {
                distinct.Add(word);
            }

            previous = word;
        }

        return new Words(all, distinct, builder, trade);
    }

    /// <summary>
    /// Whether the text has the phrase as whole words: "Java" is not in "JavaScript", "C" is not in "C#" or "C++",
    /// "Go" is not in "Google", and nothing is found inside a name joined with "&amp;" ("R" in "R&amp;D").
    /// <para>
    /// The case of the letters makes no difference, except for a phrase of one or two letters. Such a phrase is too
    /// easily a word of its own: "Go" is not the "go" of "go the extra mile", and it is not found in a word joined
    /// with a hyphen either ("C-level", "Go-to-market"). A posting that writes it in another case is not matched,
    /// which leaves a skill out rather than claim one.
    /// </para>
    /// </summary>
    public static bool ContainsPhrase(string? text, string? phrase) => Find(text, phrase, orItsPlural: false);

    /// <summary>
    /// The same, and the phrase with a lower-case "s" after it counts as the phrase: "REST APIs" for "REST API". Not
    /// for a phrase of fewer than three characters, whose plural is too easily another word ("CS", "iOS").
    /// </summary>
    public static bool ContainsPhraseOrItsPlural(string? text, string? phrase) => Find(text, phrase, orItsPlural: true);

    /// <summary>
    /// The same as <see cref="ContainsPhrase"/>, in the case the phrase is written in only: for a name that is a word
    /// of the language as well, such as "REST" beside "the rest of the team".
    /// </summary>
    public static bool ContainsPhraseInItsOwnCase(string? text, string? phrase) => Find(text, phrase, orItsPlural: false, ownCase: true);

    /// <summary>
    /// Where the text has the phrase, or its plural, as whole words by the rules of <see cref="ContainsPhraseOrItsPlural"/>
    /// (in its own case with <paramref name="ownCase"/>): the start and the length of each, without overlaps.
    /// </summary>
    public static IReadOnlyList<(int Index, int Length)> Occurrences(string? text, string? phrase, bool ownCase = false) =>
        Matches(text, phrase, orItsPlural: !ownCase, ownCase).ToList();

    private static bool Find(string? text, string? phrase, bool orItsPlural, bool ownCase = false) => Matches(text, phrase, orItsPlural, ownCase).Any();

    private static IEnumerable<(int Index, int Length)> Matches(string? text, string? phrase, bool orItsPlural, bool ownCase)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(phrase)) yield break;
        var needle = phrase.Trim();
        var shortWord = needle.Length <= 2 && needle.All(char.IsLetter);
        var comparison = shortWord || ownCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var plural = orItsPlural && needle.Length >= 3 && char.IsLetter(needle[^1]);
        var index = text.IndexOf(needle, comparison);
        while (index >= 0)
        {
            var next = index + 1;
            if (!(index > 0 && Joins(text[index - 1], shortWord)))
            {
                var end = index + needle.Length;
                if (plural && end < text.Length && text[end] == 's') end++;
                if (end >= text.Length || !(Joins(text[end], shortWord) || text[end] is '+' or '#'))
                {
                    yield return (index, end - index);
                    next = end;
                }
            }

            index = next < text.Length ? text.IndexOf(needle, next, comparison) : -1;
        }
    }

    // What makes the character beside a phrase part of the same word.
    private static bool Joins(char neighbour, bool shortWord) => char.IsLetterOrDigit(neighbour) || neighbour == '&' || (shortWord && neighbour == '-');

    [GeneratedRegex(@"[\p{L}\p{N}+#.]+", RegexOptions.None, 1000)]
    private static partial Regex Token();


    [GeneratedRegex(@"\bfull[\s-]?stack\b", RegexOptions.None, 1000)]
    private static partial Regex FullStack();

    [GeneratedRegex(@"\bfront[\s-]?end\b", RegexOptions.None, 1000)]
    private static partial Regex FrontEnd();

    [GeneratedRegex(@"\bback[\s-]?end\b", RegexOptions.None, 1000)]
    private static partial Regex BackEnd();

    [GeneratedRegex(@"\bdot\s?net\b", RegexOptions.None, 1000)]
    private static partial Regex DotNet();

    [GeneratedRegex(@"\bc\s?sharp\b", RegexOptions.None, 1000)]
    private static partial Regex CSharp();

    [GeneratedRegex(@"\bdev[\s-]?ops\b", RegexOptions.None, 1000)]
    private static partial Regex DevOps();

    [GeneratedRegex(@"\bnode\s?js\b", RegexOptions.None, 1000)]
    private static partial Regex NodeJs();

    [GeneratedRegex(@"\bsr\b\.?", RegexOptions.None, 1000)]
    private static partial Regex Senior();

    [GeneratedRegex(@"\bjr\b\.?", RegexOptions.None, 1000)]
    private static partial Regex Junior();
}

/// <summary>
/// Whether a posting is worth reading further for a search: its title is close to a role the user looks for, or it
/// names one of the verified skills as a whole word. The sources ask this of every posting they fetch, so that they
/// all ask the same.
/// </summary>
public sealed class PostingRelevance(JobDiscoveryRequest request)
{
    private readonly RoleSet roles = new([.. request.PreferredRoles, request.CurrentRole]);

    public bool Includes(DiscoveredJobPosting posting)
    {
        if (roles.Best(posting.Title).Points > 0) return true;
        // Without a verified skill there is nothing to tell postings apart by, and none is left out here.
        if (request.Skills.Count == 0) return true;
        var text = $"{posting.Title}\n{posting.Description}\n{string.Join(' ', posting.Tags)}";
        return request.Skills.Any(skill => RoleMatcher.ContainsPhrase(text, skill));
    }
}
