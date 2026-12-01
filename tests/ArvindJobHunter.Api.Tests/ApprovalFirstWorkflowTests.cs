using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArvindJobHunter.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), $"ajh-api-tests-{Guid.NewGuid():N}");

    public ApiFactory()
    {
        // Program.cs reads Storage:DataDirectory before the host is built; environment variables are the
        // only provider guaranteed to be present at that point under WebApplicationFactory.
        Environment.SetEnvironmentVariable("Storage__DataDirectory", DataDirectory);
        Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
        Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
        // Build the host now, while the variables point at this factory's directory. Otherwise a test that disposes
        // another factory first (which clears the variables) would make this host fall back to a shared folder.
        _ = Server;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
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

public sealed class ApprovalFirstWorkflowTests : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ApiFactory factory;

    public ApprovalFirstWorkflowTests(ApiFactory factory) => this.factory = factory;

    private static async Task<JsonElement> ApplicationOfAsync(HttpClient client, Guid jobId) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/applications")).EnumerateArray().Single(a => a.GetProperty("jobId").GetGuid() == jobId);

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = factory.CreateClient();
        var status = await client.GetFromJsonAsync<JsonElement>("/api/auth/status");
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        if (!status.GetProperty("configured").GetBoolean())
        {
            var setup = await client.PostAsJsonAsync("/api/auth/setup", credentials);
            Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());
        }
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        return client;
    }

    [Fact]
    public async Task Unauthenticated_ProtectedEndpoint_Returns401()
    {
        var response = await factory.CreateClient().GetAsync("/api/jobs");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Host_UsesIsolatedTempDataDirectory()
    {
        var client = await AuthenticatedClientAsync();
        var settings = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        Assert.Equal(Path.GetFullPath(factory.DataDirectory), Path.GetFullPath(settings.GetProperty("dataDirectory").GetString()!));
        Assert.False(File.Exists(Path.Combine(factory.DataDirectory, "candidate.json")));
    }

    [Fact]
    public async Task FirstRun_StartsWithoutProfileOrVerifiedFacts()
    {
        var client = await AuthenticatedClientAsync();

        var profile = await client.GetAsync("/api/candidate-profile");
        Assert.Equal(HttpStatusCode.NotFound, profile.StatusCode);

        var facts = await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts");
        Assert.Equal(0, facts.GetArrayLength());
    }

    [Fact]
    public async Task Settings_CanPersistOpenAiCompatibleConfiguration_AndPreserveStoredApiKey()
    {
        using var isolatedFactory = new ApiFactory();
        var client = isolatedFactory.CreateClient();
        var status = await client.GetFromJsonAsync<JsonElement>("/api/auth/status");
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        if (!status.GetProperty("configured").GetBoolean())
        {
            var setup = await client.PostAsJsonAsync("/api/auth/setup", credentials);
            Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());

        var updated = await client.PutAsJsonAsync("/api/settings", new
        {
            mode = "DEMO",
            llmProvider = "OpenAI",
            llmDisplayName = "Local Gateway",
            llmBaseUrl = "http://localhost:11434/v1/",
            llmApiKey = "secret-key",
            llmModel = "llama3.1:8b",
            masterResumePath = ""
        });
        updated.EnsureSuccessStatusCode();

        var settings = await client.GetFromJsonAsync<JsonElement>("/api/settings");
        Assert.Equal("OpenAI", settings.GetProperty("llmProvider").GetString());
        Assert.Equal("Local Gateway", settings.GetProperty("llmDisplayName").GetString());
        Assert.Equal("http://localhost:11434/v1/", settings.GetProperty("llmBaseUrl").GetString());
        Assert.Equal("llama3.1:8b", settings.GetProperty("llmModel").GetString());
        Assert.True(settings.GetProperty("llmConfigured").GetBoolean());

        var preserved = await client.PutAsJsonAsync("/api/settings", new
        {
            mode = "DEMO",
            llmProvider = "OpenAI",
            llmDisplayName = "Local Gateway",
            llmBaseUrl = "http://localhost:11434/v1/",
            llmApiKey = "",
            llmModel = "llama3.1:8b",
            masterResumePath = ""
        });
        preserved.EnsureSuccessStatusCode();
        var preservedBody = await preserved.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-key", preservedBody);
        Assert.DoesNotContain("secret-key", await updated.Content.ReadAsStringAsync());
        Assert.True(JsonDocument.Parse(preservedBody).RootElement.GetProperty("llmConfigured").GetBoolean());

        var persistedText = await File.ReadAllTextAsync(Path.Combine(isolatedFactory.DataDirectory, "settings.json"));
        Assert.DoesNotContain("secret-key", persistedText);
        var secretsText = await File.ReadAllTextAsync(Path.Combine(isolatedFactory.DataDirectory, "secrets.json"));
        Assert.DoesNotContain("secret-key", secretsText);
    }

    [Fact]
    public async Task GoogleOAuthSettings_DoNotReturnOrPersistTheClientSecretInPlainText()
    {
        using var isolatedFactory = new ApiFactory();
        var client = isolatedFactory.CreateClient();
        var status = await client.GetFromJsonAsync<JsonElement>("/api/auth/status");
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        if (!status.GetProperty("configured").GetBoolean())
        {
            var setup = await client.PostAsJsonAsync("/api/auth/setup", credentials);
            Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());

        var updated = await client.PutAsJsonAsync("/api/settings/google-oauth", new
        {
            clientId = "google-client-id",
            clientSecret = "super-secret-google-client-secret",
            redirectUri = "http://localhost:5228/api/integrations/google/callback"
        });
        updated.EnsureSuccessStatusCode();
        var updatedBody = await updated.Content.ReadAsStringAsync();
        Assert.DoesNotContain("super-secret-google-client-secret", updatedBody);

        var settings = await client.GetFromJsonAsync<JsonElement>("/api/settings/google-oauth");
        Assert.Equal("google-client-id", settings.GetProperty("clientId").GetString());
        Assert.Equal("http://localhost:5228/api/integrations/google/callback", settings.GetProperty("redirectUri").GetString());
        Assert.True(settings.GetProperty("clientSecretConfigured").GetBoolean());
        Assert.True(settings.GetProperty("configured").GetBoolean());
        Assert.False(settings.TryGetProperty("clientSecret", out _));

        var publicSettings = await File.ReadAllTextAsync(Path.Combine(isolatedFactory.DataDirectory, "google-oauth.json"));
        Assert.DoesNotContain("super-secret-google-client-secret", publicSettings);
        var secretsText = await File.ReadAllTextAsync(Path.Combine(isolatedFactory.DataDirectory, "secrets.json"));
        Assert.DoesNotContain("super-secret-google-client-secret", secretsText);
    }

    [Fact]
    public async Task FullPipeline_RequiresApprovalBeforeExecution_AndIsIdempotent()
    {
        var client = await AuthenticatedClientAsync();

        foreach (var skill in new[] { "C#", ".NET", "ASP.NET Core", "Azure", "Microservices", "LLMs", "RAG" })
        {
            var createdFact = await client.PostAsJsonAsync("/api/candidate-profile/facts", new
            {
                factType = "SKILL",
                name = skill,
                value = skill,
                sourceReference = "Test setup"
            });
            createdFact.EnsureSuccessStatusCode();
            var fact = await createdFact.Content.ReadFromJsonAsync<JsonElement>();
            var verify = await client.PostAsync($"/api/candidate-profile/facts/{fact.GetProperty("id").GetGuid()}/verify", null);
            verify.EnsureSuccessStatusCode();
        }

        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            title = "Senior .NET Engineer",
            company = "Test GmbH",
            location = "Remote",
            source = "MANUAL",
            description = "Looking for C#, .NET, ASP.NET Core, Azure, microservices, LLMs and RAG experience. Kubernetes a plus."
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var job = await created.Content.ReadFromJsonAsync<JsonElement>();
        var jobId = job.GetProperty("id").GetGuid();
        Assert.Equal("DISCOVERED", job.GetProperty("status").GetString());

        // A resume change rewrites a paragraph of the resume on file and names verified facts, so both must exist.
        const string summary = "Senior engineer with ten years of experience building .NET services on Azure for business customers.";
        using (var form = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(TestDocuments.Docx("Jordan Avery", summary, "Skills", "C#, .NET, Azure"));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
            form.Add(file, "file", "Resume.docx");
            var uploaded = await client.PostAsync("/api/settings/master-resume", form);
            Assert.True(uploaded.IsSuccessStatusCode, await uploaded.Content.ReadAsStringAsync());
        }

        var analyzed = await client.PostAsync($"/api/jobs/{jobId}/analyze", null);
        analyzed.EnsureSuccessStatusCode();
        var pipeline = await analyzed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("QUALIFIED", pipeline.GetProperty("job").GetProperty("status").GetString());
        Assert.InRange(pipeline.GetProperty("job").GetProperty("match").GetProperty("score").GetInt32(), 60, 100);
        Assert.Equal("COMPLETED", pipeline.GetProperty("run").GetProperty("status").GetString());

        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);
        prepared.EnsureSuccessStatusCode();
        var preparedResult = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        // The changes wait for the user's decisions: nothing is put up for approval yet.
        Assert.Equal(JsonValueKind.Null, preparedResult.GetProperty("resumeApproval").ValueKind);
        Assert.Equal("DRAFT", preparedResult.GetProperty("coverLetter").GetProperty("status").GetString());
        var resumeId = preparedResult.GetProperty("resume").GetProperty("id").GetGuid();
        var change = Assert.Single(preparedResult.GetProperty("resume").GetProperty("changes").EnumerateArray());
        Assert.Equal(summary, change.GetProperty("oldText").GetString());
        Assert.NotEmpty(change.GetProperty("evidence").EnumerateArray());
        Assert.Equal(("c1", "PROPOSED"), (change.GetProperty("id").GetString(), change.GetProperty("decision").GetString()));
        Assert.Empty(preparedResult.GetProperty("notes").EnumerateArray());
        Assert.Equal("RESUME_PREPARED", (await ApplicationOfAsync(client, jobId)).GetProperty("status").GetString());

        var tooEarly = await client.PostAsync($"/api/resumes/{resumeId}/request-approval", null);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        var accepted = await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/c1/decision", new { status = "ACCEPTED" });
        accepted.EnsureSuccessStatusCode();
        var requested = await client.PostAsync($"/api/resumes/{resumeId}/request-approval", null);
        requested.EnsureSuccessStatusCode();
        var approval = await requested.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING", approval.GetProperty("status").GetString());
        var approvalId = approval.GetProperty("id").GetGuid();
        Assert.Equal("AWAITING_APPROVAL", (await ApplicationOfAsync(client, jobId)).GetProperty("status").GetString());

        var key = $"k-{Guid.NewGuid():N}";
        var premature = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/execute", new { idempotencyKey = key });
        Assert.Equal(HttpStatusCode.Conflict, premature.StatusCode);

        var approved = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/approve", new { note = "ok" });
        approved.EnsureSuccessStatusCode();
        Assert.Equal("APPROVED", (await approved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        // The application moves with the approval of its resume changes.
        var afterApproval = await ApplicationOfAsync(client, jobId);
        Assert.Equal("APPROVED", afterApproval.GetProperty("status").GetString());
        var lastMove = afterApproval.GetProperty("history").EnumerateArray().Last();
        Assert.Equal(("AWAITING_APPROVAL", "You approved the resume changes."), (lastMove.GetProperty("from").GetString(), lastMove.GetProperty("reason").GetString()));

        var executed = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/execute", new { idempotencyKey = key });
        executed.EnsureSuccessStatusCode();
        var receipt = await executed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SUCCESS", receipt.GetProperty("result").GetString());
        Assert.Equal("DEMO", receipt.GetProperty("mode").GetString());
        // Carrying the changes out does not take the application back to preparing: from there it can be marked applied.
        Assert.Equal("APPROVED", (await ApplicationOfAsync(client, jobId)).GetProperty("status").GetString());

        var replay = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/execute", new { idempotencyKey = key });
        replay.EnsureSuccessStatusCode();
        var replayReceipt = await replay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(receipt.GetProperty("id").GetGuid(), replayReceipt.GetProperty("id").GetGuid());

        var consumedApproval = await client.GetFromJsonAsync<JsonElement>($"/api/approvals/{approvalId}");
        Assert.Equal("CONSUMED", consumedApproval.GetProperty("status").GetString());

        var audit = await client.GetFromJsonAsync<JsonElement>("/api/audit-logs");
        var actions = audit.EnumerateArray().Select(a => a.GetProperty("action").GetString()).ToHashSet();
        Assert.Contains("EXECUTION_BLOCKED", actions);
        Assert.Contains("APPROVAL_APPROVED", actions);
        Assert.Contains("EXECUTION_SUCCESS", actions);
    }

    [Fact]
    public async Task ResetPassword_UpdatesStoredCredentials_AndInvalidatesOldSession()
    {
        using var isolatedFactory = new ApiFactory();
        var client = isolatedFactory.CreateClient();
        var signup = await client.PostAsJsonAsync("/api/auth/signup", new { username = "jordan", password = "correct-horse-battery-staple" });
        signup.EnsureSuccessStatusCode();

        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "jordan", password = "correct-horse-battery-staple" });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());

        var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", currentPassword = "correct-horse-battery-staple", newPassword = "new-correct-horse-battery-staple" });
        reset.EnsureSuccessStatusCode();

        var oldSessionResponse = await client.GetAsync("/api/jobs");
        Assert.Equal(HttpStatusCode.Unauthorized, oldSessionResponse.StatusCode);

        var oldPasswordLogin = await isolatedFactory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "jordan", password = "correct-horse-battery-staple" });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPasswordLogin.StatusCode);

        var newPasswordLogin = await isolatedFactory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "jordan", password = "new-correct-horse-battery-staple" });
        newPasswordLogin.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ResetPassword_WithWrongCurrentPassword_IsRejected()
    {
        using var isolatedFactory = new ApiFactory();
        var client = isolatedFactory.CreateClient();
        var signup = await client.PostAsJsonAsync("/api/auth/signup", new { username = "jordan", password = "correct-horse-battery-staple" });
        signup.EnsureSuccessStatusCode();

        var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", currentPassword = "wrong-current-password", newPassword = "new-correct-horse-battery-staple" });
        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);

        var oldPasswordLogin = await isolatedFactory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "jordan", password = "correct-horse-battery-staple" });
        oldPasswordLogin.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Logout_InvalidatesToken()
    {
        var client = await AuthenticatedClientAsync();
        (await client.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        var after = await client.GetAsync("/api/jobs");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task OpenApiDocument_DescribesTheReviewAndRecruiterContactEndpoints()
    {
        var client = await AuthenticatedClientAsync();
        var doc = await client.GetStringAsync("/openapi/v1.json");
        Assert.Contains("/api/applications/{id}/review", doc);
        Assert.Contains("/api/jobs/{id}/recruiter-contact", doc);
    }

    [Fact]
    public async Task RecruiterEmail_RequiresARecordedContact_AndNeverGuessesOne()
    {
        var client = await AuthenticatedClientAsync();
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            title = "Backend Engineer",
            company = "Contact GmbH",
            location = "Berlin",
            source = "MANUAL",
            description = "C# role."
        });
        var jobId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var withoutContact = await client.PostAsJsonAsync($"/api/jobs/{jobId}/recruiter-email", new { recipient = (string?)null });
        Assert.Equal(HttpStatusCode.BadRequest, withoutContact.StatusCode);

        var notFound = await client.PutAsJsonAsync($"/api/jobs/{jobId}/recruiter-contact", new { status = "NOT_FOUND", email = "guess@contact.example" });
        notFound.EnsureSuccessStatusCode();
        var notFoundJob = await notFound.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, notFoundJob.GetProperty("recruiter").GetProperty("email").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/jobs/{jobId}/recruiter-email", new { recipient = (string?)null })).StatusCode);

        var missingSource = await client.PutAsJsonAsync($"/api/jobs/{jobId}/recruiter-contact", new { status = "USER_PROVIDED", email = "jane@contact.example" });
        Assert.Equal(HttpStatusCode.BadRequest, missingSource.StatusCode);

        var provided = await client.PutAsJsonAsync($"/api/jobs/{jobId}/recruiter-contact", new { status = "USER_PROVIDED", name = "Jane", email = "jane@contact.example", source = "Company careers page" });
        provided.EnsureSuccessStatusCode();

        // An email is written only from verified facts, so one must exist whatever ran before this test.
        var fact = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name = "C#", value = "C#", sourceReference = "Test setup" });
        fact.EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/candidate-profile/facts/{(await fact.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();

        var drafted = await client.PostAsJsonAsync($"/api/jobs/{jobId}/recruiter-email", new { recipient = (string?)null });
        drafted.EnsureSuccessStatusCode();
        Assert.Equal("jane@contact.example", (await drafted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("to").GetString());
    }
}
