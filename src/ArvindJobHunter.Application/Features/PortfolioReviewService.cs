using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Reviews public GitHub repositories (plan 4.5). Each repository is scored by fixed rules on what its files show; the
/// skills its code evidences are proposed with that evidence, and become facts only when the user adds them, unverified.
/// Skills are read from the languages GitHub counts and from the names of files (a project file, a workflow), never from
/// what a README claims: README text is untrusted, and is only checked for headings and length.
/// </summary>
public sealed partial class PortfolioReviewService(
    IRepository<PortfolioReview> reviews,
    IPortfolioSource source,
    CandidateFactService facts,
    AuditService audit,
    ILogger<PortfolioReviewService> logger,
    TimeProvider? clock = null)
{
    public const int RulesVersion = 1;
    public const int MaxRepositories = 6;
    public const int MaxNamedRepositories = 10;
    public const int MaxReviewsKept = 10;
    public const string GitHubSource = "GITHUB";

    /// <summary>A language counts as evidenced by a repository from this share of its code.</summary>
    public const int MinimumLanguagePercent = 10;

    private const int MaxEvidencePerSkill = 5;
    private static readonly TimeSpan Quiet = TimeSpan.FromDays(365);

    // The languages GitHub counts that are not skills of their own: the files are counted by the rules below instead.
    private static readonly HashSet<string> NotSkills = new(StringComparer.OrdinalIgnoreCase) { "Dockerfile", "HCL", "Makefile", "Procfile", "Batchfile", "Roff", "Jupyter Notebook" };

    private static readonly (string Skill, Regex Path, string What)[] FileSkills =
    [
        (".NET", FileRegex(@"\.(csproj|fsproj|sln|slnx)$"), ".NET project file"),
        ("Angular", FileRegex(@"(^|/)angular\.json$"), "Angular workspace file"),
        ("Docker", FileRegex(@"(^|/)(Dockerfile|docker-compose\.ya?ml|compose\.ya?ml)$"), "Docker file"),
        ("GitHub Actions", FileRegex(@"^\.github/workflows/[^/]+\.ya?ml$"), "GitHub Actions workflow"),
        ("Terraform", FileRegex(@"\.tf$"), "Terraform file"),
        ("Kubernetes", FileRegex(@"(^|/)(k8s|kubernetes)/[^/]+\.ya?ml$|(^|/)Chart\.yaml$"), "Kubernetes manifest"),
        ("Bicep", FileRegex(@"\.bicep$"), "Bicep file"),
        ("Azure Pipelines", FileRegex(@"(^|/)azure-pipelines\.ya?ml$"), "Azure Pipelines definition"),
        ("GitLab CI", FileRegex(@"(^|/)\.gitlab-ci\.yml$"), "GitLab CI definition"),
        ("Maven", FileRegex(@"(^|/)pom\.xml$"), "Maven project file"),
        ("Gradle", FileRegex(@"(^|/)build\.gradle(\.kts)?$"), "Gradle build file"),
        ("Next.js", FileRegex(@"(^|/)next\.config\.(js|mjs|ts)$"), "Next.js configuration"),
        ("Playwright", FileRegex(@"(^|/)playwright\.config\.(ts|js|mjs)$"), "Playwright configuration"),
        ("Jest", FileRegex(@"(^|/)jest\.config\.(js|ts|mjs|cjs)$"), "Jest configuration"),
        ("Flutter", FileRegex(@"(^|/)pubspec\.yaml$"), "Flutter project file")
    ];

    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    public async Task<IReadOnlyList<PortfolioReview>> ListAsync(CancellationToken cancellationToken) =>
        (await reviews.ListAsync(cancellationToken)).OrderByDescending(review => review.CreatedAt).ToList();

    public Task<PortfolioReview?> GetAsync(Guid id, CancellationToken cancellationToken) => reviews.GetAsync(id, cancellationToken);

    /// <summary>A GitHub account name: letters, digits and single hyphens between them, at most 39 characters.</summary>
    public static bool IsUsername(string? value) => value is not null && Username().IsMatch(value);

    /// <summary>"owner/name", or the repository's address on github.com; null for anything else.</summary>
    public static RepositoryName? ParseRepository(string? value)
    {
        var text = value?.Trim() ?? "";
        if (Uri.TryCreate(text, UriKind.Absolute, out var address))
        {
            if (address.Scheme != Uri.UriSchemeHttps || !string.Equals(address.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return null;
            text = address.AbsolutePath;
        }

        var parts = text.Trim('/').Split('/');
        if (parts.Length != 2) return null;
        var name = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        return IsUsername(parts[0]) && RepositoryPart().IsMatch(name) && name is not ("." or "..") ? new RepositoryName(parts[0], name) : null;
    }

    /// <summary>
    /// Reads the repositories, scores them, proposes skills and stores the review. Nothing becomes a fact here.
    /// </summary>
    /// <exception cref="ArgumentException">No account and no repository, or one that is not a GitHub name.</exception>
    public async Task<PortfolioReview> ReviewAsync(string? username, IReadOnlyList<string>? repositories, Guid userId, CancellationToken cancellationToken)
    {
        var account = string.IsNullOrWhiteSpace(username) ? null : username.Trim().TrimStart('@');
        if (account is not null && !IsUsername(account)) throw new ArgumentException($"“{username}” is not a GitHub account name.");
        var given = (repositories ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
        if (given.Count > MaxNamedRepositories) throw new ArgumentException($"Name at most {MaxNamedRepositories} repositories.");
        var named = new List<RepositoryName>();
        foreach (var value in given)
        {
            var parsed = ParseRepository(value) ?? throw new ArgumentException($"“{value}” is not a GitHub repository. Write owner/name or its github.com address.");
            if (!named.Any(known => string.Equals(known.FullName, parsed.FullName, StringComparison.OrdinalIgnoreCase))) named.Add(parsed);
        }

        if (account is null && named.Count == 0) throw new ArgumentException("Enter a GitHub account, or at least one repository.");

        var read = await source.ReadAsync(new PortfolioRequest(account, named, Math.Max(MaxRepositories, named.Count)), cancellationToken);
        var all = await facts.ListAsync(cancellationToken);
        var repos = read.Repositories.Select(repository => Review(repository, Now)).ToList();
        var skills = Proposals(read.Repositories, all);
        var notes = read.Notes.ToList();
        if (read.Repositories.Count == 0) notes.Add("No public repository could be read, so there is nothing to review.");
        else notes.Add("Owning a repository does not show that you wrote all of it, and a language in it is not yet a professional skill: each skill below is only a proposal until you add it and verify it.");
        if (repos.Any(repo => !repo.IsComplete()))
            notes.Add("Some checks could not be made, because GitHub did not answer for part of a repository. Such a repository is scored on the checks that could be made, and is left out of the order to pin.");

        var review = new PortfolioReview(Guid.NewGuid(), Now, account, repos, skills, PinOrder(repos), notes, RulesVersion);
        await reviews.UpsertAsync(review, cancellationToken);
        await TrimAsync(cancellationToken);

        logger.LogInformation("Portfolio review {ReviewId}: {Repositories} repositories read, {Skills} skills proposed", review.Id, repos.Count, skills.Count(s => s.Status == SkillProposal.Proposed));
        await audit.RecordAsync(userId, "PORTFOLIO_REVIEW_CREATED", "PortfolioReview", review.Id.ToString(), "SUCCESS",
            $"{(account is null ? "named repositories" : $"github.com/{account}")}: {repos.Count} repositories read from GitHub's public API; " +
            $"{skills.Count(s => s.Status == SkillProposal.Proposed)} skill(s) proposed; no fact was added", cancellationToken);
        return review;
    }

    /// <summary>
    /// Adds a proposed skill as a fact read from GitHub. It is unverified, like every fact read from a source, and
    /// records the repositories that show it as its sources. Null when the review is not found.
    /// </summary>
    /// <exception cref="KeyNotFoundException">The review proposes no such skill.</exception>
    /// <exception cref="InvalidOperationException">The skill is already a fact.</exception>
    public async Task<(PortfolioReview Review, CandidateFact Fact)?> AddSkillAsync(Guid reviewId, string proposalId, Guid userId, CancellationToken cancellationToken)
    {
        var review = await reviews.GetAsync(reviewId, cancellationToken);
        if (review is null) return null;
        var proposal = review.Skills.FirstOrDefault(skill => skill.Id == proposalId) ?? throw new KeyNotFoundException($"The review proposes no skill {proposalId}.");
        if (proposal.Status != SkillProposal.Proposed) throw new InvalidOperationException($"“{proposal.Name}” is already on your profile.");
        // Checked again: it may have been added on the Profile page since the review.
        var existing = (await facts.ListAsync(cancellationToken)).FirstOrDefault(fact => SameSkill(fact, proposal.Name));
        if (existing is not null) throw new InvalidOperationException($"“{existing.Name}” is already on your profile.");

        var fact = await facts.AddImportedAsync("SKILL", proposal.Name, proposal.Name, GitHubSource, Provenance(proposal.Evidence[0]), userId, cancellationToken);
        foreach (var more in proposal.Evidence.Skip(1))
        {
            fact = await facts.AddSourceAsync(fact.Id, Provenance(more), userId, cancellationToken) ?? fact;
        }

        var updated = review.WithSkillAdded(proposalId, fact.Id);
        await reviews.UpsertAsync(updated, cancellationToken);
        return (updated, fact);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var deleted = await reviews.DeleteAsync(id, cancellationToken);
        if (deleted) await audit.RecordAsync(userId, "PORTFOLIO_REVIEW_DELETED", "PortfolioReview", id.ToString(), "SUCCESS", null, cancellationToken);
        return deleted;
    }

    // ---- Scorecard -----------------------------------------------------------------------------------------

    internal static RepositoryReview Review(RepositorySnapshot r, DateTimeOffset now)
    {
        var readme = r.Readme ?? "";
        var prose = Prose(readme);
        var setup = SetupHeading(readme);
        // A check that needs the file list or the README's text is made only when GitHub answered for it.
        bool? Files(bool found) => r.FilesRead ? found : null;
        bool? Text(bool found) => r.ReadmeRead ? found : null;
        var licence = r.License ?? FirstPath(r, LicencePath());
        var checks = new List<RepositoryCheck>
        {
            new("readme", "A README", r.ReadmePath is not null ? true : Text(false), r.ReadmePath),
            new("purpose", "The README says what the project is for", Text(prose.Length >= 300), prose.Length >= 300 ? Shorten(prose, 120) : null),
            new("setup", "Setup or usage instructions", Text(setup is not null), setup),
            new("tests", "Tests", Files(FirstPath(r, TestPath()) is not null), Count(r, TestPath())),
            new("ci", "Automated builds (CI)", Files(FirstPath(r, CiPath()) is not null), FirstPath(r, CiPath())),
            new("licence", "A licence", licence is not null ? true : Files(false), licence),
            new("docs", "Documentation beyond the README", Files(FirstPath(r, DocsPath()) is not null), FirstPath(r, DocsPath())),
            new("deploy", "Container or deployment files", Files(FirstPath(r, DeployPath()) is not null), FirstPath(r, DeployPath())),
            new("demo", "A demo or homepage address", r.Homepage is not null, r.Homepage),
            new("description", "A short description", !string.IsNullOrWhiteSpace(r.Description), r.Description),
            new("topics", "Topics", r.Topics.Count > 0, r.Topics.Count > 0 ? string.Join(", ", r.Topics) : null)
        };
        if (r.Releases is { } releases) checks.Add(new("releases", "Published releases", releases > 0, releases > 0 ? "Has published releases" : null));

        var gaps = checks.Where(check => check.Passed == false).Select(check => GapText[check.Key]).ToList();
        var notMade = checks.Where(check => check.Passed is null).Select(check => char.ToLowerInvariant(check.Label[0]) + check.Label[1..]).ToList();
        if (notMade.Count > 0)
            gaps.Add($"Not checked, because GitHub did not answer for that part of the repository: {string.Join(", ", notMade)}. Review again later to check them.");
        if (r.PathsTruncated) gaps.Add("The repository has more files than were read, so a check may have missed a file.");
        if (r.PushedAt is { } pushed && now - pushed > Quiet)
            gaps.Add($"Last changed on {pushed.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}. Little recent activity says nothing about skill; if the project is finished, say so in the README.");
        if (r.IsFork) gaps.Add("A fork: only your own changes in it are your work. Say in the README what you added.");
        if (r.IsArchived) gaps.Add("Archived on GitHub.");

        var total = r.Languages.Values.Sum();
        var languages = total == 0 ? [] : r.Languages.OrderByDescending(pair => pair.Value)
            .Select(pair => new LanguageShare(pair.Key, (int)Math.Round(pair.Value * 100.0 / total))).Where(share => share.Percent > 0).Take(8).ToList();
        var made = checks.Where(check => check.Passed is not null).ToList();
        var score = made.Count == 0 ? 0 : (int)Math.Round(made.Count(check => check.Passed == true) * 100.0 / made.Count);
        return new RepositoryReview(r.FullName, r.HtmlUrl, r.DefaultBranch, r.Description, r.Homepage, r.Topics, r.IsFork, r.IsArchived, r.PushedAt, languages, checks, score, gaps);
    }

    private static readonly IReadOnlyDictionary<string, string> GapText = new Dictionary<string, string>
    {
        ["readme"] = "No README: it is the first thing a visitor reads.",
        ["purpose"] = "Say in the README, in a few sentences, what the project does and why.",
        ["setup"] = "Add a Getting started or Usage section, so that others can run it.",
        ["tests"] = "No tests were found. Tests show how you work.",
        ["ci"] = "No automated build was found (for example a workflow in .github/workflows).",
        ["licence"] = "No licence: without one, others may not reuse the code.",
        ["docs"] = "No documentation besides the README (for example a docs folder or an architecture note).",
        ["deploy"] = "No Dockerfile or deployment files.",
        ["demo"] = "No demo or homepage address in the repository's settings.",
        ["description"] = "No description in the repository's settings.",
        ["topics"] = "No topics: they help people find the project.",
        ["releases"] = "No release has been published."
    };

    /// <summary>
    /// The order to pin: own, active repositories with the best scorecard first. A repository with a check that could
    /// not be made is left out: its score is not comparable with the others.
    /// </summary>
    private static IReadOnlyList<string> PinOrder(IReadOnlyList<RepositoryReview> repos) =>
        repos.Where(repo => !repo.IsFork && !repo.IsArchived && repo.IsComplete())
            .OrderByDescending(repo => repo.Score).ThenByDescending(repo => repo.PushedAt)
            .Take(6).Select(repo => repo.FullName).ToList();

    // ---- Skills: from languages and file names only --------------------------------------------------------

    internal static IReadOnlyList<SkillProposal> Proposals(IReadOnlyList<RepositorySnapshot> repositories, IReadOnlyList<CandidateFact> known)
    {
        var found = new List<(string Skill, SkillEvidence Evidence)>();
        foreach (var r in repositories)
        {
            var total = r.Languages.Values.Sum();
            foreach (var (language, bytes) in r.Languages.OrderByDescending(pair => pair.Value))
            {
                var percent = total == 0 ? 0 : (int)Math.Round(bytes * 100.0 / total);
                if (percent >= MinimumLanguagePercent && !NotSkills.Contains(language))
                    found.Add((language, new SkillEvidence(r.FullName, r.HtmlUrl, $"{language}: {percent}% of the code, as GitHub counts it", null)));
            }

            foreach (var (skill, pattern, what) in FileSkills)
            {
                var path = r.Paths.FirstOrDefault(candidate => pattern.IsMatch(candidate));
                if (path is not null) found.Add((skill, new SkillEvidence(r.FullName, r.HtmlUrl, $"{what}: {path}", path)));
            }
        }

        var proposals = new List<SkillProposal>();
        foreach (var group in found.GroupBy(entry => entry.Skill, StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(group => group.Select(entry => entry.Evidence.Repository).Distinct().Count()).ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            var evidence = group.Select(entry => entry.Evidence).DistinctBy(e => (e.Repository, e.What)).Take(MaxEvidencePerSkill).ToList();
            var fact = known.Where(candidate => SameSkill(candidate, group.Key)).OrderByDescending(candidate => candidate.IsTrusted()).FirstOrDefault();
            var status = fact is null ? SkillProposal.Proposed : fact.IsTrusted() ? SkillProposal.Verified : SkillProposal.OnProfile;
            proposals.Add(new SkillProposal($"s{proposals.Count + 1}", group.Key, evidence, status, fact?.Id));
        }

        return proposals;
    }

    private static bool SameSkill(CandidateFact fact, string skill) =>
        string.Equals(fact.FactType, "SKILL", StringComparison.OrdinalIgnoreCase)
        && (fact.Matches("SKILL", skill) || SimilarFacts.Similar(fact.Name, skill));

    /// <summary>
    /// Where a skill was seen, as the evidence of a fact: the repository as the document, the file as its place, and
    /// what shows it as the excerpt. The hash identifies that piece of evidence, so it is recorded once.
    /// </summary>
    private FactProvenance Provenance(SkillEvidence evidence) =>
        FactProvenance.Create($"github.com/{evidence.Repository}", Sha256($"{evidence.Url}\n{evidence.What}\n{evidence.Path}"), evidence.Path, null,
            evidence.What, FactProvenance.Heuristic, null, null, Now);

    // ---- Shared --------------------------------------------------------------------------------------------

    private async Task TrimAsync(CancellationToken cancellationToken)
    {
        var old = (await reviews.ListAsync(cancellationToken)).OrderByDescending(review => review.CreatedAt).Skip(MaxReviewsKept).ToList();
        foreach (var review in old) await reviews.DeleteAsync(review.Id, cancellationToken);
    }

    private static string? FirstPath(RepositorySnapshot r, Regex pattern) => r.Paths.FirstOrDefault(path => pattern.IsMatch(path));

    private static string? Count(RepositorySnapshot r, Regex pattern)
    {
        var matching = r.Paths.Where(path => pattern.IsMatch(path)).ToList();
        return matching.Count == 0 ? null : matching.Count == 1 ? matching[0] : $"{matching[0]} and {matching.Count - 1} more";
    }

    /// <summary>The README without code, images, badges and markup: what a reader reads.</summary>
    private static string Prose(string readme)
    {
        var text = CodeBlock().Replace(readme.TrimStart('\uFEFF'), " ");
        text = Image().Replace(text, " ");
        text = Link().Replace(text, "$1");
        text = Markup().Replace(text, " ");
        return Spaces().Replace(text, " ").Trim();
    }

    private static string? SetupHeading(string readme) =>
        readme.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith('#')).Select(line => line.TrimStart('#').Trim())
            .FirstOrDefault(heading => SetupWords().IsMatch(heading)) is { } found ? Shorten(found, 80) : null;

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

    private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static Regex FileRegex(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Username();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,100}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPart();

    [GeneratedRegex(@"(^|/)(tests?|__tests__|specs?)/|\.(spec|test)\.[cm]?[jt]sx?$|(^|/)[^/]*\.Tests?/|Tests?\.cs$|_test\.(go|py)$|(^|/)test_[^/]*\.py$|Test\.(java|kt)$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex TestPath();

    [GeneratedRegex(@"^\.github/workflows/[^/]+\.ya?ml$|^\.gitlab-ci\.yml$|^azure-pipelines\.ya?ml$|^\.circleci/config\.ya?ml$|^Jenkinsfile$|^\.travis\.yml$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex CiPath();

    [GeneratedRegex(@"^(LICEN[CS]E|COPYING)(\.[A-Za-z]+)?$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex LicencePath();

    [GeneratedRegex(@"^docs?/|^(CONTRIBUTING|ARCHITECTURE|CHANGELOG)\.md$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex DocsPath();

    [GeneratedRegex(@"(^|/)(Dockerfile|docker-compose\.ya?ml|compose\.ya?ml|Procfile|Chart\.yaml|vercel\.json|netlify\.toml)$|\.(tf|bicep)$|(^|/)(k8s|kubernetes|helm|charts)/", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex DeployPath();

    // A heading that says how to install or start the project: "Getting started", "Installation", "Usage", "Run it locally",
    // "Run the app", "Build and run". Not any heading that has such a word somewhere in it ("Build status").
    [GeneratedRegex(@"\b(install|installation|set ?up|getting started|quick ?start|usage|prerequisites|how to (run|use|build)|run(ning)? (it )?locally)\b|^(run|start|build)(\s+(it|the|and|locally|from|with)\b.*)?$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SetupWords();

    [GeneratedRegex(@"```.*?```|~~~.*?~~~", RegexOptions.Singleline, 1000)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)|<img[^>]*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Image();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.None, 1000)]
    private static partial Regex Link();

    [GeneratedRegex(@"<[^>]+>|^[ \t]*#+|[*_`>|]", RegexOptions.Multiline, 1000)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)]
    private static partial Regex Spaces();
}
