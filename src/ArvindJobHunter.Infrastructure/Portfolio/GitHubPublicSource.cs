using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Infrastructure.Jobs;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Infrastructure.Portfolio;

/// <summary>
/// Reads public repositories from GitHub's REST API (<c>api.github.com</c>) without signing in. For each repository it
/// asks four things: its languages, the files of its default branch, its README and whether it has a release. Answers
/// are read with the limits of the job sources (<see cref="JobSourceHttp"/>): a fixed size and time, and a redirect only
/// to the same host over https. Names are checked before they become part of an address. Without signing in GitHub
/// allows 60 requests an hour from one address; a review of six repositories takes about 25.
/// </summary>
public sealed class GitHubPublicSource : IPortfolioSource
{
    public static readonly Uri ApiBase = new("https://api.github.com/");
    public const int MaxPaths = 5000;
    public const int MaxReadmeCharacters = 20000;
    private const int MaxDescriptionLength = 350;
    private const int MaxTopics = 20;

    private static readonly JobSourceOptions Limits = new JobSourceOptions
    {
        MaxResponseBytes = 8L * 1024 * 1024,
        RequestTimeoutSeconds = 20,
        MaxConcurrentRequests = 3
    }.Normalized();

    private readonly HttpClient http;
    private readonly ILogger<GitHubPublicSource> logger;

    public GitHubPublicSource(HttpClient http, ILogger<GitHubPublicSource> logger)
    {
        this.http = http;
        this.logger = logger;
        // GitHub refuses a request without a User-Agent; the version header pins the answer's form.
        if (http.DefaultRequestHeaders.UserAgent.Count == 0) http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ArvindJobHunter", "1.0"));
        if (http.DefaultRequestHeaders.Accept.Count == 0) http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        if (!http.DefaultRequestHeaders.Contains("X-GitHub-Api-Version")) http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    }

    public async Task<PortfolioSourceResult> ReadAsync(PortfolioRequest request, CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        var basics = new List<Basic>();

        foreach (var named in request.Repositories)
        {
            if (PortfolioReviewService.ParseRepository(named.FullName) is null)
            {
                notes.Add($"{named.FullName} is not a GitHub repository name, and was not asked for.");
                continue;
            }

            try
            {
                using var document = await GetAsync($"repos/{named.Owner}/{named.Name}", cancellationToken);
                if (Parse(document.RootElement) is { } basic) basics.Add(basic);
            }
            catch (JobSourceException ex)
            {
                notes.Add(Describe($"The repository {named.FullName}", ex));
            }
        }

        if (request.Username is { } user)
        {
            if (!PortfolioReviewService.IsUsername(user))
            {
                notes.Add($"{user} is not a GitHub account name, and was not asked for.");
            }
            else
            {
                try
                {
                    using var document = await GetAsync($"users/{user}/repos?type=owner&sort=pushed&per_page=100", cancellationToken);
                    var own = document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray().Select(Parse).OfType<Basic>().ToList() : [];
                    // The account's own work first: forks and archived repositories only when there is room.
                    basics.AddRange(own.OrderBy(repo => repo.IsFork || repo.IsArchived));
                    if (own.Count == 0) notes.Add($"The account {user} has no public repository.");
                }
                catch (JobSourceException ex)
                {
                    notes.Add(Describe($"The account {user}", ex));
                }
            }
        }

        var distinct = basics.DistinctBy(repo => repo.FullName, StringComparer.OrdinalIgnoreCase).ToList();
        var chosen = distinct.Take(Math.Max(1, request.MaxRepositories)).ToList();
        if (distinct.Count > chosen.Count)
            notes.Add($"{chosen.Count} of {distinct.Count} repositories were read: the ones you named, then your own, most recently changed first. Name others to read them instead.");

        var snapshots = new RepositorySnapshot?[chosen.Count];
        var problems = new List<string>?[chosen.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, chosen.Count), new ParallelOptions { MaxDegreeOfParallelism = Limits.MaxConcurrentRequests, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                var found = new List<string>();
                problems[index] = found;
                snapshots[index] = await DetailsAsync(chosen[index], found, token);
            });

