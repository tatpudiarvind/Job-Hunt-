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
/// "Prepare application" and "Draft email" produce only what has evidence: a resume change that quotes the resume
/// and names a verified fact, and a letter or an email only when something about the candidate is verified.
/// </summary>
public sealed class GeneratedContentEvidenceApiTests
{
    private const string Summary = "Backend engineer with nine years of experience building payment services for European banks.";

    [Fact]
    public async Task PrepareApplication_WithNothingVerified_ProposesNothing_RequestsNoApproval_AndSaysWhy()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        // A resume is on file, so the one thing missing is a verified fact.
        await UploadResumeAsync(client);
        var jobId = await CreateJobAsync(client);

        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);

        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var result = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resume").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resumeApproval").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("coverLetter").ValueKind);
        Assert.Equal(
            [
                "No resume change was proposed: no fact about you is verified yet, and a change needs a verified fact as evidence.",
                "No cover letter was drafted. No fact about you is verified yet, and a cover letter is written only from verified facts. Verify the ones you want to use on the Profile page."
            ],
            result.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));

        Assert.Empty(await ListAsync(client, "/api/approvals"));
        Assert.Empty(await ListAsync(client, "/api/resumes"));
        Assert.Empty(await ListAsync(client, "/api/emails"));

        // The application's history does not say that resume changes were proposed.
        var application = Assert.Single(await ListAsync(client, "/api/applications"));
        Assert.Equal("SHORTLISTED", application.GetProperty("status").GetString());
        Assert.DoesNotContain(application.GetProperty("history").EnumerateArray(), step => step.GetProperty("to").GetString() == "RESUME_PREPARED");

        // The run records what each tool did, so Activity shows the same reasons.
        var run = result.GetProperty("run");
        Assert.Equal("COMPLETED", run.GetProperty("status").GetString());
        var calls = run.GetProperty("toolCalls").EnumerateArray().ToDictionary(c => c.GetProperty("toolName").GetString()!, c => c.GetProperty("succeeded").GetBoolean());
        Assert.True(calls["CustomizeResumeTool"]);
        Assert.False(calls["GenerateCoverLetterTool"]);
    }

    [Fact]
    public async Task ARecruiterEmail_WithNothingVerified_IsRefused_AndNothingIsDraftedOrRun()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        var jobId = await CreateJobAsync(client);

        var response = await client.PostAsJsonAsync($"/api/jobs/{jobId}/recruiter-email", new { recipient = "jane@contoso.example" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("No verified facts", problem.GetProperty("title").GetString());
        Assert.Contains("an email is written only from verified facts", problem.GetProperty("detail").GetString());
        Assert.Empty(await ListAsync(client, "/api/emails"));
        Assert.Empty(await ListAsync(client, "/api/agent-runs"));
    }

    [Fact]
    public async Task PrepareApplication_WithoutAMasterResume_ProposesNoResumeChange_AndStillDraftsTheLetter()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);

        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);

        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var result = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resume").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resumeApproval").ValueKind);
        Assert.Equal(["No resume change was proposed: no master resume is set, or it has no text."], result.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));
        Assert.Contains("My verified experience includes C#,", result.GetProperty("coverLetter").GetProperty("body").GetString());
        Assert.Empty(await ListAsync(client, "/api/approvals"));
        Assert.Empty(await ListAsync(client, "/api/resumes"));
        Assert.Equal("SHORTLISTED", Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task WhatAModelSuggestsWithoutEvidence_IsNotProposed_AndNoApprovalIsRequestedForIt()
    {
        // A model that ignores the instruction: one change names no fact, one names a fact nobody verified, and one
        // rewrites a sentence the resume does not contain.
        var model = new ScriptedModel(request => request.JsonSchemaName switch
        {
            "JobAnalysis" => """{"requiredSkills":["C#"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
            "JobMatch" => """{"score":90,"matchedSkills":["C#"],"missingSkills":[],"reason":"r"}""",
            "ResumeChanges" => $$"""
                {"changes":[
                  {"section":"SUMMARY","oldText":"{{Summary}}","newText":"Led a team of twenty engineers.","evidence":[]},
                  {"section":"SUMMARY","oldText":"{{Summary}}","newText":"Kubernetes specialist.","evidence":["Kubernetes"]},
                  {"section":"SUMMARY","oldText":"Senior Software Engineer with experience building enterprise applications","newText":"Senior Software Engineer with C#.","evidence":["C#"]}
                ]}
                """,
            _ => """{"subject":"Application","body":"I would like to apply."}"""
        });
        using var factory = new EvidenceApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);

        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);

        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var result = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resume").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resumeApproval").ValueKind);
        Assert.Equal(
            ["No resume change was proposed. 3 suggested change(s) left out: 2 named no verified fact as evidence, 1 did not quote the resume."],
            result.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));
        Assert.Empty(await ListAsync(client, "/api/approvals"));
        Assert.Empty(await ListAsync(client, "/api/resumes"));
        Assert.Equal("SHORTLISTED", Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("status").GetString());
        // The model was asked, and was told which facts are verified.
        var asked = Assert.Single(model.Requests, request => request.JsonSchemaName == "ResumeChanges");
        Assert.Contains("- SKILL: C#", Assert.Single(asked.Messages).Content);
    }

    [Fact]
    public async Task AChangeWithEvidence_IsProposed_AndTheOnesWithoutAreNamedInANote()
    {
        var model = new ScriptedModel(request => request.JsonSchemaName switch
        {
            "JobAnalysis" => """{"requiredSkills":["C#"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
            "JobMatch" => """{"score":90,"matchedSkills":["C#"],"missingSkills":[],"reason":"r"}""",
            "ResumeChanges" => $$"""
                {"changes":[
                  {"section":"SUMMARY","oldText":"{{Summary}}","newText":"Backend engineer with nine years of C# experience.","evidence":["C#"]},
                  {"section":"SUMMARY","oldText":"{{Summary}}","newText":"Led a team of twenty engineers.","evidence":[]}
                ]}
                """,
            _ => """{"subject":"Application","body":"I would like to apply."}"""
        });
        using var factory = new EvidenceApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);

        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);

        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var result = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        var change = Assert.Single(result.GetProperty("resume").GetProperty("changes").EnumerateArray());
        Assert.Equal("Backend engineer with nine years of C# experience.", change.GetProperty("newText").GetString());
        Assert.Equal(["CandidateFact:C#"], change.GetProperty("evidence").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal("PENDING", result.GetProperty("resumeApproval").GetProperty("status").GetString());
        Assert.Equal(
            ["1 change(s) proposed. 1 suggested change(s) left out: 1 named no verified fact as evidence."],
            result.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));
        var application = Assert.Single(await ListAsync(client, "/api/applications"));
        Assert.Equal("AWAITING_APPROVAL", application.GetProperty("status").GetString());
        Assert.Contains(application.GetProperty("history").EnumerateArray(), step => step.GetProperty("reason").GetString() == "Resume changes proposed.");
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

    private static async Task UploadResumeAsync(HttpClient client)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(TestDocuments.Docx("Jordan Avery", Summary, "Skills", "C#, Azure"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        form.Add(file, "file", "Resume.docx");
        var response = await client.PostAsync("/api/settings/master-resume", form);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task AddVerifiedSkillAsync(HttpClient client, string name)
    {
        var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name, value = name, sourceReference = "Test setup" });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
    }

    private static async Task<Guid> CreateJobAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            title = "Backend Engineer",
            company = "Contoso GmbH",
            location = "Berlin, Germany",
            source = "MANUAL",
            description = "We need C# and Azure experience."
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<JsonElement>(path)).EnumerateArray().ToList();

    private sealed class EvidenceApiFactory : WebApplicationFactory<Program>
    {
        private readonly ScriptedModel? model;
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-evidence-api-tests-{Guid.NewGuid():N}");

        /// <param name="model">Stands in for a configured language model; the offline Demo provider is used otherwise.</param>
        public EvidenceApiFactory(ScriptedModel? model = null)
        {
            this.model = model;
            Environment.SetEnvironmentVariable("Storage__DataDirectory", dataDirectory);
            Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            if (model is null) return;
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
            if (Directory.Exists(dataDirectory)) { try { Directory.Delete(dataDirectory, true); } catch { /* best effort */ } }
        }
    }

    /// <summary>A configured language model that answers from a script and records what it was sent.</summary>
    private sealed class ScriptedModel(Func<LlmRequest, string> answer) : ILlmProvider, ILlmProviderResolver
    {
        public List<LlmRequest> Requests { get; } = [];
        public string Name => "OpenAI";
        public bool IsConfigured => true;

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new LlmResponse(answer(request), "OpenAI", "test-model"));
        }

        public Task<ILlmProvider> ResolveAsync(CancellationToken cancellationToken) => Task.FromResult<ILlmProvider>(this);
    }
}
