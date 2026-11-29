using System.Text.Json;
using System.Text.RegularExpressions;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;

namespace ArvindJobHunter.Agents.Llm;

/// <summary>
/// Deterministic, offline provider. Produces structured JSON for known schema names by inspecting the
/// prompt content with simple heuristics. Never contacts a network.
/// It reads only the data sections of a prompt, never the instruction that follows them, and it fills nothing in:
/// where the data gives it nothing to say, it says nothing.
/// </summary>
public sealed partial class DemoLlmProvider : ILlmProvider
{
    private static readonly string[] KnownSkills =
    [
        "C#", ".NET", "ASP.NET Core", "Microservices", "Azure", "AWS", "RAG", "LLMs", "LLM", "OpenAI",
        "Angular", "React", "TypeScript", "WPF", "NUnit", "xUnit", "Integration Testing", "SQL", "SQL Server", "PostgreSQL", "Docker", "Kubernetes",
        "REST", "gRPC", "Entity Framework", "CI/CD", "Git", "Python", "Java", "Agile", "Scrum", "DevOps", "Terraform", "Kafka", "RabbitMQ", "Redis"
    ];

    // Words of the language as well ("the rest of the team"), so they count as skills in capitals only.
    private static readonly string[] InCapitalsOnly = ["REST", "RAG"];

    public string Name => LlmProviders.Demo;
    public bool IsConfigured => true;

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var user = string.Join("\n", request.Messages.Where(m => m.Role == "user").Select(m => m.Content));
        var content = request.JsonSchemaName switch
        {
            "JobAnalysis" => AnalyzeJob(user),
            "ResumeChanges" => ProposeResumeChanges(user),
            "CoverLetter" => CoverLetter(user),
            "RecruiterEmail" => RecruiterEmail(user),
            "ResumeProfile" => ResumeProfile(user),
            _ => JsonSerializer.Serialize(new { text = "Demo provider response.", echo = user.Length })
        };

