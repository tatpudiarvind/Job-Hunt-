using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>The GitHub review through the API, with a GitHub the test plays: proposals out, and a fact only when the user adds one, unverified.</summary>
public sealed class PortfolioReviewApiTests
{
    private static readonly RepositorySnapshot JobHunter = new("asha-verma", "job-hunter", "https://github.com/asha-verma/job-hunter", "Job hunting assistant", null, [], "MIT",
        false, false, DateTimeOffset.UtcNow.AddDays(-2), "main", new Dictionary<string, long> { ["C#"] = 9000, ["TypeScript"] = 1000 },
        ["README.md", "src/Api/Api.csproj", ".github/workflows/ci.yml"], false, "README.md", "# Job hunter", 0);

    [Fact]
    public async Task AReview_ProposesSkills_AndAnAddedSkillIsAnUnverifiedFactThatMatchingDoesNotUse()
    {
        using var factory = new PortfolioApiFactory();
        var client = await SignedInClientAsync(factory);

        var created = await client.PostAsJsonAsync("/api/portfolio-reviews", new { username = "asha-verma" });

        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        var review = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = review.GetProperty("id").GetGuid();
        Assert.Equal("asha-verma", Assert.Single(factory.Source.Requests).Username);
        var repo = Assert.Single(review.GetProperty("repositories").EnumerateArray());
        Assert.Equal("asha-verma/job-hunter", repo.GetProperty("fullName").GetString());
        var skills = review.GetProperty("skills").EnumerateArray().ToList();
        Assert.Equal([".NET", "C#", "GitHub Actions", "TypeScript"], skills.Select(s => s.GetProperty("name").GetString()!));
        Assert.All(skills, s => Assert.Equal("PROPOSED", s.GetProperty("status").GetString()));
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).EnumerateArray());

        var csharp = skills.Single(s => s.GetProperty("name").GetString() == "C#").GetProperty("id").GetString();
        var added = await client.PostAsync($"/api/portfolio-reviews/{id}/skills/{csharp}/add", null);

        Assert.True(added.IsSuccessStatusCode, await added.Content.ReadAsStringAsync());
        var body = await added.Content.ReadFromJsonAsync<JsonElement>();
        var fact = body.GetProperty("fact");
        Assert.Equal(("C#", "GITHUB", false, true), (fact.GetProperty("name").GetString(), fact.GetProperty("sourceType").GetString(), fact.GetProperty("isVerified").GetBoolean(), fact.GetProperty("needsReview").GetBoolean()));
        Assert.Equal("github.com/asha-verma/job-hunter", Assert.Single(fact.GetProperty("provenance").EnumerateArray()).GetProperty("documentName").GetString());
        Assert.Equal("ADDED", body.GetProperty("review").GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("id").GetString() == csharp).GetProperty("status").GetString());
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal((0, 1), (dashboard.GetProperty("verifiedFacts").GetInt32(), dashboard.GetProperty("factsNeedingReview").GetInt32()));

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/portfolio-reviews/{id}/skills/{csharp}/add", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/portfolio-reviews/{id}/skills/s99/add", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/portfolio-reviews/{Guid.NewGuid()}/skills/{csharp}/add", null)).StatusCode);
        var actions = (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray().Select(e => e.GetProperty("action").GetString()).ToList();
        Assert.Contains("PORTFOLIO_REVIEW_CREATED", actions);
        Assert.DoesNotContain("FACT_VERIFIED", actions);

        // A backup holds the reviews.
        var export = await client.GetAsync("/api/data/export");
        using (var zip = new ZipArchive(new MemoryStream(await export.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read))
            Assert.Contains(zip.Entries, entry => entry.FullName == "portfolio-reviews.json");

        Assert.Equal(id, Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/portfolio-reviews")).EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/portfolio-reviews/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/portfolio-reviews/{id}")).StatusCode);
    }

    [Fact]
    public async Task OnlyGitHubNames_AreAskedFor_AndTheReviewNeedsASignedInUser()
    {
        using var factory = new PortfolioApiFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsJsonAsync("/api/portfolio-reviews", new { username = "asha-verma" })).StatusCode);
        var client = await SignedInClientAsync(factory);

        var badName = await client.PostAsJsonAsync("/api/portfolio-reviews", new { username = "../admin" });
        var otherHost = await client.PostAsJsonAsync("/api/portfolio-reviews", new { repositories = new[] { "https://gitlab.com/asha/job-hunter" } });
        var nothing = await client.PostAsJsonAsync("/api/portfolio-reviews", new { username = " " });

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest], new[] { badName.StatusCode, otherHost.StatusCode, nothing.StatusCode });
        Assert.Contains("is not a GitHub account name", await badName.Content.ReadAsStringAsync());
        Assert.Empty(factory.Source.Requests);
    }

    private static async Task<HttpClient> SignedInClientAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        (await client.PostAsJsonAsync("/api/auth/setup", credentials)).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        return client;
    }

    private sealed class FakeGitHub : IPortfolioSource
    {
        public List<PortfolioRequest> Requests { get; } = [];

        public Task<PortfolioSourceResult> ReadAsync(PortfolioRequest request, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(request);
            return Task.FromResult(new PortfolioSourceResult([JobHunter], []));
        }
    }

    private sealed class PortfolioApiFactory : WebApplicationFactory<Program>
    {
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-portfolio-api-tests-{Guid.NewGuid():N}");

        public FakeGitHub Source { get; } = new();

        public PortfolioApiFactory()
        {
            Environment.SetEnvironmentVariable("Storage__DataDirectory", dataDirectory);
            Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPortfolioSource>();
                services.AddSingleton<IPortfolioSource>(Source);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("Storage__DataDirectory", null);
            Environment.SetEnvironmentVariable("Runtime__Mode", null);
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", null);
            if (Directory.Exists(dataDirectory)) { try { Directory.Delete(dataDirectory, true); } catch { /* best effort */ } }
        }
    }
}
