using System.Collections.Concurrent;
using System.Net;
using System.Text;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Portfolio;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>The GitHub source against a GitHub that the test plays: only api.github.com is asked, and only to read.</summary>
public sealed class GitHubPublicSourceTests
{
    private sealed class GitHub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string Repo(string owner, string name, bool fork = false) =>
        $$"""{"name":"{{name}}","owner":{"login":"{{owner}}"},"description":"<b>Job</b> hunting assistant","homepage":"https://asha.dev","topics":["dotnet"],"license":{"spdx_id":"MIT"},"fork":{{(fork ? "true" : "false")}},"archived":false,"pushed_at":"2026-11-20T10:00:00Z","default_branch":"main"}""";

    private static readonly string ReadmeBase64 = string.Join("\n", Chunk(Convert.ToBase64String(Encoding.UTF8.GetBytes("# Job hunter\n## Getting started\nRun it."))));

    private static IEnumerable<string> Chunk(string text)
    {
        for (var i = 0; i < text.Length; i += 20) yield return text.Substring(i, Math.Min(20, text.Length - i));
    }

    private static HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.PathAndQuery;
        return path switch
        {
            "/users/asha-verma/repos?type=owner&sort=pushed&per_page=100" =>
                Json($"[{Repo("asha-verma", "forked", fork: true)},{Repo("asha-verma", "job-hunter")},{Repo("bad owner", "x")}]"),
            "/repos/asha-verma/job-hunter/languages" => Json("""{"C#":7000,"TypeScript":2500}"""),
            "/repos/asha-verma/job-hunter/git/trees/main?recursive=1" =>
                Json("""{"tree":[{"path":"README.md","type":"blob"},{"path":"src","type":"tree"},{"path":"src/App.csproj","type":"blob"}],"truncated":false}"""),
            "/repos/asha-verma/job-hunter/readme" => Json($$"""{"path":"README.md","encoding":"base64","content":"{{ReadmeBase64.Replace("\n", "\\n")}}"}"""),
            "/repos/asha-verma/job-hunter/releases?per_page=1" => Json("[]"),
            "/repos/asha-verma/forked/languages" => Json("""{"message":"API rate limit exceeded"}""", HttpStatusCode.Forbidden),
            "/repos/asha-verma/forked/readme" => Json("""{"message":"Not Found"}""", HttpStatusCode.NotFound),
            "/repos/asha-verma/moved" => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://elsewhere.example.net/asha-verma/moved") } },
            _ when path.StartsWith("/repos/asha-verma/forked/") => Json("[]"),
            _ => Json("""{"message":"Not Found"}""", HttpStatusCode.NotFound)
        };
    }

    private static (GitHubPublicSource Source, GitHub Handler) Create()
    {
        var handler = new GitHub(Answer);
        return (new GitHubPublicSource(new HttpClient(handler), NullLogger<GitHubPublicSource>.Instance), handler);
    }

    [Fact]
    public async Task ReadsAnAccountsOwnRepositoriesFirst_FromGitHubsPublicApiOnly_WithTheHeadersGitHubAsksFor()
    {
        var (source, handler) = Create();

        var result = await source.ReadAsync(new PortfolioRequest("asha-verma", [], 6), CancellationToken.None);

        Assert.Equal(["asha-verma/job-hunter", "asha-verma/forked"], result.Repositories.Select(r => r.FullName));
        var repo = result.Repositories[0];
        Assert.Equal(("https://github.com/asha-verma/job-hunter", "<b>Job</b> hunting assistant", "https://asha.dev", "MIT", "main"),
            (repo.HtmlUrl, repo.Description, repo.Homepage, repo.License, repo.DefaultBranch));
        Assert.Equal(7000, repo.Languages["C#"]);
        Assert.Equal(["README.md", "src/App.csproj"], repo.Paths);
        Assert.Equal(("README.md", "# Job hunter\n## Getting started\nRun it."), (repo.ReadmePath, repo.Readme));
        Assert.Equal(0, repo.Releases);

        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(("https", "api.github.com"), (request.RequestUri!.Scheme, request.RequestUri.Host));
            Assert.Contains("ArvindJobHunter", request.Headers.UserAgent.ToString());
            Assert.Equal("2022-11-28", request.Headers.GetValues("X-GitHub-Api-Version").Single());
            Assert.Null(request.Headers.Authorization);
        });
        // The fork could be read only in part, and the note says why: without signing in, the hourly limit is small.
        Assert.Contains(result.Notes, note => note.StartsWith("The languages of asha-verma/forked could not be read: GitHub answered 403.") && note.Contains("60 requests an hour"));
        Assert.Null(result.Repositories[1].ReadmePath);
        Assert.DoesNotContain(result.Notes, note => note.Contains("README of asha-verma/forked"));
    }

    [Fact]
    public async Task ANamedRepositoryThatCannotBeRead_IsANote_AndARedirectToAnotherHostIsNotFollowed()
    {
        var (source, handler) = Create();

        var result = await source.ReadAsync(new PortfolioRequest(null, [new RepositoryName("asha-verma", "missing"), new RepositoryName("asha-verma", "moved")], 6), CancellationToken.None);

        Assert.Empty(result.Repositories);
        Assert.Equal(
        [
            "The repository asha-verma/missing could not be read: GitHub was not found (404).",
            "The repository asha-verma/moved could not be read: GitHub redirected to another address (elsewhere.example.net), which was not followed."
        ], result.Notes);
        Assert.DoesNotContain(handler.Requests, request => request.RequestUri!.Host != "api.github.com");
    }

    [Fact]
    public async Task ANameThatIsNotAGitHubName_IsNeverPutIntoAnAddress()
    {
        var (source, handler) = Create();

        var result = await source.ReadAsync(new PortfolioRequest("../admin", [new RepositoryName("asha-verma", ".."), new RepositoryName("a/b", "c")], 6), CancellationToken.None);

        Assert.Empty(handler.Requests);
        Assert.Empty(result.Repositories);
        Assert.Equal(3, result.Notes.Count);
    }
}
