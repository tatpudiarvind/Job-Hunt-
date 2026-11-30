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
        var limit = new Limit();

        foreach (var named in request.Repositories)
        {
            if (PortfolioReviewService.ParseRepository(named.FullName) is null)
            {
                notes.Add($"{named.FullName} is not a GitHub repository name, and was not asked for.");
                continue;
            }

            try
            {
                using var document = await GetAsync($"repos/{named.Owner}/{named.Name}", limit, cancellationToken);
                if (Parse(document.RootElement) is { } basic) basics.Add(basic);
            }
            catch (LimitReachedException)
            {
                // Said once, below.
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
                    using var document = await GetAsync($"users/{user}/repos?type=owner&sort=pushed&per_page=100", limit, cancellationToken);
                    var own = document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray().Select(Parse).OfType<Basic>().ToList() : [];
                    // The account's own work first: forks and archived repositories only when there is room.
                    basics.AddRange(own.OrderBy(repo => repo.IsFork || repo.IsArchived));
                    if (own.Count == 0) notes.Add($"The account {user} has no public repository.");
                }
                catch (LimitReachedException)
                {
                    // Said once, below.
                }
                catch (JobSourceException ex)
                {
                    notes.Add(Describe($"The account {user}", ex));
                }
            }
        }

        var empty = basics.Where(repo => repo.IsEmpty).Select(repo => repo.FullName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (empty.Count > 0) notes.Add($"Left out because they are empty: {string.Join(", ", empty)}.");
        var distinct = basics.Where(repo => !repo.IsEmpty).DistinctBy(repo => repo.FullName, StringComparer.OrdinalIgnoreCase).ToList();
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
                snapshots[index] = await DetailsAsync(chosen[index], limit, found, token);
            });

        notes.AddRange(problems.OfType<List<string>>().SelectMany(list => list));
        if (limit.Status is { } refused)
            notes.Add($"GitHub answered {refused} and refused to answer more. Without signing in it allows 60 requests an hour from one address, and that limit may be used up. " +
                      "Nothing more was asked after that answer, so what was not read is missing from this review, and the checks that need it are marked as not checked. Try again later.");
        return new PortfolioSourceResult(snapshots.OfType<RepositorySnapshot>().ToList(), notes);
    }

    private async Task<RepositorySnapshot> DetailsAsync(Basic repo, Limit limit, List<string> problems, CancellationToken cancellationToken)
    {
        var path = $"repos/{repo.Owner}/{repo.Name}";
        var languages = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        await TryAsync($"the languages of {repo.FullName}", problems, async () =>
        {
            using var document = await GetAsync($"{path}/languages", limit, cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var language in document.RootElement.EnumerateObject().Take(50))
                if (language.Value.ValueKind == JsonValueKind.Number && language.Value.TryGetInt64(out var bytes) && bytes > 0 && language.Name.Length <= 60)
                    languages[language.Name] = bytes;
        });

        var paths = new List<string>();
        var truncated = false;
        var filesRead = false;
        if (repo.DefaultBranch is { } branch)
        {
            await TryAsync($"the files of {repo.FullName}", problems, async () =>
            {
                using var document = await GetAsync($"{path}/git/trees/{Uri.EscapeDataString(branch)}?recursive=1", limit, cancellationToken);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("tree", out var tree) || tree.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("The answer has no list of files.");
                truncated = root.TryGetProperty("truncated", out var flag) && flag.ValueKind == JsonValueKind.True;
                foreach (var entry in tree.EnumerateArray())
                {
                    if (JobSourceHttp.Text(entry, "type") != "blob" || JobSourceHttp.Text(entry, "path") is not { Length: > 0 and <= 400 } file) continue;
                    if (paths.Count == MaxPaths) { truncated = true; break; }
                    paths.Add(file);
                }

                filesRead = true;
            });
        }

        string? readmePath = null, readme = null;
        var readmeRead = false;
        try
        {
            using var document = await GetAsync($"{path}/readme", limit, cancellationToken);
            readmePath = JobSourceHttp.Text(document.RootElement, "path");
            if (JobSourceHttp.Text(document.RootElement, "encoding") == "base64" && JobSourceHttp.Text(document.RootElement, "content") is { } content)
            {
                var text = Encoding.UTF8.GetString(Convert.FromBase64String(content.Replace("\n", "").Replace("\r", ""))).TrimStart('\uFEFF');
                readme = text.Length <= MaxReadmeCharacters ? text : text[..MaxReadmeCharacters];
                readmeRead = true;
            }
            else
            {
                problems.Add($"The text of the README of {repo.FullName} was not given by GitHub.");
            }
        }
        catch (LimitReachedException)
        {
            // Said once, in the notes of the review.
        }
        catch (JobSourceException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            // No README: that is what the scorecard looks for, not a problem of the reading.
            readmeRead = true;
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
            using var document = await GetAsync($"{path}/releases?per_page=1", limit, cancellationToken);
            releases = document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.GetArrayLength() : null;
        });

        return new RepositorySnapshot(repo.Owner, repo.Name, $"https://github.com/{repo.Owner}/{repo.Name}", repo.Description, repo.Homepage, repo.Topics, repo.License,
            repo.IsFork, repo.IsArchived, repo.PushedAt, repo.DefaultBranch, languages, paths, truncated, readmePath, readme, releases, filesRead, readmeRead);
    }

    private async Task TryAsync(string what, List<string> problems, Func<Task> read)
    {
        try
        {
            await read();
        }
        catch (LimitReachedException)
        {
            // Said once, in the notes of the review.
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

    /// <summary>
    /// One request to GitHub. After GitHub has once answered 403 or 429, which without signing in mostly means that
    /// the hourly limit is used up, nothing more is asked: every further request would get the same answer.
    /// </summary>
    private async Task<JsonDocument> GetAsync(string relative, Limit limit, CancellationToken cancellationToken)
    {
        if (limit.Status is not null) throw new LimitReachedException();
        try
        {
            return await JobSourceHttp.GetJsonAsync(http, new Uri(ApiBase, relative), Limits, cancellationToken);
        }
        catch (JobSourceException ex) when (ex.Status is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            logger.LogWarning("GitHub review: GitHub answered {Status} to {Path}; nothing more is asked", (int)ex.Status!.Value, relative);
            limit.Refused((int)ex.Status!.Value);
            throw new LimitReachedException();
        }
    }

    private string Describe(string what, JobSourceException ex)
    {
        logger.LogWarning(ex.InnerException, "GitHub review: {What} {Reason}", what, ex.Message);
        return $"{what} could not be read: GitHub {ex.Message}.";
    }

    /// <summary>The first refusal of one review (403 or 429); null while GitHub answers.</summary>
    private sealed class Limit
    {
        private int status;

        public int? Status
        {
            get
            {
                var answered = Volatile.Read(ref status);
                return answered == 0 ? null : answered;
            }
        }

        public void Refused(int answered) => Interlocked.CompareExchange(ref status, answered, 0);
    }

    private sealed class LimitReachedException() : Exception("GitHub refused to answer more requests.");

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
            JobSourceHttp.Text(item, "default_branch") is { Length: > 0 and <= 250 } branch ? branch : null,
            item.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out var kilobytes) && kilobytes == 0);
    }

    /// <param name="IsEmpty">GitHub reports no content: a repository without a single commit, which has nothing to review.</param>
    private sealed record Basic(string Owner, string Name, string? Description, string? Homepage, IReadOnlyList<string> Topics, string? License,
        bool IsFork, bool IsArchived, DateTimeOffset? PushedAt, string? DefaultBranch, bool IsEmpty)
    {
        public string FullName => $"{Owner}/{Name}";
    }
}
