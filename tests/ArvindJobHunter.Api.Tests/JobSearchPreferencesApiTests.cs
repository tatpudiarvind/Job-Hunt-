using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// Phase 2, step 2.2, through the running API: the job search preferences are the user's own, the starting values come
/// from configuration and are named as such, and discovery follows what the user saved.
/// </summary>
public sealed class JobSearchPreferencesApiTests
{
    private const string Url = "/api/settings/job-search-preferences";

    [Fact]
    public async Task ANewInstall_StartsFromTheConfiguredValues_AndWritesNoneOfThemIntoTheUsersData()
    {
        using var factory = new PreferencesApiFactory();
        var client = await SignedInClientAsync(factory);

        var answer = await client.GetFromJsonAsync<JsonElement>(Url);

        // Nothing is the user's own yet.
        Assert.Equal(0, answer.GetProperty("preferredCountries").GetArrayLength());
        Assert.Equal(0, answer.GetProperty("preferredRoles").GetArrayLength());
        Assert.Equal(0, answer.GetProperty("roleFamilies").GetArrayLength());
        Assert.Equal(0, answer.GetProperty("priorityCountries").GetArrayLength());
        Assert.Equal(0, answer.GetProperty("workModes").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, answer.GetProperty("minimumSkillCoveragePercent").ValueKind);
        Assert.False(File.Exists(Path.Combine(factory.DataDirectory, "job-search-preferences.json")));
        // The starting values that ship in appsettings.json: the role families and the priority markets of the plan.
        var defaults = answer.GetProperty("defaults");
        Assert.Equal(
            ["Software Engineer", "Full-Stack Engineer", "Backend Engineer", ".NET Developer", "React Developer", "Angular Developer", "Applied AI Engineer"],
            defaults.GetProperty("roleFamilies").EnumerateArray().Select(family => family.GetProperty("name").GetString()!));
        Assert.Contains("C# Developer", Strings(defaults.GetProperty("roleFamilies").EnumerateArray().Single(family => family.GetProperty("name").GetString() == ".NET Developer").GetProperty("aliases")));
        Assert.Equal(["United Kingdom", "Germany", "Netherlands", "Ireland", "Singapore"], Strings(defaults.GetProperty("priorityCountries")));
        Assert.Equal(35, defaults.GetProperty("countries").GetArrayLength());
        Assert.Equal(60, defaults.GetProperty("minimumSkillCoveragePercent").GetInt32());
        // A search uses them, and the answer says that they are not the user's own.
        var effective = answer.GetProperty("effective");
        Assert.True(effective.GetProperty("rolesAreDefaults").GetBoolean());
        Assert.True(effective.GetProperty("countriesAreDefaults").GetBoolean());
        Assert.True(effective.GetProperty("minimumSkillCoverageIsDefault").GetBoolean());
        Assert.Equal(7, effective.GetProperty("roleFamilies").GetArrayLength());
        Assert.Equal(35, effective.GetProperty("countries").GetArrayLength());
        Assert.Equal(["United Kingdom", "Germany", "Netherlands", "Ireland", "Singapore"], Strings(effective.GetProperty("priorityCountries")));
        Assert.Equal(60, effective.GetProperty("minimumSkillCoveragePercent").GetInt32());
        // Step 2.4: the fit score from which a job is marked as qualified. None is the user's own; the configured one applies.
        Assert.Equal(JsonValueKind.Null, answer.GetProperty("minimumFitScore").ValueKind);
        Assert.Equal(60, defaults.GetProperty("minimumFitScore").GetInt32());
        Assert.Equal(60, effective.GetProperty("minimumFitScore").GetInt32());
        Assert.True(effective.GetProperty("minimumFitScoreIsDefault").GetBoolean());
    }

