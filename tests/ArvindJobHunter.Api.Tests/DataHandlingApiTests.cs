using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Contracts.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// What leaves the computer and what a backup holds: a resume can be read without the configured model, the
/// provider's address must be a web address, and an export carries every data file and no secret.
/// </summary>
public sealed class DataHandlingApiTests
{
    private const string Password = "correct-horse-battery-staple";
    private const string ApiKey = "sk-test-0123456789abcdef";
    private const string GoogleSecret = "GOCSPX-test-client-secret";

    [Fact]
    public async Task AResumeReadOnThisComputer_IsNotSentToTheConfiguredModel_AndTheAuditTrailSaysWhoReadIt()
    {
        var model = new ScriptedModel("""{"name":"Jordan Avery","skills":["C#"]}""");
        using var factory = new DataApiFactory(model);
        var (client, _) = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);

        var onThisComputer = await client.PostAsync("/api/candidate-profile/import/preview?builtInRulesOnly=true", null);

        Assert.True(onThisComputer.IsSuccessStatusCode, await onThisComputer.Content.ReadAsStringAsync());
        var preview = await onThisComputer.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("HEURISTIC", preview.GetProperty("method").GetString());
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("llmProvider").ValueKind);
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("llmModel").ValueKind);
        Assert.Contains(preview.GetProperty("items").EnumerateArray(), item => item.GetProperty("name").GetString() == "Azure");
        Assert.Empty(model.Requests);

        // Without that choice the same resume goes to the model, as the import page says it will.
        var sent = await client.PostAsync("/api/candidate-profile/import/preview", null);
        Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync());
        Assert.Equal("LLM", (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("method").GetString());
        Assert.Single(model.Requests);

        var previews = (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray()
            .Where(entry => entry.GetProperty("action").GetString() == "RESUME_IMPORT_PREVIEWED")
            .Select(entry => entry.GetProperty("details").GetString()!)
            .ToList();
        Assert.Equal(2, previews.Count);
        Assert.Single(previews, details => details.Contains("read by built-in rules at the user's choice; nothing saved"));
        Assert.Single(previews, details => details.Contains("read by OpenAI test-model; nothing saved"));
    }

    [Fact]
    public async Task AProviderAddress_MustBeAWebAddressWithoutCredentials_AndARefusedOneIsNotSaved()
    {
        using var factory = new DataApiFactory();
        var (client, _) = await SignedInClientAsync(factory);
        (string Address, string Reason)[] refused =
        [
            ("ftp://llm.example.com/v1/", "Base URL must start with https:// or http://."),
            ("file:///C:/models/", "Base URL must start with https:// or http://."),
            ("localhost:11434/v1/", "Base URL must start with https:// or http://."),
            ("llm.example.com/v1/", "Base URL must be an absolute URL."),
            ("https://jordan:hunter2@llm.example.com/v1/", "Base URL must not contain a user name or a password. Enter the key in the API key field.")
        ];

        foreach (var (address, reason) in refused)
        {
            var response = await SaveProviderAsync(client, address);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
            Assert.Equal(reason, Assert.Single(errors.GetProperty("llmBaseUrl").EnumerateArray()).GetString());
        }

        var settings = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        Assert.Equal("Demo", settings.GetProperty("llmProvider").GetString());
        Assert.False(settings.GetProperty("llmConfigured").GetBoolean());
        // Nothing of a refused address is kept, so the password written into one is in no log of what was saved.
        var audit = await client.GetStringAsync("/api/audit-logs");
        Assert.DoesNotContain("SETTINGS_UPDATED", audit);
        Assert.DoesNotContain("hunter2", audit);
    }

    [Fact]
    public async Task PlainHttpToAnotherComputer_IsAllowed_AndTheSettingsSayWhatItExposes()
    {
        using var factory = new DataApiFactory();
        var (client, _) = await SignedInClientAsync(factory);

        var saved = await SaveProviderAsync(client, "http://llm.example.com:8080/v1/");

        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var warning = (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("llmWarning").GetString();
        Assert.Equal(
            "The provider address uses http, so the API key and everything sent to llm.example.com travel unencrypted. Use https unless the provider runs on your own network.",
            warning);
        Assert.Equal(warning, (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("llmWarning").GetString());

        // A model server on this computer is reached over http as a matter of course, and https needs no remark.
        foreach (var address in new[] { "http://localhost:11434/v1/", "http://127.0.0.1:11434/v1/", "http://[::1]:11434/v1/", "https://llm.example.com/v1/" })
        {
            var response = await SaveProviderAsync(client, address);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            Assert.Equal(JsonValueKind.Null, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("llmWarning").ValueKind);
        }

        // With the offline provider the address is not used, so there is nothing to warn about.
        (await SaveProviderAsync(client, "http://llm.example.com:8080/v1/")).EnsureSuccessStatusCode();
        var offline = await client.PutAsJsonAsync("/api/settings", new { llmProvider = "Demo", llmDisplayName = "Demo" });
        Assert.True(offline.IsSuccessStatusCode, await offline.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, (await offline.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("llmWarning").ValueKind);
    }

    [Fact]
    public async Task ABackup_HoldsEveryDataFileAndNoSecret_AndBringsBackTheSearchPreferencesAndTheBrowserApplications()
    {
        using var factory = new DataApiFactory();
        var (client, recoveryCode) = await SignedInClientAsync(factory);

        // Use the application the way a person does, so that it writes its data files.
        await UploadResumeAsync(client);
        (await client.PutAsJsonAsync("/api/candidate-profile", new { name = "Jordan Avery", currentRole = "Backend Engineer", currentCompany = "Contoso" })).EnsureSuccessStatusCode();
        var fact = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = "C#", value = "C#", sourceReference = "Test setup" });
        fact.EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/candidate-profile/facts/{(await fact.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();
        var job = await client.PostAsJsonAsync("/api/jobs", new
        {
            title = "Backend Engineer",
            company = "Contoso GmbH",
            location = "Berlin, Germany",
            source = "MANUAL",
            url = "https://careers.example.com/jobs/backend-engineer",
            description = "We need C# and Azure experience. Visa sponsorship available."
        });
        Assert.Equal(HttpStatusCode.Created, job.StatusCode);
        var jobId = (await job.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/jobs/{jobId}/prepare", null)).EnsureSuccessStatusCode();
        var submission = await client.PostAsJsonAsync($"/api/submissions/jobs/{jobId}/prepare", new { adapter = (string?)null });
        Assert.True(submission.IsSuccessStatusCode, await submission.Content.ReadAsStringAsync());
        var submissionId = (await submission.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var preferences = new
        {
            preferredCountries = new[] { "Germany", "Netherlands" },
            linkedInProfileUrl = "https://www.linkedin.com/in/jordan-avery",
            preferredRoles = new[] { "Backend Engineer" },
            workMode = "Remote",
            salaryExpectation = "EUR 90,000",
            workAuthorization = "Needs visa sponsorship"
        };
        (await client.PutAsJsonAsync("/api/settings/job-search-preferences", preferences)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync("/api/settings/google-oauth", new { clientId = "client-id.apps.googleusercontent.com", clientSecret = GoogleSecret, redirectUri = "http://localhost:5228/api/integrations/google/callback" })).EnsureSuccessStatusCode();
        // Last, so that nothing above is sent anywhere: from here on a provider with a key is selected.
        (await SaveProviderAsync(client, "https://llm.example.com/v1/")).EnsureSuccessStatusCode();

        var export = await client.GetAsync("/api/data/export");

        Assert.True(export.IsSuccessStatusCode, await export.Content.ReadAsStringAsync());
        var archive = await export.Content.ReadAsByteArrayAsync();
        var exported = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                using var reader = new StreamReader(entry.Open());
                exported[entry.FullName] = await reader.ReadToEndAsync();
            }
        }

        // Every data file the application wrote is in the backup, except the three that hold secrets.
        string[] secretFiles = ["account.json", "google-token.json", "secrets.json"];
        var written = Directory.GetFiles(factory.DataDirectory, "*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToList();
        Assert.Contains("account.json", written);
        Assert.Contains("secrets.json", written);
        Assert.Contains("submissions.json", written);
        Assert.Contains("job-search-preferences.json", written);
        Assert.Equal(written.Except(secretFiles, StringComparer.OrdinalIgnoreCase), exported.Keys.Where(name => name != "manifest.json").Order(StringComparer.Ordinal));
        Assert.DoesNotContain(secretFiles, exported.ContainsKey);

        // No secret is in any exported file: not the API key, the Google client secret, the password or the recovery code.
        var everything = string.Join("\n", exported.Values);
        Assert.DoesNotContain(ApiKey, everything);
        Assert.DoesNotContain(GoogleSecret, everything);
        Assert.DoesNotContain(Password, everything);
        Assert.DoesNotContain(recoveryCode, everything);
        Assert.DoesNotContain(recoveryCode.Replace("-", ""), everything);
        using (var settings = JsonDocument.Parse(exported["settings.json"]))
        {
            Assert.Equal("", settings.RootElement.GetProperty("data").GetProperty("llmApiKey").GetString());
            Assert.Equal("OpenAI", settings.RootElement.GetProperty("data").GetProperty("llmProvider").GetString());
        }

        // Change what was saved, then restore the backup.
        (await client.PutAsJsonAsync("/api/settings/job-search-preferences", new { preferredCountries = new[] { "Singapore" }, preferredRoles = Array.Empty<string>() })).EnsureSuccessStatusCode();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(archive);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(file, "file", "export.zip");

        var import = await client.PostAsync("/api/data/import", form);

        Assert.True(import.IsSuccessStatusCode, await import.Content.ReadAsStringAsync());
        var imported = (await import.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("importedFiles").EnumerateArray().Select(name => name.GetString()!).ToList();
        Assert.Contains("job-search-preferences.json", imported);
        Assert.Contains("submissions.json", imported);
        var restored = await client.GetFromJsonAsync<JsonElement>("/api/settings/job-search-preferences");
        Assert.Equal(["Germany", "Netherlands"], restored.GetProperty("preferredCountries").EnumerateArray().Select(c => c.GetString()!));
        Assert.Equal(["Backend Engineer"], restored.GetProperty("preferredRoles").EnumerateArray().Select(r => r.GetString()!));
        Assert.Equal("https://www.linkedin.com/in/jordan-avery", restored.GetProperty("linkedInProfileUrl").GetString());
        Assert.Equal(("Remote", "EUR 90,000", "Needs visa sponsorship"),
            (restored.GetProperty("workMode").GetString(), restored.GetProperty("salaryExpectation").GetString(), restored.GetProperty("workAuthorization").GetString()));
        var submissions = (await client.GetFromJsonAsync<JsonElement>("/api/submissions")).EnumerateArray().ToList();
        Assert.Equal(submissionId, Assert.Single(submissions).GetProperty("id").GetGuid());
        // The key that was saved on this computer is still there: a backup has none to put in its place.
        Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("llmConfigured").GetBoolean());
    }

    [Fact]
    public async Task WhatIsSentToTheProvider_GoesToTheSavedAddressOnly_ARedirectIsReportedAndNotFollowed()
    {
        // A provider on this computer that answers with a redirect. Had it been followed, the second address would
        // have received the posting and answered the analysis.
        var asked = new ConcurrentQueue<string>();
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        await using var provider = builder.Build();
        provider.Run(async context =>
        {
            asked.Enqueue(context.Request.Path);
            if (context.Request.Path == "/v1/chat/completions")
            {
                context.Response.StatusCode = StatusCodes.Status307TemporaryRedirect;
                context.Response.Headers.Location = "/elsewhere/chat/completions?token=abc123";
                return;
            }

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"model":"m","choices":[{"message":{"content":"{\"requiredSkills\":[\"C#\"],\"niceToHaveSkills\":[],\"seniorityLevel\":\"Senior\",\"summary\":\"s\",\"responsibilities\":[]}"}}]}""");
        });
        await provider.StartAsync();
        var address = provider.Urls.Single();

        using var factory = new DataApiFactory();
        var (client, _) = await SignedInClientAsync(factory);
        var job = await client.PostAsJsonAsync("/api/jobs", new { title = "Backend Engineer", company = "Contoso GmbH", location = "Berlin, Germany", source = "MANUAL", description = "We need C# and Azure experience." });
        Assert.Equal(HttpStatusCode.Created, job.StatusCode);
        var jobId = (await job.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await SaveProviderAsync(client, $"{address}/v1/")).EnsureSuccessStatusCode();

        var analyzed = await client.PostAsync($"/api/jobs/{jobId}/analyze", null);

        Assert.Equal(HttpStatusCode.BadGateway, analyzed.StatusCode);
        var detail = (await analyzed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
        Assert.Contains($"Gateway answered with a redirect (307) to {address}/elsewhere/chat/completions. Redirects are not followed, so nothing was sent there.", detail);
        Assert.DoesNotContain("abc123", detail);
        Assert.Equal(["/v1/chat/completions"], asked);
        // The job was not analysed with an answer from somewhere else.
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{jobId}")).GetProperty("analysis").ValueKind);
    }

    private static Task<HttpResponseMessage> SaveProviderAsync(HttpClient client, string address) =>
        client.PutAsJsonAsync("/api/settings", new { llmProvider = "OpenAI", llmDisplayName = "Gateway", llmBaseUrl = address, llmApiKey = ApiKey, llmModel = "test-model" });

    /// <summary>Creates the account and signs in. Also returns the recovery code that was shown for it.</summary>
    private static async Task<(HttpClient Client, string RecoveryCode)> SignedInClientAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var credentials = new { username = "jordan", password = Password };
        var setup = await client.PostAsJsonAsync("/api/auth/setup", credentials);
        setup.EnsureSuccessStatusCode();
        var recoveryCode = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!;
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        return (client, recoveryCode);
    }

    private static async Task UploadResumeAsync(HttpClient client)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(TestDocuments.Docx(
            "Jordan Avery", "Backend engineer with nine years of experience building payment services for European banks.", "Skills", "C#, Azure, Docker"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        form.Add(file, "file", "Resume.docx");
        var response = await client.PostAsync("/api/settings/master-resume", form);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private sealed class DataApiFactory : WebApplicationFactory<Program>
    {
        private readonly ScriptedModel? model;

        public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), $"ajh-data-api-tests-{Guid.NewGuid():N}");

        /// <param name="model">Stands in for a configured language model; the offline Demo provider is used otherwise.</param>
        public DataApiFactory(ScriptedModel? model = null)
        {
            this.model = model;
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
                services.RemoveAll<IBrowserApplyClient>();
                services.AddSingleton<IBrowserApplyClient>(new StubBrowser());
                if (model is null) return;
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
            if (Directory.Exists(DataDirectory)) { try { Directory.Delete(DataDirectory, true); } catch { /* best effort */ } }
        }
    }

    /// <summary>Stands in for the browser worker: a form is "prepared" without opening a browser, and nothing is ever submitted.</summary>
    private sealed class StubBrowser : IBrowserApplyClient
    {
        public Task<FillPreviewResponse> PrepareAsync(FillPreviewRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new FillPreviewResponse("session-1", "Generic", [], [], null));

        public Task BindAsync(string sessionId, string payloadHash, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<SubmitResponse> SubmitAsync(SubmitRequest request, CancellationToken cancellationToken) => throw new NotSupportedException("Tests must never submit.");
        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<DownloadedFile>> DownloadsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DownloadedFile>>([]);
        public Task<CapturedJobPage?> CaptureAsync(CancellationToken cancellationToken) => Task.FromResult<CapturedJobPage?>(null);
        public Task<PageLinks?> LinksAsync(CancellationToken cancellationToken) => Task.FromResult<PageLinks?>(null);
    }

    /// <summary>A configured language model that always gives the same answer and records what it was sent.</summary>
    private sealed class ScriptedModel(string answer) : ILlmProvider, ILlmProviderResolver
    {
        public List<LlmRequest> Requests { get; } = [];
        public string Name => "OpenAI";
        public bool IsConfigured => true;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new LlmResponse(answer, "OpenAI", "test-model"));
        }

        public Task<ILlmProvider> ResolveAsync(CancellationToken cancellationToken) => Task.FromResult<ILlmProvider>(this);
    }
}
