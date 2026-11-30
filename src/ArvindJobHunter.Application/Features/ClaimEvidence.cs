using System.Globalization;
using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// What a drafted text claims that its evidence does not state. A draft of the AI provider is shown or kept as a
/// statement only when this finds nothing; otherwise it is a question to the user, or it is left out.
/// <para>
/// A claim is:
/// a number, in digits or in words ("40", "twelve", "a dozen"), compared by its value;
/// a name: a capitalised word that is not one of a fixed list of common words ("Google", "Jenkins"), a word shaped
/// like a technology (with a digit, "#", "+", "/" or ".", or a capital letter after its first: "C#", "S3", "TensorFlow",
/// "AWS"), or a term of the technology vocabulary;
/// and, in any case, a word of a job title, a seniority, a qualification, an award, a vague quantity or the right to
/// work ("senior", "engineers", "certified", "hundreds", "visa").
/// A name stands in the evidence when the evidence has it as whole words, with or without a plural "s". Other words in
/// lower case are not claims: the check looks for what can be false about the user, not for every word. A capital
/// at the start of a sentence says nothing by itself, so there a word is a claim only by one of the other rules.
/// </para>
/// <para>
/// A target role counts only where the draft says that the user looks for it ("Open to Solutions Architect roles",
/// "applying for the Backend Engineer position at Contoso") or names the employer's posting ("your Backend Engineer
/// opening"): a role the user wants is not a role they hold. Other names of a role (its aliases) never count.
/// </para>
/// </summary>
public static partial class ClaimEvidence
{
    /// <summary>The technology names the app knows, and those given, without repeats.</summary>
    public static IReadOnlyList<string> Vocabulary(IEnumerable<string?>? extra = null) =>
        JobDiscoveryService.TechVocabulary.Concat((extra ?? []).Where(term => !string.IsNullOrWhiteSpace(term)).Select(term => term!.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <param name="draft">The drafted text.</param>
    /// <param name="evidence">What supports it: the facts it cites, and what else the caller counts (the profile's current role, the text it replaces).</param>
    /// <param name="vocabulary">Technology names, so that one in lower case or of several words is a claim as well.</param>
    /// <param name="targetRoles">The roles the user looks for, which may be named only as roles the user looks for.</param>
    /// <param name="employers">The employers of those roles, which may be named only beside them ("… position at Contoso").</param>
    /// <param name="startsSentence">
    /// Whether the draft begins a sentence. False for text put into the middle of one, such as the new text of a resume
    /// change whose original text does not begin a sentence: there a capital at its start is a capital inside a sentence.
    /// </param>
    public static UnsupportedClaims Find(string draft, IEnumerable<string?> evidence, IEnumerable<string> vocabulary, IEnumerable<string> targetRoles,
        IEnumerable<string>? employers = null, bool startsSentence = true)
    {
        var text = WithoutMentions(draft, targetRoles, employers ?? []);
        var support = string.Join("\n", evidence.Where(part => !string.IsNullOrWhiteSpace(part)));

        var supported = NumberClaims(support).Select(number => number.Value).ToHashSet(StringComparer.Ordinal);
        var numbers = NumberClaims(text).Where(number => !supported.Contains(number.Value)).Select(number => number.Written)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var terms = vocabulary.Where(term => RoleMatcher.ContainsPhrase(text, term) && !Stands(support, term)).ToList();
        var names = terms.Where(term => !terms.Any(other => other.Length > term.Length && other.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (Match match in Word().Matches(text))
        {
            var word = WithoutPossessive(match.Value);
            if (IsNumber(word) || !IsClaim(word, StartsSentence(text, match.Index, startsSentence)) || Stands(support, word)) continue;
            if (names.Any(name => RoleMatcher.ContainsPhrase(name, word))) continue;
            names.Add(word);
        }

        return new UnsupportedClaims(numbers, names.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>The numbers a text states, each with its value as digits ("twelve" is 12, "1,200" is 1200) and as written.</summary>
    internal static IReadOnlyList<(string Value, string Written)> NumberClaims(string text)
    {
        var found = new List<(string, string)>();
        foreach (Match match in Digits().Matches(text))
            found.Add((Thousands().IsMatch(match.Value) ? match.Value.Replace(",", "") : match.Value.Replace(',', '.'), match.Value));
        foreach (Match match in Word().Matches(text))
            if (WordValue(match.Value) is { } value)
                found.Add((value.ToString(CultureInfo.InvariantCulture), match.Value));
        return found;
    }

    internal static bool IsClaim(string word, bool startsSentence = false)
    {
        var lower = word.ToLowerInvariant();
        if (AlwaysClaims.Contains(lower) || (lower.Length > 3 && lower.EndsWith('s') && AlwaysClaims.Contains(lower[..^1]))) return true;
        if (CommonWords.Contains(lower)) return false;
        if (word.Any(char.IsDigit) || word.IndexOfAny(['#', '+', '/', '.']) >= 0) return true;
        if (word.Skip(1).Any(char.IsUpper)) return true;
        return char.IsUpper(word[0]) && !startsSentence;
    }

    /// <summary>Whether the text at <paramref name="index"/> begins a sentence, a line or a bullet.</summary>
    public static bool BeginsSentence(string text, int index) => StartsSentence(text, index, atStartOfText: true);

    /// <summary>Whether the word at <paramref name="index"/> begins a sentence, a line or a bullet; at the start of the text, <paramref name="atStartOfText"/>.</summary>
    private static bool StartsSentence(string text, int index, bool atStartOfText)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            var c = text[i];
            if (c is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085') return true;
            if (char.IsWhiteSpace(c) || c is '"' or '“' or '‘' or '\'' or '(' or '[' or '-' or '–' or '—' or '•' or '*' or '·') continue;
            return c is '.' or '!' or '?';
        }

        return atStartOfText;
    }

    private static bool Stands(string support, string name) =>
        RoleMatcher.ContainsPhraseOrItsPlural(support, name)
        || (name.Length > 3 && name.EndsWith('s') && RoleMatcher.ContainsPhrase(support, name[..^1]));

    private static bool IsNumber(string word) => Digits().Match(word) is { Success: true } digits && digits.Length == word.Length || WordValue(word) is not null;

    private static string WithoutPossessive(string word) =>
        word.Length > 2 && (word.EndsWith("'s", StringComparison.OrdinalIgnoreCase) || word.EndsWith("’s", StringComparison.OrdinalIgnoreCase)) ? word[..^2] : word;

    /// <summary>The value of a number written in words ("twelve", "twenty-five", "dozen"); null for any other word.</summary>
    private static decimal? WordValue(string word)
    {
        var lower = word.ToLowerInvariant();
        if (NumberWords.TryGetValue(lower, out var value)) return value;
        var parts = lower.Split('-');
        if (parts.Length == 2 && NumberWords.TryGetValue(parts[0], out var tens) && tens is >= 20 and <= 90 && tens % 10 == 0
            && NumberWords.TryGetValue(parts[1], out var unit) && unit is >= 1 and <= 9)
            return tens + unit;
        return null;
    }

    /// <summary>
    /// The names a role is written with: as given, without a note in brackets ("Engineer (m/w/d)"), and without what
    /// follows a dash or a bar ("Engineer - Payments").
    /// </summary>
    private static IEnumerable<string> RoleForms(string role)
    {
        var trimmed = role.Trim();
        yield return trimmed;
        var withoutNote = Bracketed().Replace(trimmed, " ").Trim();
        yield return withoutNote;
        var cut = withoutNote.IndexOfAny(['|', '–', '—']);
        var dash = withoutNote.IndexOf(" - ", StringComparison.Ordinal);
        var end = new[] { cut, dash }.Where(at => at > 0).DefaultIfEmpty(-1).Min();
        if (end > 0) yield return withoutNote[..end].Trim();
    }

    /// <summary>
    /// The draft without the places where it names a target role as one the user looks for or applies for, and the
    /// employer of that role as the one the user wants to join. A role is such a mention after "open to", "seeking",
    /// "applying for" and the like; as "your … role" or "this … position", the employer's posting; or as "the … role"
    /// after words about the job ("excited about", "regarding", "a strong fit for", "bring C# to"), each with "at" or
    /// "with" and the employer after it. Never after words of holding a job ("held the … position", "worked in a …
    /// role"): a role the user wants is not a role they hold. The employer is a mention also after "join", "applying
    /// to" or "interview with", and as "the opportunity at …".
    /// </summary>
    private static string WithoutMentions(string draft, IEnumerable<string> targetRoles, IEnumerable<string> employers)
    {
        static string Alternatives(IEnumerable<string> names) => string.Join("|", names.Where(name => name.Length >= 2)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(name => name.Length).Select(Regex.Escape));

        var roles = Alternatives(targetRoles.Where(role => !string.IsNullOrWhiteSpace(role)).SelectMany(RoleForms));
        var employerNames = Alternatives(employers.Where(employer => !string.IsNullOrWhiteSpace(employer)).Select(employer => employer.Trim()));
        var employer = employerNames.Length == 0 ? null : $@"(?:{employerNames})(?![\p{{L}}\p{{N}}])";
        var at = employer is null ? "" : $@"(?:\s+(?:at|with)\s+{employer})?";
        const string nouns = @"(?:roles?|positions?|opportunit(?:y|ies)|openings?|vacanc(?:y|ies)|jobs?)";
        var patterns = new List<string>();
        if (roles.Length > 0)
        {
            var role = $@"(?:{roles})(?![\p{{L}}\p{{N}}])";
            patterns.Add($@"\b(?:{LooksFor})\s+(?:new\s+)?(?:the\s+|this\s+|your\s+|an?\s+)?{role}(?:\s*(?:,|/|&|\band\b|\bor\b)\s*(?:an?\s+)?{role})*(?:\s+{nouns}\b)?{at}");
            patterns.Add($@"\b(?:your|this)\s+{role}\s+{nouns}\b{at}");
            patterns.Add($@"\b(?:{AboutTheJob})\s+(?:the|this|your)\s+{role}\s+{nouns}\b{at}");
        }

        if (employer is not null)
        {
            patterns.Add($@"\b(?:{JoinTheEmployer})\s+(?:the\s+team\s+(?:at|of)\s+)?{employer}");
            patterns.Add($@"\b(?:opportunit(?:y|ies)|openings?|vacanc(?:y|ies))\s+(?:at|with)\s+{employer}");
        }

        try
        {
            return patterns.Aggregate(draft, (text, pattern) =>
                Regex.Replace(text, pattern, " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
        }
        catch (RegexMatchTimeoutException)
        {
            // Then every role it names is a claim to check, which can only turn a statement into a question.
            return draft;
        }
    }

    // Words before a role that say the user looks for it or applies for it.
    private const string LooksFor = "open to|seeking|looking for|interested in|targeting|aiming for|apply(?:ing)? for|applied for";

    // Words before "the … role" that make it the job of the posting. No word of holding a job is among them.
    private const string AboutTheJob =
        @"about|regarding|re:?|discuss(?:ing)?|noticed|came\s+across|interest\s+in|(?:application|candidate|candidacy|consideration|considered|fit|suited)\s+for|suited\s+to|bring\b[^.!?\n]{0,60}?\bto";

    // Words before the employer that make it the one the user wants to join. "joined" is not among them.
    private const string JoinTheEmployer = @"join|joining|apply(?:ing)?\s+to|application\s+to|interview(?:ing)?\s+with";

    // "one" is left out: "one of", "no one" and "one day" say nothing about how much.
    private static readonly Dictionary<string, decimal> NumberWords = new(StringComparer.Ordinal)
    {
        ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
        ["hundred"] = 100, ["thousand"] = 1000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000,
        ["dozen"] = 12, ["decade"] = 10, ["twice"] = 2, ["double"] = 2, ["doubled"] = 2, ["triple"] = 3, ["tripled"] = 3, ["half"] = 0.5m, ["halved"] = 0.5m
    };

    // Words that say what someone is or has achieved: each must stand in the evidence, in whatever case it is written.
    private static readonly HashSet<string> AlwaysClaims = new(StringComparer.Ordinal)
    {
        "senior", "sr", "junior", "jr", "staff", "principal", "chief", "head", "lead", "leader", "director", "manager", "founder", "cofounder", "co-founder",
        "president", "vp", "cto", "ceo", "cio", "cfo", "coo", "cso", "cpo", "architect", "engineer", "developer", "programmer", "consultant", "analyst",
        "scientist", "specialist", "administrator", "designer", "intern", "officer", "executive", "owner", "partner", "expert", "certified", "certification",
        "accredited", "award", "award-winning", "winner", "patent", "patented", "phd", "doctorate", "professor", "fellow", "mvp", "master", "masters",
        "bachelor", "degree", "msc", "bsc", "mba", "hundreds", "thousands", "millions", "billions", "dozens", "decades",
        // The right to work: said only as the user's own verified facts say it.
        "visa", "sponsorship", "sponsor", "sponsored", "citizen", "citizenship", "permit", "residency", "resident", "authorised", "authorized", "clearance"
    };

    // Ordinary words that are capitalised only where a sentence or a headline begins, or in a title written in title case.
    private static readonly HashSet<string> CommonWords = new(StringComparer.Ordinal)
    {
        // Small words
        "a", "an", "the", "and", "or", "but", "nor", "so", "yet", "for", "with", "without", "within", "in", "on", "at", "to", "from", "by", "of", "as",
        "into", "onto", "over", "under", "across", "through", "throughout", "via", "per", "about", "above", "after", "before", "between", "during",
        "among", "around", "beyond", "toward", "towards", "up", "down", "out", "off", "upon", "against", "along", "behind", "below", "beside", "besides",
        "despite", "except", "inside", "outside", "since", "until", "unless", "while", "whilst", "whether", "if", "because", "although", "though", "than",
        "then", "once", "also", "too", "very", "just", "only", "even", "ever", "never", "always", "often", "still", "again", "already", "now", "today",
        "currently", "recently", "mostly", "mainly", "primarily", "especially", "particularly", "well", "plus", "both", "either", "neither", "each",
        "every", "all", "any", "some", "more", "most", "many", "much", "few", "fewer", "less", "least", "other", "others", "another", "such", "same",
        "own", "not", "no", "yes", "here", "there", "where", "when", "why", "how", "what", "which", "who", "whom", "whose", "this", "that", "these",
        "those", "it", "its", "it's", "it’s", "i", "i'm", "i’m", "i've", "i’ve", "i'd", "i’d", "i'll", "i’ll", "me", "my", "mine", "myself", "we",
        "we're", "we’re", "our", "ours", "us", "you", "your", "yours", "they", "their", "them", "he", "she", "his", "her", "let's", "let’s", "e.g", "i.e", "etc",
        // Verbs
        "am", "is", "are", "was", "were", "be", "been", "being", "have", "has", "had", "having", "do", "does", "did", "done", "doing", "can", "could",
        "will", "would", "shall", "should", "may", "might", "must", "get", "gets", "got", "getting", "make", "makes", "made", "making", "take", "takes",
        "took", "taking", "give", "gives", "gave", "giving", "keep", "keeps", "kept", "keeping", "help", "helps", "helped", "helping", "build", "builds",
        "built", "building", "design", "designs", "designed", "designing", "develop", "develops", "developed", "developing", "deliver", "delivers",
        "delivered", "delivering", "create", "creates", "created", "creating", "improve", "improves", "improved", "improving", "reduce", "reduces",
        "reduced", "reducing", "increase", "increases", "increased", "increasing", "cut", "cuts", "cutting", "grow", "grows", "grew", "grown", "growing",
        "led", "leading", "manage", "manages", "managed", "managing", "owns", "owned", "owning", "ship", "ships", "shipped", "shipping", "launch",
        "launches", "launched", "launching", "implement", "implements", "implemented", "implementing", "migrate", "migrates", "migrated", "migrating",
        "automate", "automates", "automated", "automating", "maintain", "maintains", "maintained", "maintaining", "mentor", "mentors", "mentored",
        "mentoring", "coach", "coaches", "coached", "coaching", "drive", "drives", "drove", "driven", "driving", "work", "works", "worked", "working",
        "support", "supports", "supported", "supporting", "write", "writes", "wrote", "written", "writing", "scale", "scales", "scaled", "scaling",
        "optimise", "optimises", "optimised", "optimising", "optimize", "optimizes", "optimized", "optimizing", "modernise", "modernised", "modernising",
        "modernize", "modernized", "modernizing", "collaborate", "collaborates", "collaborated", "collaborating", "partnered", "partnering", "run", "runs",
        "ran", "running", "use", "uses", "used", "using", "apply", "applies", "applied", "applying", "bring", "brings", "brought", "bringing", "enjoy",
        "enjoys", "enjoyed", "enjoying", "love", "loves", "loved", "like", "likes", "liked", "believe", "believes", "focus", "focuses", "focused",
        "focusing", "focussed", "specialise", "specialises", "specialised", "specialising", "specialize", "specializes", "specialized", "specializing",
        "seek", "seeks", "seeking", "look", "looks", "looking", "solve", "solves", "solved", "solving", "turn", "turns", "turned", "turning", "learn",
        "learns", "learned", "learnt", "learning", "share", "shares", "shared", "sharing", "test", "tests", "tested", "testing", "review", "reviews",
        "reviewed", "reviewing", "plan", "plans", "planned", "planning", "set", "sets", "setting", "define", "defines", "defined", "defining",
        "establish", "established", "establishing", "introduce", "introduced", "introducing", "enable", "enables", "enabled", "enabling", "ensure",
        "ensures", "ensured", "ensuring", "contribute", "contributes", "contributed", "contributing", "join", "joined", "joining", "move", "moved",
        "moving", "start", "started", "starting", "translate", "translating", "connect", "connecting", "combine", "combining", "explore", "exploring",
        "care", "cares", "aim", "aims", "want", "wants", "thrive", "thrives",
        // Describing words
        "open", "interested", "available", "passionate", "experienced", "skilled", "dedicated", "committed", "curious", "reliable", "scalable", "secure",
        "maintainable", "testable", "robust", "clean", "simple", "modern", "new", "high", "large", "small", "complex", "real", "real-world", "hands-on",
        "strong", "solid", "deep", "broad", "wide", "full", "key", "core", "critical", "practical", "effective", "efficient", "fast", "faster", "better",
        "best", "great", "good", "first", "next", "latest", "current", "previous", "recent", "based", "oriented", "minded", "related", "together",
        "end-to-end", "cross-functional", "technical", "professional", "collaborative", "pragmatic", "quality", "high-quality", "well-tested",
        "impactful", "meaningful", "measurable",
        // Things
        "experience", "experiences", "skill", "skills", "career", "role", "roles", "opportunity", "opportunities", "position", "positions", "job", "jobs",
        "team", "teams", "people", "person", "customer", "customers", "user", "users", "client", "clients", "stakeholder", "stakeholders", "business",
        "businesses", "company", "companies", "organisation", "organisations", "organization", "organizations", "product", "products", "project",
        "projects", "solution", "solutions", "system", "systems", "service", "services", "application", "applications", "app", "apps", "software", "code",
        "feature", "features", "tool", "tools", "process", "processes", "practice", "practices", "approach", "approaches", "way", "ways", "result",
        "results", "impact", "value", "idea", "ideas", "problem", "problems", "challenge", "challenges", "goal", "goals", "change", "changes", "time",
        "times", "year", "years", "month", "months", "week", "weeks", "day", "days", "thing", "things", "everything", "something", "anything", "part",
        "parts", "level", "levels", "background", "interest", "interests", "passion", "journey", "world", "life",
        // Letters
        "dear", "hello", "hi", "thank", "thanks", "please", "sincerely", "regards", "kind", "warm", "forward", "hope", "welcome", "glad", "happy",
        "excited", "eager", "keen", "pleased", "attached", "enclosed", "resume", "cv", "letter", "interview", "discuss", "discussion", "chance",
        "consideration", "attention", "hiring", "regarding", "mission", "culture"
    };

    [GeneratedRegex(@"\.?[\p{L}\p{N}]+(?:[./&'’-][\p{L}\p{N}]+)*[#+]*", RegexOptions.None, 1000)]
    private static partial Regex Word();

    [GeneratedRegex(@"\d+(?:[.,]\d+)*", RegexOptions.None, 1000)]
    private static partial Regex Digits();

    [GeneratedRegex(@"^\d{1,3}(?:,\d{3})+$", RegexOptions.None, 1000)]
    private static partial Regex Thousands();

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]", RegexOptions.None, 1000)]
    private static partial Regex Bracketed();
}

/// <summary>The numbers and names of a draft that its evidence does not state, as the draft writes them.</summary>
public sealed record UnsupportedClaims(IReadOnlyList<string> Numbers, IReadOnlyList<string> Names)
{
    public bool None => Numbers.Count == 0 && Names.Count == 0;
}