        return Task.FromResult(new LlmResponse(content, Name, "demo-v1", user.Length / 4, content.Length / 4));
    }

    private static string AnalyzeJob(string input)
    {
        // The posting is read, not the prompt around it: its headers and the instruction after it are not the job.
        var sections = ParseSections(input);
        var description = sections.Count == 0 ? input : sections.GetValueOrDefault("JOB_DESCRIPTION", "");
        var title = sections.GetValueOrDefault("JOB_TITLE", "");
        var posting = $"{title}\n{description}";
        var (required, nice) = SkillsOf(title, description);
        var seniority = SeniorityRegex().Match(posting) is { Success: true } m ? Capitalize(m.Value) : null;
        var responsibilities = description.Split(['\n', '.'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length is > 20 and < 200).Take(5).ToList();
        return JsonSerializer.Serialize(new
        {
            requiredSkills = required,
            niceToHaveSkills = nice,
            seniorityLevel = seniority ?? "Not stated",
            summary = required.Count > 0
                ? $"{(seniority is null ? "Role" : $"{seniority} role")} requiring {string.Join(", ", required.Take(4))}."
                : nice.Count > 0
                    ? "The posting names skills the offline provider knows only as nice to have, and none as required."
                    : "The posting names none of the skills the offline provider knows.",
            responsibilities
        });
    }

    /// <summary>
    /// The skills of the list that the posting names as whole words: "Java" is not read out of "JavaScript", nor
    /// "REST" out of "interest". Nothing here understands the posting, so which skills are only nice to have is kept
    /// to what its words say: a skill is nice to have where every sentence that names it calls it a plus, or stands
    /// under a heading that does. Every other skill the posting names is listed as required.
    /// </summary>
    private static (List<string> Required, List<string> NiceToHave) SkillsOf(string title, string description)
    {
        var asked = new List<string> { title };
        var plus = new List<string>();
        var underAPlusHeading = false;
        foreach (var line in description.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IsHeading(line))
            {
                underAPlusHeading = SaysAPlus().IsMatch(line);
                continue;
            }

            foreach (var sentence in SentenceEnd().Split(line))
            {
                // A remark in brackets that names a skill is read on its own: "C#, .NET (Docker a plus)".
                var remarks = Remark().Matches(sentence).Select(match => match.Groups[1].Value).Where(remark => Named(remark).Count > 0).ToList();
                var rest = remarks.Aggregate(sentence, (text, remark) => text.Replace($"({remark})", " ", StringComparison.Ordinal));
                foreach (var part in remarks.Append(rest))
                    (underAPlusHeading || SaysAPlus().IsMatch(part) ? plus : asked).Add(part);
            }
        }

        var required = Named(string.Join("\n", asked));
        return (required, Named(string.Join("\n", plus)).Except(required, StringComparer.OrdinalIgnoreCase).ToList());
    }

    // A short line of its own that is neither a sentence nor a list item and names no skill: "Requirements", "Nice to have:".
    private static bool IsHeading(string line) =>
        line.Length <= 60 && !ListItem().IsMatch(line) && !".!?,;".Contains(line[^1]) && Named(line).Count == 0;

    private static List<string> Named(string text)
    {
        var found = KnownSkills.Where(skill => Names(text, skill)).ToList();
        // A skill that is named only inside a longer one is that longer skill: "SQL" in "SQL Server".
        return found.Where(skill => !found.Any(longer => longer.Length > skill.Length && RoleMatcher.ContainsPhrase(longer, skill)
            && !Names(text.Replace(longer, " ", StringComparison.OrdinalIgnoreCase), skill))).ToList();
    }

    private static bool Names(string text, string skill) =>
        InCapitalsOnly.Contains(skill) ? RoleMatcher.ContainsPhraseInItsOwnCase(text, skill) : RoleMatcher.ContainsPhrase(text, skill);

    private static string ProposeResumeChanges(string input)
    {
        var sections = ParseSections(input);
        var matched = SplitList(sections.GetValueOrDefault("MATCHED_SKILLS", ""));
        var title = sections.GetValueOrDefault("JOB_TITLE", "");
        var company = sections.GetValueOrDefault("COMPANY", "");
        var paragraphs = sections.GetValueOrDefault("RESUME_PARAGRAPHS", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var summaryLine = paragraphs.FirstOrDefault(p => p.Length > 60);
        // A change rewrites a paragraph of the resume and names the verified skills behind it. With no such
        // paragraph or no such skill there is no change to propose, and none is made up.
        if (summaryLine is null || matched.Count == 0 || title.Length == 0 || company.Length == 0)
        {
            return JsonSerializer.Serialize(new { changes = Array.Empty<object>() });
        }

        return JsonSerializer.Serialize(new
        {
            changes = new object[]
            {
                new
                {
                    section = "SUMMARY",
                    oldText = summaryLine,
                    newText = $"{summaryLine.TrimEnd('.')} targeting the {title} position at {company}, with verified experience in {string.Join(", ", matched.Take(6))}.",
                    evidence = matched.Take(6).Select(s => $"CandidateFact:{s}").ToList()
                }
            }
        });
    }

    private static string CoverLetter(string input)
    {
        var s = ParseSections(input);
        var matched = SplitList(s.GetValueOrDefault("MATCHED_SKILLS", ""));
        // Without a verified skill that the posting asks for, the letter claims no fit.
        var fit = matched.Count == 0 ? "" : $" My verified experience includes {string.Join(", ", matched.Take(6))}, which aligns directly with your requirements.";
        var body = $"Dear Hiring Team at {s.GetValueOrDefault("COMPANY", "your company")},\n\n" +
                   $"I am writing to apply for the {s.GetValueOrDefault("JOB_TITLE", "advertised")} position.{fit}\n\n" +
                   "I would welcome the opportunity to discuss how I can contribute to your team.\n\nKind regards,\n" + s.GetValueOrDefault("CANDIDATE_NAME", "The Candidate");
        return JsonSerializer.Serialize(new { subject = $"Application: {s.GetValueOrDefault("JOB_TITLE", "Role")} - {s.GetValueOrDefault("CANDIDATE_NAME", "Candidate")}", body });
    }

    private static string RecruiterEmail(string input)
    {
        var s = ParseSections(input);
        var matched = SplitList(s.GetValueOrDefault("MATCHED_SKILLS", ""));
        var interest = matched.Count == 0
            ? "would like to learn more about it"
            : $"believe my background in {string.Join(", ", matched.Take(4))} is a strong fit";
        var body = $"Hello,\n\nI noticed the {s.GetValueOrDefault("JOB_TITLE", "open")} role at {s.GetValueOrDefault("COMPANY", "your company")} and {interest}. " +
                   $"Could we arrange a short call?\n\nBest regards,\n{s.GetValueOrDefault("CANDIDATE_NAME", "The Candidate")}";
        return JsonSerializer.Serialize(new { subject = $"Regarding {s.GetValueOrDefault("JOB_TITLE", "the role")} at {s.GetValueOrDefault("COMPANY", "your company")}", body });
    }

    /// <summary>
    /// Answers with the same rules the application uses when no model is configured: every value is a piece of the
    /// resume text, nothing is filled in when it is missing, and certifications and preferences come only from a
    /// section with that heading.
    /// </summary>
    private static string ResumeProfile(string input)
    {
        var text = ParseSections(input).GetValueOrDefault("RESUME_TEXT", input);
        // An instruction that follows the resume in the prompt is not part of the resume.
        var resumeLines = text.Split('\n').TakeWhile(line => !line.TrimStart().StartsWith("Return JSON", StringComparison.OrdinalIgnoreCase));
        var extracted = ResumeTextExtractor.Extract(ResumeTextExtractor.ReadLines(resumeLines));
        List<string> Of(string factType) => extracted.Items.Where(i => i.FactType == factType).Select(i => i.Text).ToList();
        return JsonSerializer.Serialize(new
        {
            name = extracted.Name?.Text,
            currentRole = extracted.CurrentRole?.Text,
            currentCompany = extracted.CurrentCompany?.Text,
            skills = Of("SKILL"),
            experience = Of("EXPERIENCE"),
            education = Of("EDUCATION"),
            certifications = Of("CERTIFICATION"),
            preferences = Of("PREFERENCE")
        });
    }

    /// <summary>
    /// The data sections of a prompt by name. Reading stops at the line that ends the data, so the instruction that
    /// follows is never taken for a skill, a resume paragraph or a fact.
    /// </summary>
    private static Dictionary<string, string> ParseSections(string input)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? current = null;
        var buffer = new List<string>();
        foreach (var line in input.Split('\n'))
        {
            var match = SectionRegex().Match(line);
            if (match.Success)
            {
                if (current is not null) result[current] = string.Join("\n", buffer).Trim();
                current = match.Groups[1].Value;
                buffer.Clear();
                if (current == Tools.Prompts.EndOfDataSection)
                {
                    current = null;
                    break;
                }

                var rest = line[(match.Length)..].Trim();
                if (rest.Length > 0) buffer.Add(rest);
            }
            else if (current is not null)
            {
                buffer.Add(line);
            }
        }

        if (current is not null) result[current] = string.Join("\n", buffer).Trim();
        return result;
    }

    private static List<string> SplitList(string value) =>
        value.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(v => v.Length > 0).ToList();

    private static string Capitalize(string s) => char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    [GeneratedRegex(@"\b(senior|junior|lead|principal|staff|mid-level|intern)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SeniorityRegex();

    [GeneratedRegex(@"^###\s*([A-Z_]+)\s*:?")]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"\b(?:nice[- ]to[- ]have|good[- ]to[- ]have|a plus|pluses|bonus|preferred|preferably|desirable|an advantage|advantageous|ideally|optional|optionally|would be (?:great|nice))\b", RegexOptions.IgnoreCase)]
    private static partial Regex SaysAPlus();

    [GeneratedRegex(@"(?<=[.!?;])\s+")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"\(([^()]{1,200})\)")]
    private static partial Regex Remark();

    [GeneratedRegex(@"^(?:[-*\u2022\u2013\u00B7]|\d{1,2}[.)])\s")]
    private static partial Regex ListItem();
}
