using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// The terms of a posting, as its analysis read them, each with the other ways it is written. The variants come from
/// fixed rules: the term in any case and with a plural "s" (<see cref="RoleMatcher"/>), the term with its punctuation
/// as a space or left out ("CI/CD": "CI CD", "CICD"), and a short table of names that mean the same ("JS" and
/// "JavaScript"). A related technology is never a variant: "ASP.NET" does not stand for "ASP.NET Core".
/// </summary>
public static partial class AtsKeywordMap
{
    /// <param name="OwnCase">Matched only as written: the term, or one of its forms, is also a word of the language ("REST", "Go").</param>
    public sealed record Term(string Name, string Importance, IReadOnlyList<string> Variants, IReadOnlySet<string> OwnCase);

    // Names that mean the same. The first is the name shown when a posting writes any of them.
    private static readonly string[][] SameThing =
    [
        ["JavaScript", "JS"], ["TypeScript", "TS"], ["Kubernetes", "K8s"], ["PostgreSQL", "Postgres"], ["C#", "CSharp", "C Sharp"],
        [".NET", "dotnet"], ["CI/CD", "CICD"], ["Node.js", "NodeJS"], ["React", "React.js", "ReactJS"], ["Vue", "Vue.js", "VueJS"],
        ["Next.js", "NextJS"], ["Machine Learning", "ML"], ["AWS", "Amazon Web Services"], ["GCP", "Google Cloud Platform", "Google Cloud"],
        ["Azure", "Microsoft Azure"], ["LLM", "Large Language Model"], ["RAG", "Retrieval-Augmented Generation"],
        ["SQL Server", "MSSQL", "Microsoft SQL Server"], ["Golang", "Go"], ["Elasticsearch", "Elastic Search"], ["MongoDB", "Mongo"],
        ["Spring Boot", "SpringBoot"], ["Entity Framework", "EF Core"], ["Microservices", "Microservice", "Micro-services"],
        ["REST API", "RESTful API", "RESTful"], ["GitHub Actions", "GH Actions"]
    ];

    // Names that are words of the language as well: they count only as written, so that "the rest of the team" is not "REST".
    private static readonly HashSet<string> WordsOfTheLanguage = new(StringComparer.Ordinal)
    {
        "REST", "RAG", "Go", "Rust", "Spark", "Swift", "Dart", "Ruby", "Flask", "Express", "Spring", "Rails", "Chef", "Puppet", "Salt", "ML", "JS", "TS"
    };

    /// <summary>The terms of the analysis: the required skills, then the nice-to-have skills that are not required too.</summary>
    public static IReadOnlyList<Term> From(JobAnalysis? analysis)
    {
        if (analysis is null) return [];
        var terms = new List<Term>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(IEnumerable<string>? names, string importance)
        {
            foreach (var raw in names ?? [])
            {
                var name = Canonical(Clean(raw));
                if (name.Length == 0 || !seen.Add(name)) continue;
                var variants = VariantsOf(name);
                terms.Add(new Term(name, importance, variants, variants.Where(WordsOfTheLanguage.Contains).ToHashSet(StringComparer.Ordinal)));
            }
        }

        Add(analysis.RequiredSkills, AtsTerm.RequiredImportance);
        Add(analysis.NiceToHaveSkills, AtsTerm.PreferredImportance);
        return terms;
    }

    /// <summary>Every form of a term, longest first, so that a longer form is found before a shorter one inside it.</summary>
    public static IReadOnlyList<string> VariantsOf(string name)
    {
        var forms = new List<string> { name };
        if (SameThing.FirstOrDefault(group => group.Contains(name, StringComparer.OrdinalIgnoreCase)) is { } group) forms.AddRange(group);
        foreach (var form in forms.ToList())
        {
            // "CI/CD", "Node.js", "Objective-C": with the mark as a space, and left out. A leading mark has no letter before it: ".NET" stays.
            if (!InnerMark().IsMatch(form)) continue;
            forms.Add(InnerMark().Replace(form, " "));
            forms.Add(InnerMark().Replace(form, ""));
        }

        return forms.Where(form => form.Trim().Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(form => form.Length).ToList();
    }

    private static string Clean(string? name) => string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.', ',', ';', ':');

    // The name the table shows for any of its forms, so that "JS" and "JavaScript" in one posting are one term.
    private static string Canonical(string name) =>
        SameThing.FirstOrDefault(group => group.Contains(name, StringComparer.OrdinalIgnoreCase))?[0] ?? name;

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<=[\p{L}\p{N}])[/.\-](?=[\p{L}\p{N}])", System.Text.RegularExpressions.RegexOptions.None, 1000)]
    private static partial System.Text.RegularExpressions.Regex InnerMark();
}
