using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Jobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// Phase 2, step 2.5, through the running API: a discovery run says how each source answered, a source that failed
/// or answered in part is named with the reason, the answer of a source is kept for a while and used again, and the
/// user can switch a source off. Which boards are asked is read from configuration.
/// </summary>
public sealed class JobSourceApiTests
{
    private const string PreferencesUrl = "/api/settings/job-search-preferences";

    // A posting that is imported: it names three skills the app knows, and the user of these tests verified them all.
    private static readonly string[] Skills = ["C#", "Azure", "Docker"];

    private static DiscoveredJobPosting Posting(string id, string company, string source) =>
        new(id, "Backend Engineer", company, "Berlin, Germany", source, $"https://careers.example.com/{source}/{id}", "C#, Azure and Docker. Hybrid working.", []);

    [Fact]
    public async Task ADiscoveryRun_SaysHowEachSourceAnswered_AndWhatIsMissingAndWhy()
    {
        var alpha = new CountingSource("Alpha", () => JobSourceResult.Complete([Posting("1", "Alpha GmbH", "Alpha")]));
        var beta = new CountingSource("Beta", () => new JobSourceResult([], [new JobSourceProblem("Board contoso", "answered 503"), new JobSourceProblem("Board fabrikam", "did not answer within 30 seconds")], 2, 0, 0));
        var gamma = new CountingSource("Gamma", () => new JobSourceResult([Posting("7", "Gamma GmbH", "Gamma")], [new JobSourceProblem("Board northwind", "was not found (404)")], 3, 2, 5));
        using var factory = new SourceApiFactory(alpha, beta, gamma);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, Skills);