    [Fact]
    public async Task TheUsersPreferences_AreSaved_Returned_AndAuditedWithoutWhatTheUserWrote()
    {
        using var factory = new PreferencesApiFactory();
        var client = await SignedInClientAsync(factory);

        var response = await client.PutAsJsonAsync(Url, new
        {
            preferredCountries = new[] { "Germany", "Netherlands" },
            priorityCountries = new[] { "Netherlands" },
            roleFamilies = new object[]
            {
                new { name = "Backend Engineer", aliases = new[] { "Backend Developer", "API Engineer" } },
                new { name = "Platform Engineer" }
            },
            workModes = new[] { "Remote", "Hybrid" },
            minimumSkillCoveragePercent = 45,
            minimumFitScore = 75,
            sponsorshipMode = "STRICT",
            salaryExpectation = "EUR 85,000",
            workAuthorization = "Needs a Skilled Worker visa"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        var loaded = await client.GetFromJsonAsync<JsonElement>(Url);
        foreach (var answer in new[] { saved, loaded })
        {
            Assert.Equal(["Germany", "Netherlands"], Strings(answer.GetProperty("preferredCountries")));
            Assert.Equal(["Netherlands"], Strings(answer.GetProperty("priorityCountries")));
            Assert.Equal(["Backend Engineer", "Platform Engineer"], answer.GetProperty("roleFamilies").EnumerateArray().Select(family => family.GetProperty("name").GetString()!));
            Assert.Equal(["Backend Developer", "API Engineer"], Strings(answer.GetProperty("roleFamilies")[0].GetProperty("aliases")));
            Assert.Equal(0, answer.GetProperty("roleFamilies")[1].GetProperty("aliases").GetArrayLength());
            // The names, where a client of an earlier version looks for them.
            Assert.Equal(["Backend Engineer", "Platform Engineer"], Strings(answer.GetProperty("preferredRoles")));
            Assert.Equal(["Remote", "Hybrid"], Strings(answer.GetProperty("workModes")));
            Assert.Equal(JsonValueKind.Null, answer.GetProperty("workMode").ValueKind);
            Assert.Equal(45, answer.GetProperty("minimumSkillCoveragePercent").GetInt32());
            Assert.Equal("STRICT", answer.GetProperty("sponsorshipMode").GetString());
            var effective = answer.GetProperty("effective");
            Assert.False(effective.GetProperty("rolesAreDefaults").GetBoolean());
            Assert.False(effective.GetProperty("countriesAreDefaults").GetBoolean());
            Assert.False(effective.GetProperty("minimumSkillCoverageIsDefault").GetBoolean());
            Assert.Equal(["Germany", "Netherlands"], Strings(effective.GetProperty("countries")));
            Assert.Equal(45, effective.GetProperty("minimumSkillCoveragePercent").GetInt32());
            Assert.Equal(75, answer.GetProperty("minimumFitScore").GetInt32());
            Assert.Equal(75, effective.GetProperty("minimumFitScore").GetInt32());
            Assert.False(effective.GetProperty("minimumFitScoreIsDefault").GetBoolean());
            Assert.Equal(60, answer.GetProperty("defaults").GetProperty("minimumFitScore").GetInt32());
            // The starting values are still shown beside the user's own.
            Assert.Equal(7, answer.GetProperty("defaults").GetProperty("roleFamilies").GetArrayLength());
        }

        var file = await File.ReadAllTextAsync(Path.Combine(factory.DataDirectory, "job-search-preferences.json"));
        Assert.Contains("\"roleFamilies\"", file);
        Assert.Contains("API Engineer", file);
        // The starting values are configuration. They are not copied into the user's file.
        Assert.DoesNotContain("Applied AI Engineer", file);
        var entry = Assert.Single(await ListAsync(client, "/api/audit-logs"), e => e.GetProperty("action").GetString() == "JOB_SEARCH_PREFERENCES_UPDATED");
        // Step 2.4 added MinimumFit. Step 2.5 added SourcesOff: the sources the user switched off.
        Assert.Equal("Countries=2; Priority=1; Roles=2; Aliases=2; WorkModes=Remote+Hybrid; Sponsorship=STRICT; MinimumSkillMatch=45%; MinimumFit=75; LinkedIn=missing; Places=0; RemoteWithoutArea=(not decided); SourcesOff=(none)", entry.GetProperty("details").GetString());
    }

    [Fact]
    public async Task SavingWhatWasLoaded_KeepsTwoRolesAsTwoRoles()
    {
        // R11: saving the Settings page twice turned "A" and "B" into one role named "A, B".
        using var factory = new PreferencesApiFactory();
        var client = await SignedInClientAsync(factory);
        (await client.PutAsJsonAsync(Url, new { roleFamilies = new[] { new { name = "Backend Engineer" }, new { name = "Platform Engineer" } } })).EnsureSuccessStatusCode();

        for (var round = 0; round < 2; round++)
        {
            var loaded = await client.GetFromJsonAsync<JsonElement>(Url);
            (await client.PutAsJsonAsync(Url, new { roleFamilies = loaded.GetProperty("roleFamilies") })).EnsureSuccessStatusCode();
        }

        var answer = await client.GetFromJsonAsync<JsonElement>(Url);
        Assert.Equal(["Backend Engineer", "Platform Engineer"], Strings(answer.GetProperty("preferredRoles")));
        Assert.Equal(2, answer.GetProperty("roleFamilies").GetArrayLength());
    }

    [Fact]
    public async Task ARequestAsAnEarlierPageSentIt_IsStillAccepted_AndLeavesTheNewerSettingsAsTheyAre()
    {
        using var factory = new PreferencesApiFactory();
        var client = await SignedInClientAsync(factory);
        (await client.PutAsJsonAsync(Url, new
        {
            preferredCountries = new[] { "Germany", "Netherlands" },
            priorityCountries = new[] { "Germany" },
            roleFamilies = new[] { new { name = "Backend Engineer", aliases = new[] { "Backend Developer" } } },
            workModes = new[] { "Remote", "Onsite" },
            minimumSkillCoveragePercent = 45,
            minimumFitScore = 75,
            sponsorshipMode = "OFF"
        })).EnsureSuccessStatusCode();

        // Exactly the properties the Settings page sent before this step.
        var response = await client.PutAsJsonAsync(Url, new
        {
            preferredCountries = new[] { "Germany", "Ireland" },
            linkedInProfileUrl = "https://www.linkedin.com/in/jordan-avery/",
            preferredRoles = new[] { "Backend Engineer", "Data Engineer" },
            workMode = "Hybrid",
            salaryExpectation = "EUR 85,000",
            workAuthorization = (string?)null
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answer = await client.GetFromJsonAsync<JsonElement>(Url);
        Assert.Equal(["Germany", "Ireland"], Strings(answer.GetProperty("preferredCountries")));
        Assert.Equal(["Backend Engineer", "Data Engineer"], Strings(answer.GetProperty("preferredRoles")));
        // The role that stays keeps its aliases; the new one has none.
        Assert.Equal(["Backend Developer"], Strings(answer.GetProperty("roleFamilies")[0].GetProperty("aliases")));
        Assert.Equal(0, answer.GetProperty("roleFamilies")[1].GetProperty("aliases").GetArrayLength());
        // The one work mode is the set of one.
        Assert.Equal("Hybrid", answer.GetProperty("workMode").GetString());
        Assert.Equal(["Hybrid"], Strings(answer.GetProperty("workModes")));
        // What the earlier page does not know stays.
        Assert.Equal(["Germany"], Strings(answer.GetProperty("priorityCountries")));
        Assert.Equal(45, answer.GetProperty("minimumSkillCoveragePercent").GetInt32());
        Assert.Equal(75, answer.GetProperty("minimumFitScore").GetInt32());
        Assert.Equal("OFF", answer.GetProperty("sponsorshipMode").GetString());
        Assert.Equal("https://www.linkedin.com/in/jordan-avery/", answer.GetProperty("effectiveLinkedInProfileUrl").GetString());
    }

    [Fact]
    public async Task ARequestThatIsWrong_IsRefusedWithEveryReason_AndNothingChanges()
    {
        using var factory = new PreferencesApiFactory();
        var client = await SignedInClientAsync(factory);
        (await client.PutAsJsonAsync(Url, new { preferredCountries = new[] { "Germany" }, roleFamilies = new[] { new { name = "Backend Engineer" } } })).EnsureSuccessStatusCode();

        var response = await client.PutAsJsonAsync(Url, new
        {
            preferredCountries = new[] { "Ireland" },
            priorityCountries = new[] { "Singapore" },
            roleFamilies = new[] { new { name = "", aliases = new[] { "C# Developer" } } },
            workModes = new[] { "Anywhere" },
            minimumSkillCoveragePercent = 101,
            minimumFitScore = 150
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(["minimumFitScore", "minimumSkillCoveragePercent", "priorityCountries", "roleFamilies", "workModes"], errors.EnumerateObject().Select(error => error.Name).Order(StringComparer.Ordinal));
        Assert.Equal("The minimum fit score is a whole number from 0 to 100.", errors.GetProperty("minimumFitScore")[0].GetString());
        Assert.Equal("A priority country must be one of your target countries. Not among them: Singapore.", errors.GetProperty("priorityCountries")[0].GetString());
        var answer = await client.GetFromJsonAsync<JsonElement>(Url);
        Assert.Equal(["Germany"], Strings(answer.GetProperty("preferredCountries")));
        Assert.Equal(["Backend Engineer"], Strings(answer.GetProperty("preferredRoles")));
        Assert.Single(await ListAsync(client, "/api/audit-logs"), e => e.GetProperty("action").GetString() == "JOB_SEARCH_PREFERENCES_UPDATED");
    }

    [Fact]
    public async Task ThePreferences_AreForTheSignedInUserOnly()
    {
        using var factory = new PreferencesApiFactory();
        await SignedInClientAsync(factory);
        var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync(Url, new { preferredCountries = new[] { "Germany" } })).StatusCode);
        Assert.False(File.Exists(Path.Combine(factory.DataDirectory, "job-search-preferences.json")));
    }

    [Fact]
    public async Task Discovery_UsesTheUsersMinimumSkillMatch_AndShowsWhatFellBelowIt()
    {
        using var factory = new PreferencesApiFactory();
        var client = await SignedInClientAsync(factory);
        foreach (var skill in new[] { "C#", ".NET", "Azure" })
        {
            var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = skill, value = skill, sourceReference = "Test setup" });
            created.EnsureSuccessStatusCode();
            (await client.PostAsync($"/api/candidate-profile/facts/{(await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();
        }

        // A new install: the starting countries, the starting roles and 60%.
        var first = await DiscoverAsync(client);

        Assert.Equal(["Full GmbH", "Most GmbH"], Companies(first));
        Assert.Equal(60, first.GetProperty("minimumSkillCoveragePercent").GetInt32());
        Assert.Equal(1, first.GetProperty("belowSkillThreshold").GetInt32());
        var borderline = Assert.Single(first.GetProperty("borderline").EnumerateArray());
        Assert.Equal("Some GmbH", borderline.GetProperty("company").GetString());
        Assert.Equal(33, borderline.GetProperty("skillCoveragePercent").GetInt32());
        Assert.Equal("https://example.com/jobs/some", borderline.GetProperty("url").GetString());
        var notes = Strings(first.GetProperty("notes"));
        Assert.Contains("You have not chosen target countries, so the starting values were searched: United Kingdom, Germany, Netherlands, Ireland, France, Belgium and 29 more. Choose your own in Settings.", notes);
        Assert.Contains(notes, note => note.StartsWith("You have not saved a role, so the starting values were used to rank the postings: Software Engineer, "));
        Assert.Contains(notes, note => note.StartsWith("1 posting(s) in scope were not imported because less than 60% of the skills they name are among your verified skills."));
        // The posting below the minimum is shown, not stored.
        Assert.Equal(2, (await ListAsync(client, "/api/jobs")).Count);

        // The user lowers the minimum and chooses a country and a role: nothing is said about starting values any more.
        (await client.PutAsJsonAsync(Url, new { preferredCountries = new[] { "Germany" }, roleFamilies = new[] { new { name = "Backend Engineer" } }, minimumSkillCoveragePercent = 30 })).EnsureSuccessStatusCode();
        var second = await DiscoverAsync(client);

        Assert.Equal(["Full GmbH", "Most GmbH", "Some GmbH"], Companies(second));
        Assert.Equal(1, second.GetProperty("imported").GetInt32());
        Assert.Equal(30, second.GetProperty("minimumSkillCoveragePercent").GetInt32());
        Assert.Equal(0, second.GetProperty("belowSkillThreshold").GetInt32());
        Assert.Equal(0, second.GetProperty("borderline").GetArrayLength());
        Assert.DoesNotContain(Strings(second.GetProperty("notes")), note => note.Contains("starting values"));
        Assert.Equal(30, (await client.GetFromJsonAsync<JsonElement>("/api/jobs/skill-demand")).GetProperty("minimumSkillCoveragePercent").GetInt32());
    }

    [Fact]
    public async Task RemoteRolesWithoutAPlace_AndPlacesTheUserLists_AreTheUsersSettings_AndDiscoveryFollowsThem()
    {
        using var factory = new PreferencesApiFactory(
        [
            At("berlin", "Berlin GmbH", "Berlin, Germany"), At("nowhere", "Nowhere Ltd", "Remote"), At("tokyo", "Tokyo KK", "Tokyo"),
            At("emea", "Area Ltd", "Remote - EMEA"), At("austin", "Austin Inc", "Austin, TX")
        ]);
        var client = await SignedInClientAsync(factory);
        foreach (var skill in new[] { "C#", ".NET", "Azure" })
        {
            var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = skill, value = skill, sourceReference = "Test setup" });
            created.EnsureSuccessStatusCode();
            (await client.PostAsync($"/api/candidate-profile/facts/{(await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();
        }

        // A new install: the user has decided nothing, such roles count, and the answer says both.
        var untouched = await client.GetFromJsonAsync<JsonElement>(Url);
        Assert.Equal(JsonValueKind.Null, untouched.GetProperty("includeRemoteWithoutArea").ValueKind);
        Assert.True(untouched.GetProperty("effective").GetProperty("includeRemoteWithoutArea").GetBoolean());
        Assert.Equal(0, untouched.GetProperty("locationKeywords").GetArrayLength());
        Assert.Equal(0, untouched.GetProperty("effective").GetProperty("countriesMatchedByNameOnly").GetArrayLength());
        // The countries the form offers are the ones the app can tell from a location.
        var known = Strings(untouched.GetProperty("knownCountries"));
        Assert.Contains("Germany", known);
        Assert.Contains("United States", known);
        Assert.Contains("Other European Countries", known);

        var saved = await client.PutAsJsonAsync(Url, new
        {
            preferredCountries = new[] { "Germany", "Japan" }, roleFamilies = new[] { new { name = "Backend Engineer" } },
            includeRemoteWithoutArea = false, locationKeywords = new[] { " Tokyo ", "tokyo" }
        });
        saved.EnsureSuccessStatusCode();
        var answer = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(answer.GetProperty("includeRemoteWithoutArea").GetBoolean());
        Assert.False(answer.GetProperty("effective").GetProperty("includeRemoteWithoutArea").GetBoolean());
        Assert.Equal(["Tokyo"], Strings(answer.GetProperty("locationKeywords")));
        Assert.Equal(["Japan"], Strings(answer.GetProperty("effective").GetProperty("countriesMatchedByNameOnly")));
        var file = File.ReadAllText(Path.Combine(factory.DataDirectory, "job-search-preferences.json"));
        Assert.Contains("\"includeRemoteWithoutArea\": false", file);
        Assert.Contains("\"locationKeywords\"", file);

        var discovery = await DiscoverAsync(client);
        // In Germany, in an area Germany lies in, and in a place the user listed. Not the remote role without a place, and not Austin.
        Assert.Equal(["Area Ltd", "Berlin GmbH", "Tokyo KK"], Companies(discovery));
        var notes = Strings(discovery.GetProperty("notes"));
        Assert.Contains("1 posting(s) were left out because they are remote and do not say from where. You can count such postings in Settings.", notes);
        Assert.Contains(notes, note => note.StartsWith("Japan is not among the countries this app can tell from a city or another name"));

        // A page of an earlier version does not know the two settings, and leaves them as they are.
        var earlier = await client.PutAsJsonAsync(Url, new { preferredCountries = new[] { "Germany" }, preferredRoles = new[] { "Backend Engineer" } });
        earlier.EnsureSuccessStatusCode();
        var kept = await earlier.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(kept.GetProperty("includeRemoteWithoutArea").GetBoolean());
        Assert.Equal(["Tokyo"], Strings(kept.GetProperty("locationKeywords")));

        // Counted again, the remote role is in scope, and the result says that it is in none of the countries.
        (await client.PutAsJsonAsync(Url, new { preferredCountries = new[] { "Germany" }, roleFamilies = new[] { new { name = "Backend Engineer" } }, includeRemoteWithoutArea = true })).EnsureSuccessStatusCode();
        var counted = await DiscoverAsync(client);
        Assert.Equal(["Area Ltd", "Berlin GmbH", "Nowhere Ltd", "Tokyo KK"], Companies(counted));
        Assert.Contains(Strings(counted.GetProperty("notes")), note => note.StartsWith("1 posting(s) are remote and do not say from where. They were treated as in scope, not as being in one of your countries."));

        var tooMany = await client.PutAsJsonAsync(Url, new { preferredCountries = new[] { "Germany" }, locationKeywords = Enumerable.Range(1, 41).Select(i => $"Place {i}").ToArray() });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal("Save at most 40 places.", (await tooMany.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("locationKeywords")[0].GetString());
    }

    private static DiscoveredJobPosting At(string id, string company, string location) =>
        new(id, "Backend Engineer", company, location, "Fake", $"https://example.com/jobs/{id}", "C#, .NET and Azure. Hybrid working.", []);

    [Fact]
    public void WithoutTheSectionInTheConfiguration_NoRoleAndNoCountryIsMadeUp()
    {
        var defaults = DiscoveryConfiguration.ReadDefaults(new ConfigurationBuilder().Build());

        Assert.Empty(defaults.RoleFamilies);
        Assert.Empty(defaults.Countries);
        Assert.Empty(defaults.PriorityCountries);
        Assert.Equal(JobDiscoveryDefaults.StandardMinimumSkillCoveragePercent, defaults.MinimumSkillCoveragePercent);
    }

    [Fact]
    public void TheStartingValues_AreReadFromTheConfiguration_InItsOrder_AndCleaned()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Discovery:Defaults:RoleFamilies:0:Name"] = " Data Engineer ",
            ["Discovery:Defaults:RoleFamilies:0:Aliases:0"] = "Analytics Engineer",
            ["Discovery:Defaults:RoleFamilies:0:Aliases:1"] = "data engineer",
            ["Discovery:Defaults:RoleFamilies:1:Name"] = "Platform Engineer",
            ["Discovery:Defaults:RoleFamilies:2:Aliases:0"] = "An alias without a role",
            ["Discovery:Defaults:Countries:0"] = "Ireland",
            ["Discovery:Defaults:Countries:1"] = "Singapore",
            ["Discovery:Defaults:Countries:2"] = "ireland",
            ["Discovery:Defaults:Countries:10"] = "Germany",
            ["Discovery:Defaults:PriorityCountries:0"] = "Singapore",
            ["Discovery:Defaults:PriorityCountries:1"] = "France",
            ["Discovery:Defaults:MinimumSkillCoveragePercent"] = "40"
        }).Build();

        var defaults = DiscoveryConfiguration.ReadDefaults(configuration);

        Assert.Equal(["Data Engineer", "Platform Engineer"], defaults.RoleFamilies.Select(family => family.Name));
        Assert.Equal(["Analytics Engineer"], defaults.RoleFamilies[0].Aliases);
        Assert.Equal(["Ireland", "Singapore", "Germany"], defaults.Countries);
        // France is not a starting country, so it cannot be a priority among them.
        Assert.Equal(["Singapore"], defaults.PriorityCountries);
        Assert.Equal(40, defaults.MinimumSkillCoveragePercent);
    }

    [Theory]
    [InlineData("sixty")]
    [InlineData("")]
    [InlineData("60.5")]
    public void AMinimumInTheConfigurationThatIsNoWholeNumber_GivesTheStandardOne(string written)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Discovery:Defaults:MinimumSkillCoveragePercent"] = written }).Build();

        Assert.Equal(JobDiscoveryDefaults.StandardMinimumSkillCoveragePercent, DiscoveryConfiguration.ReadDefaults(configuration).MinimumSkillCoveragePercent);
    }

    private static string[] Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    private static string[] Companies(JsonElement discovery) =>
        discovery.GetProperty("jobs").EnumerateArray().Select(job => job.GetProperty("company").GetString()!).Order(StringComparer.Ordinal).ToArray();

    private static async Task<JsonElement> DiscoverAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 20 });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).EnumerateArray().ToList();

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

    private sealed class PreferencesApiFactory : WebApplicationFactory<Program>
    {
        private readonly IReadOnlyList<DiscoveredJobPosting>? postings;

        public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), $"ajh-preferences-api-tests-{Guid.NewGuid():N}");

        /// <param name="postings">What the one source returns. Three postings in Berlin with different skills when none are given.</param>
        public PreferencesApiFactory(IReadOnlyList<DiscoveredJobPosting>? postings = null)
        {
            this.postings = postings;
            Environment.SetEnvironmentVariable("Storage__DataDirectory", DataDirectory);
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
                services.AddSingleton<IJobDiscoverySource>(new FakeSource(postings ??
                [
                    Posting("full", "Full GmbH", "C#, .NET and Azure."),
                    Posting("most", "Most GmbH", "C#, .NET, Azure, Kafka and Kubernetes."),
                    Posting("some", "Some GmbH", "Azure, Kafka and Kubernetes.")
                ]));
            });
        }

        private static DiscoveredJobPosting Posting(string id, string company, string skills) =>
            new(id, "Backend Engineer", company, "Berlin, Germany", "Fake", $"https://example.com/jobs/{id}", $"{skills} Hybrid working.", []);

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("Storage__DataDirectory", null);
            Environment.SetEnvironmentVariable("Runtime__Mode", null);
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", null);
            if (Directory.Exists(DataDirectory)) { try { Directory.Delete(DataDirectory, true); } catch { } }
        }
    }

    private sealed class FakeSource(IReadOnlyList<DiscoveredJobPosting> jobs) : IJobDiscoverySource
    {
        public string Name => "Fake";
        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken) => Task.FromResult(JobSourceResult.Complete(jobs));
    }
}
