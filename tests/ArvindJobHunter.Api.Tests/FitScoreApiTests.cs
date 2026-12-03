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

/// <summary>
/// Phase 2, step 2.4, through the running API: the fit score of a job is worked out by fixed rules from its analysis,
/// the verified skills and the search preferences. No model is asked for it, every part of it is returned with the
/// job, and from which score a job counts as qualified is the user's setting.
/// </summary>
public sealed class FitScoreApiTests
{
    private const string PreferencesUrl = "/api/settings/job-search-preferences";
    private const string TwoRequiredOnePreferred = """{"requiredSkills":["C#","Kafka"],"niceToHaveSkills":["Docker"],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""";

    [Fact]
    public async Task TheFitScore_IsWorkedOutByRules_AndNoModelIsAskedForIt()
    {
        var model = new ScriptedModel(TwoRequiredOnePreferred);
        using var factory = new FitApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);

        var first = await AnalyseAsync(client, id);
        var second = await AnalyseAsync(client, id);

        // The model in this test answers a request for a score differently every time. It is asked for the analysis only.
        Assert.Equal(["JobAnalysis", "JobAnalysis"], model.Requests.Select(request => request.JsonSchemaName));
        Assert.Equal(["AnalyzeJobTool", "MatchJobTool"], first.GetProperty("run").GetProperty("toolCalls").EnumerateArray().Select(call => call.GetProperty("toolName").GetString()!));
        foreach (var job in new[] { first.GetProperty("job"), second.GetProperty("job"), await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}") })
        {
            var match = job.GetProperty("match");
            // 23 of 45 for one of two required skills, 0 of 10 for the preferred one, 15 for the title, 10 for a
            // priority country: 48 of the 80 points that could be evaluated.
            Assert.Equal(60, match.GetProperty("score").GetInt32());
            Assert.Equal(["C#"], Strings(match.GetProperty("matchedSkills")));
            Assert.Equal(["Kafka"], Strings(match.GetProperty("missingSkills")));
            Assert.Equal("Your verified skills cover 1 of 2 required skill(s); not covered: Kafka.", match.GetProperty("reason").GetString());
            var fit = match.GetProperty("fit");
            Assert.Equal(1, fit.GetProperty("rulesVersion").GetInt32());
            Assert.Equal(80, fit.GetProperty("evaluatedWeight").GetInt32());
            Assert.Equal(
                ["REQUIRED_SKILLS 23/45", "PREFERRED_SKILLS 0/10", "ROLE 15/15", "LOCATION 10/10", "WORK_MODE -/5", "SPONSORSHIP -/10", "FRESHNESS -/5"],
                fit.GetProperty("components").EnumerateArray().Select(part =>
                    $"{part.GetProperty("key").GetString()} {(part.GetProperty("points").ValueKind == JsonValueKind.Null ? "-" : part.GetProperty("points").GetInt32().ToString())}/{part.GetProperty("weight").GetInt32()}"));
            var required = fit.GetProperty("components")[0];
            Assert.Equal("Required skills", required.GetProperty("label").GetString());
            Assert.Equal("1 of 2 are covered by your verified skills.", required.GetProperty("detail").GetString());
            Assert.Equal(["C#"], Strings(required.GetProperty("matched")));
            Assert.Equal(["Kafka"], Strings(required.GetProperty("missing")));
            // Nothing is the user's own yet, and the score says that it was compared with the starting values.
            Assert.Equal(2, fit.GetProperty("warnings").GetArrayLength());
            Assert.StartsWith("You have saved no role of your own.", fit.GetProperty("warnings")[0].GetString());
            Assert.StartsWith("You have chosen no target country of your own.", fit.GetProperty("warnings")[1].GetString());
        }
    }

    [Fact]
    public async Task WhatTheUserVerifiesAndPrefers_ChangesTheScore_TheNextTimeTheJobIsAnalysed()
    {
        using var factory = new FitApiFactory(new ScriptedModel(TwoRequiredOnePreferred));
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);
        Assert.Equal(60, Score(await AnalyseAsync(client, id)));

