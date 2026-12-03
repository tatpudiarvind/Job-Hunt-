using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArvindJobHunter.Agents.Llm;
using ArvindJobHunter.Api.Diagnostics;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Resume;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// The setup check: each part passes or fails on its own, with what to do; nothing is called or sent; and the bundle the
/// user saves holds no secret this installation knows.
/// </summary>
public sealed class DiagnosticsTests : IDisposable
{
    private const string ApiKey = "sk-planted-api-key-0123456789";
    private const string ConfigKey = "planted-config-key-9876";
    private const string WorkerSecret = "planted-worker-secret-5555";
    // A secret that the JSON writer escapes (+ becomes \u002B), as a base64 key would.
    private const string GoogleSecret = "planted+google+secret/7777=";
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-diagnostics-{Guid.NewGuid():N}");
    private readonly FollowUpTaskStatus followUps = new();
    private RuntimeSettings settings = new();
    private WorkerOptions worker = new();
    private Func<HttpResponseMessage> workerAnswer = () => new HttpResponseMessage(HttpStatusCode.OK);
    private long lowSpace;
    private long tooLittleSpace;

    public DiagnosticsTests()
    {
        Directory.CreateDirectory(dataDirectory);
        followUps.Started(true, TimeSpan.FromMinutes(60));
        followUps.Ran(Now.AddMinutes(-20), null);
    }

    public void Dispose()
    {
        try { Directory.Delete(dataDirectory, true); } catch { /* best effort */ }
    }

    private DiagnosticsService Service(string? folder = null) => new(
        new DiagnosticsOptions(folder ?? dataDirectory, lowSpace, tooLittleSpace),
        new FixedSettings(settings), worker, new StubFactory(() => workerAnswer()), followUps,
        new FixedGoogle(new GoogleOAuthConfiguration("client-id", GoogleSecret, "http://localhost:5228/api/integrations/google/callback")),
        new OpenAiOptions { ApiKey = ConfigKey }, new FixedClock(Now));

    private async Task<DiagnosticCheck> CheckAsync(string key, string? folder = null) => (await Service(folder).CheckAsync(CancellationToken.None)).Checks.Single(check => check.Key == key);