        notes.AddRange(problems.OfType<List<string>>().SelectMany(list => list));
        return new PortfolioSourceResult(snapshots.OfType<RepositorySnapshot>().ToList(), notes);
    }

    private async Task<RepositorySnapshot> DetailsAsync(Basic repo, List<string> problems, CancellationToken cancellationToken)
    {
        var path = $"repos/{repo.Owner}/{repo.Name}";
        var languages = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        await TryAsync($"the languages of {repo.FullName}", problems, async () =>
        {
            using var document = await GetAsync($"{path}/languages", cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var language in document.RootElement.EnumerateObject().Take(50))
                if (language.Value.ValueKind == JsonValueKind.Number && language.Value.TryGetInt64(out var bytes) && bytes > 0 && language.Name.Length <= 60)
                    languages[language.Name] = bytes;
        });

        var paths = new List<string>();
        var truncated = false;
        if (repo.DefaultBranch is { } branch)
        {
            await TryAsync($"the files of {repo.FullName}", problems, async () =>
            {
                using var document = await GetAsync($"{path}/git/trees/{Uri.EscapeDataString(branch)}?recursive=1", cancellationToken);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return;
                truncated = root.TryGetProperty("truncated", out var flag) && flag.ValueKind == JsonValueKind.True;
                if (!root.TryGetProperty("tree", out var tree) || tree.ValueKind != JsonValueKind.Array) return;
                foreach (var entry in tree.EnumerateArray())
                {
                    if (JobSourceHttp.Text(entry, "type") != "blob" || JobSourceHttp.Text(entry, "path") is not { Length: > 0 and <= 400 } file) continue;
                    if (paths.Count == MaxPaths) { truncated = true; break; }
                    paths.Add(file);
                }
            });
        }

        string? readmePath = null, readme = null;
        try
        {
            using var document = await GetAsync($"{path}/readme", cancellationToken);
            readmePath = JobSourceHttp.Text(document.RootElement, "path");
            if (JobSourceHttp.Text(document.RootElement, "encoding") == "base64" && JobSourceHttp.Text(document.RootElement, "content") is { } content)
            {
                var text = Encoding.UTF8.GetString(Convert.FromBase64String(content.Replace("\n", "").Replace("\r", "")));
                readme = text.Length <= MaxReadmeCharacters ? text : text[..MaxReadmeCharacters];
            }
        }
        catch (JobSourceException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            // No README: that is what the scorecard looks for, not a problem of the reading.
        }
        catch (JobSourceException ex)
        {
            problems.Add(Describe($"The README of {repo.FullName}", ex));
        }
        catch (FormatException)
        {
            problems.Add($"The README of {repo.FullName} could not be decoded.");
        }

        int? releases = null;
        await TryAsync($"the releases of {repo.FullName}", problems, async () =>
        {
            using var document = await GetAsync($"{path}/releases?per_page=1", cancellationToken);
            releases = document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.GetArrayLength() : null;
        });

        return new RepositorySnapshot(repo.Owner, repo.Name, $"https://github.com/{repo.Owner}/{repo.Name}", repo.Description, repo.Homepage, repo.Topics, repo.License,
            repo.IsFork, repo.IsArchived, repo.PushedAt, repo.DefaultBranch, languages, paths, truncated, readmePath, readme, releases);
    }

    private async Task TryAsync(string what, List<string> problems, Func<Task> read)
    {
        try
        {
            await read();
        }
        catch (JobSourceException ex)
        {
            problems.Add(Describe(char.ToUpperInvariant(what[0]) + what[1..], ex));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An answer in a form that is not GitHub's: that part of the repository is not read, the rest is.
            logger.LogWarning(ex, "GitHub review: {What} gave an answer that could not be read", what);
            problems.Add($"{char.ToUpperInvariant(what[0]) + what[1..]} could not be read: GitHub gave an answer that could not be read.");
        }
    }

    private Task<JsonDocument> GetAsync(string relative, CancellationToken cancellationToken) =>
        JobSourceHttp.GetJsonAsync(http, new Uri(ApiBase, relative), Limits, cancellationToken);

    private string Describe(string what, JobSourceException ex)
    {
        logger.LogWarning(ex.InnerException, "GitHub review: {What} {Reason}", what, ex.Message);
        return ex.Status is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests
            ? $"{what} could not be read: GitHub answered {(int)ex.Status}. Without signing in, GitHub allows 60 requests an hour from one address, and that limit may be used up. Try again later."
            : $"{what} could not be read: GitHub {ex.Message}.";
    }

    /// <summary>The parts of a repository that the review uses. A repository whose names are not GitHub names is left out.</summary>
    private static Basic? Parse(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var name = JobSourceHttp.Text(item, "name");
        var owner = item.TryGetProperty("owner", out var ownerElement) ? JobSourceHttp.Text(ownerElement, "login") : null;
        if (owner is null || name is null || PortfolioReviewService.ParseRepository($"{owner}/{name}") is null) return null;
        var description = JobSourceHttp.Text(item, "description")?.Trim();
        var topics = item.TryGetProperty("topics", out var topicElement) && topicElement.ValueKind == JsonValueKind.Array
            ? topicElement.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!).Where(t => t.Length is > 0 and <= 50).Take(MaxTopics).ToList()
            : [];
        var license = item.TryGetProperty("license", out var licenseElement) && licenseElement.ValueKind == JsonValueKind.Object
            ? JobSourceHttp.Text(licenseElement, "spdx_id") is { } spdx && spdx != "NOASSERTION" ? spdx : JobSourceHttp.Text(licenseElement, "name")
            : null;
        DateTimeOffset? pushed = DateTimeOffset.TryParse(JobSourceHttp.Text(item, "pushed_at"), out var at) ? at : null;
        return new Basic(owner, name,
            string.IsNullOrEmpty(description) ? null : description.Length <= MaxDescriptionLength ? description : description[..MaxDescriptionLength],
            JobSourceHttp.WebAddress(JobSourceHttp.Text(item, "homepage")) is { Length: <= 300 } homepage ? homepage : null,
            topics, license,
            item.TryGetProperty("fork", out var fork) && fork.ValueKind == JsonValueKind.True,
            item.TryGetProperty("archived", out var archived) && archived.ValueKind == JsonValueKind.True,
            pushed,
            JobSourceHttp.Text(item, "default_branch") is { Length: > 0 and <= 250 } branch ? branch : null);
    }

    private sealed record Basic(string Owner, string Name, string? Description, string? Homepage, IReadOnlyList<string> Topics, string? License,
        bool IsFork, bool IsArchived, DateTimeOffset? PushedAt, string? DefaultBranch)
    {
        public string FullName => $"{Owner}/{Name}";
    }
}