        // A fact that is not verified counts for nothing.
        (await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = "Kafka", value = "Kafka", sourceReference = "Test setup" })).EnsureSuccessStatusCode();
        Assert.Equal(60, Score(await AnalyseAsync(client, id)));

        // Verified, the second required skill is covered, and so is the preferred one: 45 + 10 + 15 + 10 of 80.
        await AddVerifiedSkillAsync(client, "Docker");
        var kafka = (await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).EnumerateArray().Single(fact => fact.GetProperty("name").GetString() == "Kafka").GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/candidate-profile/facts/{kafka}/verify", null)).EnsureSuccessStatusCode();
        Assert.Equal(100, Score(await AnalyseAsync(client, id)));

        // Another country of the user's own: the place earns nothing, and the warnings about starting values go.
        (await client.PutAsJsonAsync(PreferencesUrl, new { preferredCountries = new[] { "Ireland" }, roleFamilies = new[] { new { name = "Backend Engineer" } } })).EnsureSuccessStatusCode();
        var elsewhere = await AnalyseAsync(client, id);
        Assert.Equal(88, Score(elsewhere));
        Assert.Equal(0, elsewhere.GetProperty("job").GetProperty("match").GetProperty("fit").GetProperty("warnings").GetArrayLength());
    }

    [Fact]
    public async Task FromWhichScoreAJobIsQualified_IsTheUsersSetting_AndTheConfiguredValueUntilTheySaveOne()
    {
        using var factory = new FitApiFactory(new ScriptedModel(TwoRequiredOnePreferred));
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);

        // The job scores 60, and 60 is the value of the configuration.
        Assert.Equal("QUALIFIED", Status(await AnalyseAsync(client, id)));

        (await client.PutAsJsonAsync(PreferencesUrl, new { minimumFitScore = 61 })).EnsureSuccessStatusCode();
        var stricter = await AnalyseAsync(client, id);
        Assert.Equal(60, Score(stricter));
        Assert.Equal("ANALYZED", Status(stricter));

        (await client.PutAsJsonAsync(PreferencesUrl, new { resetMinimumFitScore = true })).EnsureSuccessStatusCode();
        Assert.Equal("QUALIFIED", Status(await AnalyseAsync(client, id)));
    }

    [Fact]
    public async Task TheConfiguredScore_IsTheStartingValue_AndThePreferencesSayWhichOneApplies()
    {
        using var factory = new FitApiFactory(new ScriptedModel(TwoRequiredOnePreferred), qualificationThreshold: 61);
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);

        Assert.Equal("ANALYZED", Status(await AnalyseAsync(client, id)));
        var preferences = await client.GetFromJsonAsync<JsonElement>(PreferencesUrl);
        Assert.Equal(61, preferences.GetProperty("defaults").GetProperty("minimumFitScore").GetInt32());
        Assert.Equal(61, preferences.GetProperty("effective").GetProperty("minimumFitScore").GetInt32());
        Assert.True(preferences.GetProperty("effective").GetProperty("minimumFitScoreIsDefault").GetBoolean());

        (await client.PutAsJsonAsync(PreferencesUrl, new { minimumFitScore = 60 })).EnsureSuccessStatusCode();
        Assert.Equal("QUALIFIED", Status(await AnalyseAsync(client, id)));
    }

    [Fact]
    public async Task AJobWhoseAnalysisNamesNoRequiredSkill_IsNotMarkedAsQualified_HoweverWellItsTitleAndItsPlaceFit()
    {
        using var factory = new FitApiFactory(new ScriptedModel("""{"requiredSkills":[],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}"""));
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);

        var analysed = await AnalyseAsync(client, id);

        // The title and the place are all that could be evaluated, and both fit.
        Assert.Equal(100, Score(analysed));
        Assert.Equal("ANALYZED", Status(analysed));
        var fit = analysed.GetProperty("job").GetProperty("match").GetProperty("fit");
        Assert.Equal(25, fit.GetProperty("evaluatedWeight").GetInt32());
        var warnings = Strings(fit.GetProperty("warnings"));
        Assert.Contains(warnings, warning => warning.StartsWith("The analysis lists no required skill, so the score rests on the other parts only"));
        Assert.Contains("Only 25 of 100 points could be evaluated, so the score rests on little.", warnings);
    }

    // ---- Review 3, findings 2 and 7: a score follows what changed after the analysis, and no model is asked for it

    [Fact]
    public async Task UpdatingTheScore_WorksItOutAgainFromTheStoredAnalysis_AndAsksNoModel()
    {
        var model = new ScriptedModel(TwoRequiredOnePreferred);
        using var factory = new FitApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);
        Assert.Equal(60, Score(await AnalyseAsync(client, id)));

        // What changed after the analysis: a skill was verified, and the user knows that the employer sponsors.
        await AddVerifiedSkillAsync(client, "Kafka");
        (await client.PutAsJsonAsync($"/api/jobs/{id}/sponsorship", new { status = "EXPLICITLY_AVAILABLE", note = "The recruiter said so." })).EnsureSuccessStatusCode();
        var before = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");
        Assert.Equal(60, before.GetProperty("match").GetProperty("score").GetInt32());

        var updated = await UpdateScoreAsync(client, id);

        // 45 of 45 for both required skills, 0 of 10 for the preferred one, 15 for the title, 10 for the place and
        // 10 for sponsorship: 80 of the 90 points that could be evaluated.
        Assert.Equal(89, Score(updated));
        var match = updated.GetProperty("job").GetProperty("match");
        Assert.Equal(["C#", "Kafka"], Strings(match.GetProperty("matchedSkills")));
        var sponsorship = match.GetProperty("fit").GetProperty("components").EnumerateArray().Single(part => part.GetProperty("key").GetString() == "SPONSORSHIP");
        Assert.Equal(10, sponsorship.GetProperty("points").GetInt32());
        Assert.Equal("By your own status, visa sponsorship is available.", sponsorship.GetProperty("detail").GetString());
        // The model read the posting once. The score was worked out twice, by the rules.
        Assert.Equal(["JobAnalysis"], model.Requests.Select(request => request.JsonSchemaName));
        var run = updated.GetProperty("run");
        Assert.Equal(["MatchJobTool"], run.GetProperty("toolCalls").EnumerateArray().Select(call => call.GetProperty("toolName").GetString()!));
        Assert.Equal("UpdateScore", run.GetProperty("workflow").GetString());
        Assert.Equal("COMPLETED", run.GetProperty("status").GetString());
        // The analysis is the one that was stored, and the job as it is stored is what was returned.
        Assert.Equal(before.GetProperty("analysis").GetRawText(), updated.GetProperty("job").GetProperty("analysis").GetRawText());
        Assert.Equal(89, (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}")).GetProperty("match").GetProperty("score").GetInt32());
    }

    [Fact]
    public async Task UpdatingTheScore_OfAJobThatWasNeverAnalysed_IsRefused_AndStartsNoRun()
    {
        var model = new ScriptedModel(TwoRequiredOnePreferred);
        using var factory = new FitApiFactory(model);
        var client = await SignedInClientAsync(factory);
        var id = await CreateJobAsync(client);

        var refused = await client.PostAsync($"/api/jobs/{id}/score", null);
        var unknown = await client.PostAsync($"/api/jobs/{Guid.NewGuid()}/score", null);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Not analysed yet", problem.GetProperty("title").GetString());
        Assert.Equal("This job has not been analysed yet, so there is nothing to work a score out from. Analyse it first.", problem.GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty(model.Requests);
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/agent-runs")).GetArrayLength());
        var job = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");
        Assert.Equal("DISCOVERED", job.GetProperty("status").GetString());
        Assert.False(job.TryGetProperty("match", out var stored) && stored.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task UpdatingTheScore_MovesAJobBetweenAnalysedAndQualified_AndLeavesADismissedJobDismissed()
    {
        using var factory = new FitApiFactory(new ScriptedModel(TwoRequiredOnePreferred));
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);
        Assert.Equal("QUALIFIED", Status(await AnalyseAsync(client, id)));

        // The score is 60. Whether that qualifies the job is the user's setting as it is now.
        (await client.PutAsJsonAsync(PreferencesUrl, new { minimumFitScore = 61 })).EnsureSuccessStatusCode();
        Assert.Equal("ANALYZED", Status(await UpdateScoreAsync(client, id)));
        (await client.PutAsJsonAsync(PreferencesUrl, new { minimumFitScore = 60 })).EnsureSuccessStatusCode();
        Assert.Equal("QUALIFIED", Status(await UpdateScoreAsync(client, id)));

        // A job the user dismissed gets its new score and stays dismissed: a score is no wish to have it back.
        (await client.PostAsync($"/api/jobs/{id}/dismiss", null)).EnsureSuccessStatusCode();
        await AddVerifiedSkillAsync(client, "Kafka");
        var dismissed = await UpdateScoreAsync(client, id);
        Assert.Equal(88, Score(dismissed));
        Assert.Equal("DISMISSED", Status(dismissed));
        // Analysing it is such a wish, as before.
        Assert.Equal("QUALIFIED", Status(await AnalyseAsync(client, id)));
    }

    // The match of a job is out of date once a skill it names is no longer verified, or one was verified after it.
    // It used to be renewed by analysing the job again, which sent the posting to the provider a second time.
    [Fact]
    public async Task AMatchThatIsOutOfDate_IsRenewedFromTheStoredAnalysis_BeforeAnEmailIsWritten_AndThePostingIsNotSentAgain()
    {
        var model = new ScriptedModel(TwoRequiredOnePreferred);
        using var factory = new FitApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var id = await CreateJobAsync(client);
        Assert.Equal(60, Score(await AnalyseAsync(client, id)));
        await AddVerifiedSkillAsync(client, "Kafka");

        var email = await client.PostAsJsonAsync($"/api/jobs/{id}/recruiter-email", new { recipient = "jane@contoso.example" });

        Assert.True(email.IsSuccessStatusCode, await email.Content.ReadAsStringAsync());
        Assert.Equal(["JobAnalysis", "RecruiterEmail"], model.Requests.Select(request => request.JsonSchemaName));
        var job = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");
        Assert.Equal(88, job.GetProperty("match").GetProperty("score").GetInt32());
        Assert.Equal(["C#", "Kafka"], Strings(job.GetProperty("match").GetProperty("matchedSkills")));
        var run = (await client.GetFromJsonAsync<JsonElement>("/api/agent-runs")).EnumerateArray().Single(entry => entry.GetProperty("workflow").GetString() == "DraftRecruiterEmail");
        Assert.Equal(["MatchJobTool", "GenerateCoverLetterTool"], run.GetProperty("toolCalls").EnumerateArray().Select(call => call.GetProperty("toolName").GetString()!));
    }

    private static async Task<JsonElement> UpdateScoreAsync(HttpClient client, Guid id)
    {
        var response = await client.PostAsync($"/api/jobs/{id}/score", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static int Score(JsonElement analysed) => analysed.GetProperty("job").GetProperty("match").GetProperty("score").GetInt32();

    private static string Status(JsonElement analysed) => analysed.GetProperty("job").GetProperty("status").GetString()!;

    private static string[] Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    private static async Task<JsonElement> AnalyseAsync(HttpClient client, Guid id)
    {
        var response = await client.PostAsync($"/api/jobs/{id}/analyze", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<Guid> CreateJobAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            title = "Backend Engineer",
            company = "Contoso GmbH",
            location = "Berlin, Germany",
            source = "MANUAL",
            description = "We need C# and Kafka experience."
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task AddVerifiedSkillAsync(HttpClient client, string name)
    {
        var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name, value = name, sourceReference = "Test setup" });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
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

    private sealed class FitApiFactory : WebApplicationFactory<Program>
    {
        private readonly ScriptedModel model;
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-fit-api-tests-{Guid.NewGuid():N}");

        public FitApiFactory(ScriptedModel model, int? qualificationThreshold = null)
        {
            this.model = model;
            Environment.SetEnvironmentVariable("Storage__DataDirectory", dataDirectory);
            Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
            Environment.SetEnvironmentVariable("Runtime__QualificationThreshold", qualificationThreshold?.ToString());
            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ILlmProviderResolver>();
                services.AddSingleton<ILlmProviderResolver>(model);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("Storage__DataDirectory", null);
            Environment.SetEnvironmentVariable("Runtime__Mode", null);
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", null);
            Environment.SetEnvironmentVariable("Runtime__QualificationThreshold", null);
            if (Directory.Exists(dataDirectory)) { try { Directory.Delete(dataDirectory, true); } catch { /* best effort */ } }
        }
    }

    /// <summary>
    /// A configured language model. It reads every posting the same way, and would give a different score each time
    /// it were asked for one, as a model may.
    /// </summary>
    private sealed class ScriptedModel(string analysis) : ILlmProvider, ILlmProviderResolver
    {
        public List<LlmRequest> Requests { get; } = [];
        public string Name => "OpenAI";
        public bool IsConfigured => true;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var answer = request.JsonSchemaName switch
            {
                "JobAnalysis" => analysis,
                "JobMatch" => $$"""{"score":{{(Requests.Count * 37) % 101}},"matchedSkills":["C#","Kafka","Docker"],"missingSkills":[],"reason":"r"}""",
                "RecruiterEmail" => """{"subject":"Backend Engineer","body":"Hello, I am writing about the Backend Engineer role at Contoso GmbH."}""",
                _ => "{}"
            };
            return Task.FromResult(new LlmResponse(answer, "OpenAI", "test-model"));
        }

        public Task<ILlmProvider> ResolveAsync(CancellationToken cancellationToken) => Task.FromResult<ILlmProvider>(this);
    }
}