        var response = await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 10 });

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, body.GetProperty("imported").GetInt32());
        // The sources that gave postings, as before; the one that failed is not among them.
        Assert.Equal(["Alpha", "Gamma"], body.GetProperty("sources").EnumerateArray().Select(source => source.GetString()!));
        var statuses = body.GetProperty("sourceStatuses").EnumerateArray().ToDictionary(status => status.GetProperty("source").GetString()!);
        Assert.Equal(["Alpha", "Beta", "Gamma"], statuses.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("OK", statuses["Alpha"].GetProperty("status").GetString());
        Assert.Equal(0, statuses["Alpha"].GetProperty("problemCount").GetInt32());
        Assert.False(statuses["Alpha"].GetProperty("fromMemory").GetBoolean());
        Assert.Equal("FAILED", statuses["Beta"].GetProperty("status").GetString());
        Assert.Equal(2, statuses["Beta"].GetProperty("asked").GetInt32());
        Assert.Equal(0, statuses["Beta"].GetProperty("answered").GetInt32());
        Assert.Equal(["Board contoso answered 503", "Board fabrikam did not answer within 30 seconds"], statuses["Beta"].GetProperty("problems").EnumerateArray().Select(problem => problem.GetString()!));
        Assert.Equal("PARTIAL", statuses["Gamma"].GetProperty("status").GetString());
        Assert.Equal(3, statuses["Gamma"].GetProperty("asked").GetInt32());
        Assert.Equal(2, statuses["Gamma"].GetProperty("answered").GetInt32());
        Assert.Equal(5, statuses["Gamma"].GetProperty("postingsRead").GetInt32());
        Assert.Equal(1, statuses["Gamma"].GetProperty("postingsKept").GetInt32());
        var notes = body.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!).ToList();
        Assert.Contains("Beta could not be read, so its postings are missing from this result. Board contoso answered 503; Board fabrikam did not answer within 30 seconds.", notes);
        Assert.Contains("Gamma was read in part (2 of 3 request(s) answered), so some of its postings may be missing from this result. Board northwind was not found (404).", notes);
        Assert.DoesNotContain(notes, note => note.StartsWith("No source could be read"));
    }

    [Fact]
    public async Task WhenNoSourceCanBeRead_TheRunSaysSo_AndImportsNothing()
    {
        var down = new CountingSource("Alpha", () => new JobSourceResult([], [new JobSourceProblem("The board", "could not be reached")], 1, 0, 0));
        using var factory = new SourceApiFactory(down);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, "C#");

        var response = await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 10 });

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, body.GetProperty("imported").GetInt32());
        Assert.Empty(body.GetProperty("sources").EnumerateArray());
        var notes = body.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!).ToList();
        Assert.Contains("Alpha could not be read, so its postings are missing from this result. The board could not be reached.", notes);
        Assert.Contains("No source could be read, so no posting was found. Check the connection to the internet and search again.", notes);
        Assert.DoesNotContain(notes, note => note.StartsWith("No jobs were found") || note.StartsWith("None of the postings"));
    }

    [Fact]
    public async Task TheAnswerOfASource_IsUsedAgainForTheSameSearch_UntilTheUserAsksTheSourcesAgain()
    {
        var alpha = new CountingSource("Alpha", () => JobSourceResult.Complete([Posting("1", "Alpha GmbH", "Alpha")]));
        using var factory = new SourceApiFactory(alpha);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, Skills);

        var first = await DiscoverAsync(client, new { maxResults = 10 });
        var second = await DiscoverAsync(client, new { maxResults = 10 });
        var asked = await DiscoverAsync(client, new { maxResults = 10, askAgain = true });

        // The source was asked for the first search and when the user said so, and not in between.
        Assert.Equal(2, alpha.Asked);
        Assert.False(Status(first, "Alpha").GetProperty("fromMemory").GetBoolean());
        Assert.True(Status(second, "Alpha").GetProperty("fromMemory").GetBoolean());
        Assert.Equal(Status(first, "Alpha").GetProperty("readAt").GetString(), Status(second, "Alpha").GetProperty("readAt").GetString());
        Assert.Contains(Notes(second), note => note.StartsWith("Alpha was not asked again: the answer to the same search from less than a minute ago was used.")
            && note.EndsWith("A source is asked again after 10 minutes, or when you choose to ask the sources again."));
        Assert.False(Status(asked, "Alpha").GetProperty("fromMemory").GetBoolean());
        Assert.DoesNotContain(Notes(asked), note => note.Contains("was not asked again"));
        // The posting was imported once.
        Assert.Equal(1, first.GetProperty("imported").GetInt32());
        Assert.Equal(0, second.GetProperty("imported").GetInt32());
        Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/jobs?all=true")).EnumerateArray());
    }

    [Fact]
    public async Task ASourceTheUserSwitchedOff_IsNotAsked_AndTheRunSaysSo_UntilItIsSwitchedOnAgain()
    {
        var alpha = new CountingSource("Alpha", () => JobSourceResult.Complete([Posting("1", "Alpha GmbH", "Alpha")]));
        var beta = new CountingSource("Beta", () => JobSourceResult.Complete([Posting("2", "Beta GmbH", "Beta")]));
        using var factory = new SourceApiFactory(alpha, beta);
        var client = await SignedInClientAsync(factory);
        await VerifySkillsAsync(client, Skills);

        var before = await client.GetFromJsonAsync<JsonElement>(PreferencesUrl);
        Assert.Equal(["Alpha", "Beta"], Strings(before.GetProperty("knownSources")));
        Assert.Empty(before.GetProperty("disabledSources").EnumerateArray());

        // The name is taken in any case, and saved as the source writes it.
        var saved = await client.PutAsJsonAsync(PreferencesUrl, new { disabledSources = new[] { " beta " } });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        Assert.Equal(["Beta"], Strings((await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("disabledSources")));
        Assert.Equal(["Beta"], Strings((await client.GetFromJsonAsync<JsonElement>(PreferencesUrl)).GetProperty("disabledSources")));

        var off = await DiscoverAsync(client, new { maxResults = 10 });

        Assert.Equal(1, alpha.Asked);
        Assert.Equal(0, beta.Asked);
        Assert.Equal("DISABLED", Status(off, "Beta").GetProperty("status").GetString());
        Assert.Equal(["Alpha"], Strings(off.GetProperty("sources")));
        Assert.Contains("Switched off in Settings and not asked: Beta.", Notes(off));
        Assert.Equal(["Alpha GmbH"], (await client.GetFromJsonAsync<JsonElement>("/api/jobs?all=true")).EnumerateArray().Select(job => job.GetProperty("company").GetString()!));

        // A request that leaves the list out leaves the switch as it is; an empty list switches every source on again.
        (await client.PutAsJsonAsync(PreferencesUrl, new { preferredCountries = new[] { "Germany" } })).EnsureSuccessStatusCode();
        Assert.Equal(["Beta"], Strings((await client.GetFromJsonAsync<JsonElement>(PreferencesUrl)).GetProperty("disabledSources")));
        (await client.PutAsJsonAsync(PreferencesUrl, new { disabledSources = Array.Empty<string>() })).EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>(PreferencesUrl)).GetProperty("disabledSources").EnumerateArray());

        var on = await DiscoverAsync(client, new { maxResults = 10 });

        Assert.Equal(1, beta.Asked);
        Assert.Equal("OK", Status(on, "Beta").GetProperty("status").GetString());
        Assert.DoesNotContain(Notes(on), note => note.StartsWith("Switched off in Settings"));
    }

    [Fact]
    public async Task ASourceThatIsNotOneOfTheApps_CannotBeSwitchedOff_AndNothingIsSaved()
    {
        using var factory = new SourceApiFactory(new CountingSource("Alpha", () => JobSourceResult.Complete([])), new CountingSource("Beta", () => JobSourceResult.Complete([])));
        var client = await SignedInClientAsync(factory);

        var refused = await client.PutAsJsonAsync(PreferencesUrl, new { disabledSources = new[] { "Beta", "LinkedIn" }, preferredCountries = new[] { "Germany" } });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var errors = (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal("Not a job source of this app: LinkedIn. The sources are: Alpha, Beta.", errors.GetProperty("disabledSources")[0].GetString());
        var after = await client.GetFromJsonAsync<JsonElement>(PreferencesUrl);
        Assert.Empty(after.GetProperty("disabledSources").EnumerateArray());
        Assert.Empty(after.GetProperty("preferredCountries").EnumerateArray());
    }

    [Fact]
    public void TheBoardsThatAreAsked_AndTheLimits_AreReadFromConfiguration()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            // A board is written as its name at the provider, or as a name with the employer it belongs to.
            ["Discovery:Greenhouse:Boards:0"] = "contoso",
            ["Discovery:Greenhouse:Boards:1:Company"] = "Fabrikam Inc",
            ["Discovery:Greenhouse:Boards:1:Token"] = "fabrikam",
            ["Discovery:Greenhouse:Boards:2"] = "CONTOSO",
            ["Discovery:Lever:Accounts:0:Token"] = "northwind",
            ["Discovery:Arbeitnow:MaxPages"] = "2",
            ["Discovery:Limits:MaxResponseMegabytes"] = "8",
            ["Discovery:Limits:MaxConcurrentRequests"] = "2",
            ["Discovery:Limits:RequestTimeoutSeconds"] = "10"
        }).Build();

        var options = DiscoveryConfiguration.ReadSources(configuration);

        // Each board once, whatever the case of its name, with the employer's name where one is given.
        Assert.Equal([new CareerBoard("contoso", "contoso"), new CareerBoard("Fabrikam Inc", "fabrikam")], options.GreenhouseBoards);
        Assert.Equal([new CareerBoard("northwind", "northwind")], options.LeverAccounts);
        Assert.Equal(2, options.ArbeitnowMaxPages);
        Assert.Equal(8L * 1024 * 1024, options.MaxResponseBytes);
        Assert.Equal(2, options.MaxConcurrentRequests);
        Assert.Equal(TimeSpan.FromSeconds(10), options.RequestTimeout);
    }

    [Fact]
    public void WithoutConfiguration_NoBoardIsAsked_AndTheLimitsAreTheStandardOnes_WithinTheirBounds()
    {
        var none = DiscoveryConfiguration.ReadSources(new ConfigurationBuilder().Build());
        var extreme = DiscoveryConfiguration.ReadSources(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Discovery:Arbeitnow:MaxPages"] = "500",
            ["Discovery:Limits:MaxResponseMegabytes"] = "100000",
            ["Discovery:Limits:MaxConcurrentRequests"] = "0",
            ["Discovery:Limits:RequestTimeoutSeconds"] = "not a number"
        }).Build());

        // The application names no employer of its own.
        Assert.Empty(none.GreenhouseBoards);
        Assert.Empty(none.LeverAccounts);
        Assert.Equal(JobSourceOptions.StandardArbeitnowMaxPages, none.ArbeitnowMaxPages);
        Assert.Equal(JobSourceOptions.StandardMaxResponseBytes, none.MaxResponseBytes);
        Assert.Equal(JobSourceOptions.StandardMaxConcurrentRequests, none.MaxConcurrentRequests);
        Assert.Equal(JobSourceOptions.StandardRequestTimeoutSeconds, none.RequestTimeoutSeconds);
        Assert.Equal(20, extreme.ArbeitnowMaxPages);
        Assert.Equal(256L * 1024 * 1024, extreme.MaxResponseBytes);
        Assert.Equal(1, extreme.MaxConcurrentRequests);
        Assert.Equal(JobSourceOptions.StandardRequestTimeoutSeconds, extreme.RequestTimeoutSeconds);
    }

    [Fact]
    public void TheBoardsThatShipWithTheApp_AreInItsConfiguration_AndEachIsABoardName()
    {
        // The lists used to be compiled into the sources. They are configuration now, and the shipped file holds the
        // same boards without five that no longer existed when they were checked on 27 November 2026 (Greenhouse
        // mollie and doctolib, Lever wise, form3 and remotecom): 24 at Greenhouse and 3 at Lever.
        var configuration = new ConfigurationBuilder().AddJsonFile(ShippedSettingsPath(), optional: false).Build();

        var options = DiscoveryConfiguration.ReadSources(configuration);

        Assert.Equal(24, options.GreenhouseBoards.Count);
        Assert.Equal(3, options.LeverAccounts.Count);
        Assert.All(options.GreenhouseBoards.Concat(options.LeverAccounts), board =>
        {
            Assert.True(JobSourceOptions.IsBoardName(board.Token), $"\"{board.Token}\" is not a board name.");
            Assert.False(string.IsNullOrWhiteSpace(board.Company));
        });
        Assert.Equal(options.GreenhouseBoards.Count, options.GreenhouseBoards.Select(board => board.Token).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>The configuration file of the API as it is in the repository.</summary>
    private static string ShippedSettingsPath()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ArvindJobHunter.slnx"))) folder = folder.Parent;
        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "src", "ArvindJobHunter.Api", "appsettings.json");
    }

    private static JsonElement Status(JsonElement run, string source) =>
        run.GetProperty("sourceStatuses").EnumerateArray().Single(status => status.GetProperty("source").GetString() == source);

    private static List<string> Notes(JsonElement run) => run.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!).ToList();

    private static string[] Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    private static async Task<JsonElement> DiscoverAsync(HttpClient client, object request)
    {
        var response = await client.PostAsJsonAsync("/api/jobs/discover", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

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

    private sealed class SourceApiFactory : WebApplicationFactory<Program>
    {
        private readonly IJobDiscoverySource[] sources;
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-source-api-tests-{Guid.NewGuid():N}");

        public SourceApiFactory(params IJobDiscoverySource[] sources)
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

    /// <summary>A source that answers the same every time, and counts how often it was asked.</summary>
    private sealed class CountingSource(string name, Func<JobSourceResult> answer) : IJobDiscoverySource
    {
        private int asked;
        public string Name => name;
        public int Asked => asked;

        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref asked);
            return Task.FromResult(answer());
        }
    }
}