    [Fact]
    public async Task EveryPartInOrder_PassesItsCheck_AndTheReportNamesTheVersions()
    {
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "jobs.json"), "[]");
        worker = new WorkerOptions { BaseUrl = "http://localhost:5299", SharedSecret = WorkerSecret };

        var report = await Service().CheckAsync(CancellationToken.None);

        Assert.Equal(["DATA_FOLDER", "DATA_FILES", "WORKER", "AI_PROVIDER", "FOLLOW_UPS"], report.Checks.Select(check => check.Key));
        Assert.All(report.Checks, check => Assert.Equal(DiagnosticsService.Ok, check.Status));
        Assert.Equal("1 file(s) read; none is damaged.", report.Checks[1].Detail);
        Assert.Equal("The last check finished at 2026-12-01 08:40 UTC; it runs every 60 minutes.", report.Checks[4].Detail);
        Assert.StartsWith(".NET", report.Runtime);
        Assert.Equal(Now, report.CheckedAt);
    }

    [Fact]
    public async Task TheDataFolder_FailsWhenItIsMissing_AndWarnsOrFailsWhenSpaceRunsLow()
    {
        var missing = Path.Combine(dataDirectory, "missing");
        Assert.Equal((DiagnosticsService.Fail, DiagnosticsService.Fail), ((await CheckAsync("DATA_FOLDER", missing)).Status, (await CheckAsync("DATA_FILES", missing)).Status));

        lowSpace = long.MaxValue;
        Assert.Equal(DiagnosticsService.Warn, (await CheckAsync("DATA_FOLDER")).Status);
        tooLittleSpace = long.MaxValue;
        var full = await CheckAsync("DATA_FOLDER");
        Assert.Equal(DiagnosticsService.Fail, full.Status);
        Assert.EndsWith("Saving may fail; free some space.", full.Detail);
        Assert.Empty(Directory.GetFiles(dataDirectory, ".setup-check-*"));
    }

    [Fact]
    public async Task ADataFileThatIsNotJson_FailsTheCheck_AndOneSetAsideEarlierIsReported()
    {
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "applications.json"), "[]");
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "jobs.corrupt.20261130080000.json"), "{");
        var earlier = await CheckAsync("DATA_FILES");
        Assert.Equal((DiagnosticsService.Warn, "1 file(s) read. Found damaged earlier and set aside: jobs.corrupt.20261130080000.json. The audit log on the Activity page says when."),
            (earlier.Status, earlier.Detail));

        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "jobs.json"), "[{\"id\": ");
        var broken = await CheckAsync("DATA_FILES");

        Assert.Equal(DiagnosticsService.Fail, broken.Status);
        Assert.StartsWith("1 file(s) read; jobs.json cannot be read as JSON.", broken.Detail);
    }

    [Fact]
    public async Task TheWorker_IsOffWithoutSettings_AndFailsWhenItRefusesOrDoesNotAnswer()
    {
        Assert.Equal(DiagnosticsService.Off, (await CheckAsync("WORKER")).Status);
        worker = new WorkerOptions { BaseUrl = "http://localhost:5299", SharedSecret = WorkerSecret };

        workerAnswer = () => new HttpResponseMessage(HttpStatusCode.Forbidden);
        var refused = await CheckAsync("WORKER");
        workerAnswer = () => throw new HttpRequestException("No connection could be made.");
        var silent = await CheckAsync("WORKER");

        Assert.Equal((DiagnosticsService.Fail, "http://localhost:5299 answered 403 Forbidden. Check that Worker:SharedSecret is the same for the API and the Worker."), (refused.Status, refused.Detail));
        Assert.Equal((DiagnosticsService.Fail, "http://localhost:5299 does not answer: No connection could be made. Start the Worker; jobhunter.ps1 starts it."), (silent.Status, silent.Detail));
    }

    [Theory]
    [InlineData("Demo", "", "", "OK")]
    [InlineData("OpenAI", "", "https://api.openai.com/v1/", "FAIL")]
    [InlineData("OpenAI", ApiKey, "https://gateway.example.com/v1?api-key=x", "FAIL")]
    [InlineData("OpenAI", ApiKey, "http://llm.example.com/v1/", "WARN")]
    [InlineData("Claude", ApiKey, "https://api.example.com/v1/", "WARN")]
    [InlineData("Gemini", ApiKey, "https://generativelanguage.googleapis.com/v1beta/openai/", "OK")]
    public async Task TheAiProvider_IsCheckedFromItsSettings_WithoutACall(string provider, string key, string baseUrl, string status)
    {
        settings = new RuntimeSettings { LlmProvider = provider, LlmDisplayName = provider, LlmApiKey = key, LlmBaseUrl = baseUrl, LlmModel = "test-model" };

        var check = await CheckAsync("AI_PROVIDER");

        Assert.Equal(status, check.Status);
        Assert.DoesNotContain(ApiKey, check.Detail);
        Assert.DoesNotContain("api-key=x", check.Detail);
    }

    [Fact]
    public async Task TheFollowUpCheck_SaysWhenItIsOff_WhenItFailed_AndWhenItHasNotRunForTooLong()
    {
        followUps.Ran(Now.AddMinutes(-10), "The disk is full.");
        var failed = await CheckAsync("FOLLOW_UPS");
        followUps.Ran(Now.AddHours(-3), null);
        var stale = await CheckAsync("FOLLOW_UPS");
        followUps.Started(false, TimeSpan.FromMinutes(60));
        var off = await CheckAsync("FOLLOW_UPS");

        Assert.Equal((DiagnosticsService.Warn, "The last check, at 2026-12-01 08:50 UTC, failed: The disk is full. The next one tries again; it runs every 60 minutes."), (failed.Status, failed.Detail));
        Assert.Equal((DiagnosticsService.Warn, "The last check finished at 2026-12-01 06:00 UTC, although it runs every 60 minutes."), (stale.Status, stale.Detail));
        Assert.Equal(DiagnosticsService.Off, off.Status);
        Assert.Equal(DiagnosticsService.Warn, (await new DiagnosticsService(new DiagnosticsOptions(dataDirectory), new FixedSettings(settings), worker, new StubFactory(() => workerAnswer()),
            new FollowUpTaskStatus(), new FixedGoogle(new GoogleOAuthConfiguration("", "", "")), new OpenAiOptions(), new FixedClock(Now)).CheckAsync(CancellationToken.None)).Checks[4].Status);
    }

    [Fact]
    public async Task TheBundle_HoldsTheChecksSettingsAndTheEndOfTheLog_AndNoSecretThisInstallationKnows()
    {
        settings = new RuntimeSettings { LlmProvider = "OpenAI", LlmDisplayName = "Gateway", LlmApiKey = ApiKey, LlmBaseUrl = "https://jordan:pw-in-url@llm.example.com/v1/?token=abc", LlmModel = "test-model" };
        worker = new WorkerOptions { BaseUrl = "http://localhost:5299", SharedSecret = WorkerSecret };
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var logs = Directory.CreateDirectory(Path.Combine(dataDirectory, "logs"));
        var lines = Enumerable.Range(1, 250).Select(i => $"line {i}").ToList();
        lines.AddRange([
            $"The key {ApiKey} and the config key {ConfigKey} were used",
            $"X-Worker-Secret: {WorkerSecret}; the Google secret \"{GoogleSecret}\"",
            "Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.signature",
            $"The resume is at {Path.Combine(home, "Documents", "Resume.docx")}"
        ]);
        await File.WriteAllLinesAsync(Path.Combine(logs.FullName, "jobhunter-api-20261201.md"), lines);

        var bundle = Encoding.UTF8.GetString(await Service().BundleAsync(CancellationToken.None));

        foreach (var secret in new[] { ApiKey, ConfigKey, WorkerSecret, GoogleSecret, "pw-in-url", "eyJhbGciOiJIUzI1NiJ9" }) Assert.DoesNotContain(secret, bundle);
        Assert.DoesNotContain(home, bundle, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(JsonEncodedText.Encode(home).ToString(), bundle, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(bundle);
        var root = document.RootElement;
        Assert.Equal(5, root.GetProperty("report").GetProperty("checks").GetArrayLength());
        Assert.True(root.GetProperty("settings").GetProperty("llmApiKeySet").GetBoolean());
        Assert.Equal("https://llm.example.com/v1/", root.GetProperty("settings").GetProperty("llmBaseUrl").GetString());
        var logLines = root.GetProperty("log").GetProperty("lines").EnumerateArray().Select(line => line.GetString()!).ToList();
        Assert.Equal(DiagnosticsService.LogLines, logLines.Count);
        Assert.Equal("line 55", logLines[0]);
        Assert.Contains("%USERPROFILE%", logLines[^1]);
        // Read back as text, the lines hold no secret either, also none the file held only in its escaped form.
        foreach (var secret in new[] { ApiKey, ConfigKey, WorkerSecret, GoogleSecret }) Assert.DoesNotContain(secret, string.Join("\n", logLines));
        Assert.Contains(logLines, line => line.EndsWith("the Google secret \"[secret]\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheApi_GivesTheCheckAndTheBundleOnlyToTheSignedInUser_AndHealthSaysOnlyThatItAnswers()
    {
        using var factory = new ApiFactory();
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/diagnostics")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/diagnostics/bundle")).StatusCode);
        var health = await anonymous.GetFromJsonAsync<JsonElement>("/health");
        Assert.Equal(["status"], health.EnumerateObject().Select(property => property.Name));

        var client = factory.CreateClient();
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        (await client.PostAsJsonAsync("/api/auth/setup", credentials)).EnsureSuccessStatusCode();
        var login = await (await client.PostAsJsonAsync("/api/auth/login", credentials)).Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());

        var report = await client.GetFromJsonAsync<JsonElement>("/api/diagnostics");
        var checks = report.GetProperty("checks").EnumerateArray().ToDictionary(check => check.GetProperty("key").GetString()!, check => check.GetProperty("status").GetString());
        Assert.Equal(("OK", "OK", "OK"), (checks["DATA_FOLDER"], checks["DATA_FILES"], checks["AI_PROVIDER"]));
        var bundle = await client.GetAsync("/api/diagnostics/bundle");
        bundle.EnsureSuccessStatusCode();
        Assert.Equal("application/json", bundle.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("jobhunter-diagnostics-", bundle.Content.Headers.ContentDisposition!.FileNameStar ?? bundle.Content.Headers.ContentDisposition.FileName);
        Assert.Equal("ArvindJobHunter", JsonDocument.Parse(await bundle.Content.ReadAsStringAsync()).RootElement.GetProperty("app").GetString());
    }

    [Fact]
    public async Task AFailureTheExceptionHandlerAnswers_CarriesTheReferenceOfItsLogLines_AndTheWebAppMayReadIt()
    {
        // The web app shows "(Reference: …)" for a 5xx from the X-Correlation-Id header. It runs on another origin,
        // so the header must survive the exception handler, and CORS must let the page read it.
        using var factory = new ApiFactory();
        using var failing = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<ISkillDemandSource>();
            services.AddScoped<ISkillDemandSource, FailingSkillDemand>();
        }));
        var client = failing.CreateClient();
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        (await client.PostAsJsonAsync("/api/auth/setup", credentials)).EnsureSuccessStatusCode();
        var login = await (await client.PostAsJsonAsync("/api/auth/login", credentials)).Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/analytics");
        request.Headers.Add("Origin", "http://localhost:4200");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        Assert.Equal("http://localhost:4200", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("X-Correlation-Id", Assert.Single(response.Headers.GetValues("Access-Control-Expose-Headers")), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("could not be read", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private sealed class FailingSkillDemand : ISkillDemandSource
    {
        public Task<SkillDemandReport> SkillDemandAsync(CancellationToken cancellationToken, DateTimeOffset? from = null, DateTimeOffset? to = null) =>
            throw new IOException("The jobs file could not be read.");
    }

    private sealed class FixedSettings(RuntimeSettings settings) : IRuntimeSettingsProvider
    {
        public Task<RuntimeSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(settings);
        public Task SaveAsync(RuntimeSettings settings, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedGoogle(GoogleOAuthConfiguration configuration) : IGoogleOAuthSettingsProvider
    {
        public Task<GoogleOAuthConfiguration> GetAsync(CancellationToken cancellationToken) => Task.FromResult(configuration);
        public Task SaveAsync(GoogleOAuthConfiguration configuration, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StubFactory(Func<HttpResponseMessage> answer) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(answer)) { BaseAddress = new Uri("http://localhost:5299/") };

        private sealed class Handler(Func<HttpResponseMessage> answer) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer());
        }
    }
}
