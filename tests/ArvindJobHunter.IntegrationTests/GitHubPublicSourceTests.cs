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

    private static string Repo(string owner, string name, bool fork = false, int size = 120) =>
        $$"""{"name":"{{name}}","owner":{"login":"{{owner}}"},"description":"<b>Job</b> hunting assistant","homepage":"https://asha.dev","topics":["dotnet"],"license":{"spdx_id":"MIT"},"fork":{{(fork ? "true" : "false")}},"archived":false,"pushed_at":"2026-11-20T10:00:00Z","default_branch":"main","size":{{size}}}""";

    // Written by a Windows editor: the README starts with a byte-order mark.
    private static readonly string ReadmeBase64 = string.Join("\n", Chunk(Convert.ToBase64String(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("# Job hunter\n## Getting started\nRun it.")).ToArray())));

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
                Json($"[{Repo("asha-verma", "forked", fork: true)},{Repo("asha-verma", "job-hunter")},{Repo("bad owner", "x")},{Repo("asha-verma", "nothing-yet", size: 0)}]"),
            // GitHub's answer for the files of a repository without a commit.
            "/repos/asha-verma/nothing-yet/git/trees/main?recursive=1" => Json("""{"message":"Git Repository is empty."}""", HttpStatusCode.Conflict),
            "/repos/asha-verma/job-hunter/languages" => Json("""{"C#":7000,"TypeScript":2500}"""),
            "/repos/asha-verma/job-hunter/git/trees/main?recursive=1" =>
                Json("""{"tree":[{"path":"README.md","type":"blob"},{"path":"src","type":"tree"},{"path":"src/App.csproj","type":"blob"}],"truncated":false}"""),
            "/repos/asha-verma/job-hunter/readme" => Json($$"""{"path":"README.md","encoding":"base64","content":"{{ReadmeBase64.Replace("\n", "\\n")}}"}"""),
            "/repos/asha-verma/job-hunter/releases?per_page=1" => Json("[]"),
            "/repos/asha-verma/forked/languages" => Json("{}"),
            "/repos/asha-verma/forked/git/trees/main?recursive=1" => Json("""{"tree":[],"truncated":false}"""),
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
        Assert.Equal((true, true), (repo.FilesRead, repo.ReadmeRead));

        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(("https", "api.github.com"), (request.RequestUri!.Scheme, request.RequestUri.Host));
            Assert.Contains("ArvindJobHunter", request.Headers.UserAgent.ToString());
            Assert.Equal("2022-11-28", request.Headers.GetValues("X-GitHub-Api-Version").Single());
            Assert.Null(request.Headers.Authorization);
        });
        // A README that GitHub says does not exist is read: there is none, and that is no problem of the reading.
        var fork = result.Repositories[1];
        Assert.Equal(((string?)null, true, true), (fork.ReadmePath, fork.ReadmeRead, fork.FilesRead));
        Assert.DoesNotContain(result.Notes, note => note.Contains("asha-verma/forked"));
        // An empty repository has nothing to review: it is named once, and nothing of it is asked for.
        Assert.Contains("Left out because they are empty: asha-verma/nothing-yet.", result.Notes);
        Assert.DoesNotContain(handler.Requests, request => request.RequestUri!.AbsolutePath.StartsWith("/repos/asha-verma/nothing-yet"));
    }

    [Fact]
    public async Task AfterGitHubRefusesARequest_NothingMoreIsAsked_AndWhatWasNotReadIsMarkedAsNotRead()
    {
        var handler = new GitHub(request => request.RequestUri!.PathAndQuery switch
        {
            "/repos/asha-verma/job-hunter" => Json(Repo("asha-verma", "job-hunter")),
            "/repos/asha-verma/job-hunter/languages" => Json("""{"C#":7000}"""),
            "/repos/asha-verma/job-hunter/git/trees/main?recursive=1" => Json("""{"message":"API rate limit exceeded"}""", HttpStatusCode.Forbidden),
            _ => Json("[]")
        });
        var source = new GitHubPublicSource(new HttpClient(handler), NullLogger<GitHubPublicSource>.Instance);

        var result = await source.ReadAsync(new PortfolioRequest(null, [new RepositoryName("asha-verma", "job-hunter")], 6), CancellationToken.None);

        Assert.Equal(["/repos/asha-verma/job-hunter", "/repos/asha-verma/job-hunter/languages", "/repos/asha-verma/job-hunter/git/trees/main?recursive=1"],
            handler.Requests.Select(request => request.RequestUri!.PathAndQuery));
        var repo = Assert.Single(result.Repositories);
        Assert.Equal((false, false, (int?)null), (repo.FilesRead, repo.ReadmeRead, repo.Releases));
        Assert.Equal(7000, repo.Languages["C#"]);
        // One note for the refusal, not one for each part that was not asked for.
        var note = Assert.Single(result.Notes);
        Assert.StartsWith("GitHub answered 403 and refused to answer more. Without signing in it allows 60 requests an hour from one address", note);
    }

    [Fact]
    public async Task AListOfFilesInAnotherForm_IsNotTakenForAnEmptyRepository()
    {
        var handler = new GitHub(request => request.RequestUri!.PathAndQuery switch
        {
            "/repos/asha-verma/job-hunter" => Json(Repo("asha-verma", "job-hunter")),
            "/repos/asha-verma/job-hunter/git/trees/main?recursive=1" => Json("[]"),
            "/repos/asha-verma/job-hunter/readme" => Json("""{"message":"Not Found"}""", HttpStatusCode.NotFound),
            _ => Json("{}")
        });
        var source = new GitHubPublicSource(new HttpClient(handler), NullLogger<GitHubPublicSource>.Instance);

        var result = await source.ReadAsync(new PortfolioRequest(null, [new RepositoryName("asha-verma", "job-hunter")], 6), CancellationToken.None);

        var repo = Assert.Single(result.Repositories);
        Assert.Equal((false, true), (repo.FilesRead, repo.ReadmeRead));
        Assert.Contains("The files of asha-verma/job-hunter could not be read: GitHub gave an answer that could not be read.", result.Notes);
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
