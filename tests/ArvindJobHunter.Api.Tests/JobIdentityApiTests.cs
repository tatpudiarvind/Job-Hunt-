using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// Phase 2, step 2.6, through the running API: a job is stored with a web address or none, a posting is one job,
/// and a job that a search found says where its posting stands at its source.
/// </summary>
public sealed class JobIdentityApiTests
{
    private static readonly string[] Skills = ["C#", "Azure", "Docker"];

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("jobs.example.com/1")]
    [InlineData("ftp://jobs.example.com/1")]
    public async Task AnAddressThatIsNoWebAddress_IsRefused_AndNoJobIsStored(string url)
    {
        using var factory = new IdentityApiFactory();
        var client = await SignedInClientAsync(factory);

        var refused = await client.PostAsJsonAsync("/api/jobs", Job(url));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var errors = (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(Domain.Entities.Job.InvalidUrlMessage, errors.GetProperty("url")[0].GetString());
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/jobs")).EnumerateArray());
    }

    [Fact]
    public async Task APostingThatIsOneOfTheUsersJobsAlready_IsNotAddedAgain_AndTheAnswerNamesTheJob()
    {
        using var factory = new IdentityApiFactory();
        var client = await SignedInClientAsync(factory);

        var created = await client.PostAsJsonAsync("/api/jobs", Job("https://careers.example.com/jobs/1"));
        // The same posting, by an address that differs only in what does not name it.
        var again = await client.PostAsJsonAsync("/api/jobs", Job("http://CAREERS.example.com/jobs/1/?utm_source=linkedin#apply"));
        // Two jobs without an address are two jobs: nothing tells that they are one posting.
        var withoutAddress = await client.PostAsJsonAsync("/api/jobs", Job(null));
        var alsoWithout = await client.PostAsJsonAsync("/api/jobs", Job("  "));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var problem = await again.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("This posting is one of your jobs already", problem.GetProperty("title").GetString());
        Assert.Equal("You already have this posting as a job: Backend Engineer at Contoso GmbH.", problem.GetProperty("detail").GetString());
        Assert.Equal(id, problem.GetProperty("existingJobId").GetGuid());
        Assert.Equal(HttpStatusCode.Created, withoutAddress.StatusCode);
        Assert.Equal(HttpStatusCode.Created, alsoWithout.StatusCode);
        Assert.Equal(3, (await client.GetFromJsonAsync<JsonElement>("/api/jobs")).GetArrayLength());
    }

    [Fact]
    public async Task AJobThatASearchFound_SaysWhereItsPostingStands_AndItsDateCountsForTheFitScore()
    {
        var posted = DateTimeOffset.UtcNow.AddDays(-3).AddHours(-1);
        var listed = true;
        var source = new BoardSource(() => listed
            ? [new DiscoveredJobPosting("contoso/1", "Backend Engineer", "Contoso GmbH", "Berlin, Germany", "Board", "https://boards.example.com/contoso/jobs/1", "C#, Azure and Docker. Hybrid working.", [], posted)]
            : []);
        using var factory = new IdentityApiFactory(source);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, Skills);

        (await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 10 })).EnsureSuccessStatusCode();
        var job = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/jobs")).EnumerateArray());

        Assert.Equal("contoso/1", job.GetProperty("externalId").GetString());
        Assert.Equal(posted, job.GetProperty("postedAt").GetDateTimeOffset());
        Assert.Equal(job.GetProperty("lastSeenAt").GetDateTimeOffset(), job.GetProperty("lastCheckedAt").GetDateTimeOffset());
        // The date of the posting is part of the fit score: posted three days ago.
        var analysed = await client.PostAsync($"/api/jobs/{job.GetProperty("id").GetGuid()}/analyze", null);
        Assert.True(analysed.IsSuccessStatusCode, await analysed.Content.ReadAsStringAsync());
        var analysedJob = (await analysed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("job");
        var freshness = analysedJob.GetProperty("match").GetProperty("fit").GetProperty("components")
            .EnumerateArray().Single(part => part.GetProperty("key").GetString() == JobFitComponents.Freshness);
        Assert.Equal(("Posted 3 days ago.", 5), (freshness.GetProperty("detail").GetString(), freshness.GetProperty("points").GetInt32()));

        // The board no longer lists the posting. The source is asked again, and the job is marked, not taken away.
        listed = false;
        var later = await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 10, askAgain = true });
        later.EnsureSuccessStatusCode();
        var notes = (await later.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("notes").EnumerateArray().Select(note => note.GetString()!).ToList();
        var marked = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/jobs")).EnumerateArray());

        Assert.Contains("1 of your jobs is no longer listed at its source: Backend Engineer at Contoso GmbH. The role may be filled or the posting withdrawn. The job stays in your list and is marked.", notes);
        Assert.True(marked.GetProperty("lastCheckedAt").GetDateTimeOffset() > marked.GetProperty("lastSeenAt").GetDateTimeOffset());
        // The mark changes nothing else: the job keeps the status its score gave it.
        Assert.Equal(analysedJob.GetProperty("status").GetString(), marked.GetProperty("status").GetString());
        Assert.Equal(analysedJob.GetProperty("match").GetProperty("score").GetInt32(), marked.GetProperty("match").GetProperty("score").GetInt32());
    }

    private static object Job(string? url) => new { title = "Backend Engineer", company = "Contoso GmbH", location = "Berlin, Germany", source = "Manual", url, description = "C# and Azure." };

    private static async Task VerifySkillsAsync(HttpClient client, params string[] skills)
    {
        foreach (var skill in skills)
        {
            var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = skill, value = skill, sourceReference = "Test setup" });
            created.EnsureSuccessStatusCode();
            var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
        }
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

    /// <summary>A board that is read to its end every time: it lists exactly the postings it gives.</summary>
    private sealed class BoardSource(Func<IReadOnlyList<DiscoveredJobPosting>> postings) : IJobDiscoverySource
    {
        public string Name => "Board";

        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
        {
            var listed = postings();
            return Task.FromResult(JobSourceResult.Complete(listed) with
            {
                Listings = [new JobSourceListing("contoso", listed.Select(posting => posting.ExternalId).ToHashSet(StringComparer.OrdinalIgnoreCase))]
            });
        }
    }

    private sealed class IdentityApiFactory : WebApplicationFactory<Program>
    {
        private readonly IJobDiscoverySource[] sources;
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-identity-api-tests-{Guid.NewGuid():N}");

        public IdentityApiFactory(params IJobDiscoverySource[] sources)
        {
            this.sources = sources;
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
                services.RemoveAll<IJobDiscoverySource>();
                foreach (var source in sources) services.AddSingleton(source);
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
