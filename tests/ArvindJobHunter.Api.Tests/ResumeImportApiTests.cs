using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Contracts.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>A resume reaches the profile only through preview and confirmation, and never as a verified fact.</summary>
public sealed class ResumeImportApiTests
{
    private const string LinkedInUrl = "https://www.linkedin.com/in/asha-verma";

    private static readonly string[] Resume =
    [
        "Asha Verma",
        "Senior Backend Engineer",
        $"asha@example.com | {LinkedInUrl}",
        "Skills",
        "C#, Azure, Docker",
        "Experience",
        "2021-Present Senior Backend Engineer at Contoso",
        "Education",
        "Master of Science, University of Leeds"
    ];

    // Data files exactly as earlier versions wrote them: no "verifiedBy" and no "provenance".
    private const string AutoVerified = "0b7c1f5e-6a43-4a0e-9a53-1d2b5b8f6c11";
    private const string InventedCertification = "3d0d3f4a-8f0e-4f0b-b1a5-6b7c0b0f7a22";
    private const string VerifiedByUser = "5a1e2c3d-4b5f-4a6b-8c7d-9e0f1a2b3c33";
    private const string UnverifiedByUser = "7c8d9e0f-1a2b-4c3d-9e4f-5a6b7c8d9e44";
    private const string ManualVerified = "9e0f1a2b-3c4d-4e5f-8a6b-7c8d9e0f1a55";

    private static readonly string EarlierFacts = $$"""
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-10-21T09:00:00+00:00",
          "data": [
            { "id": "{{AutoVerified}}", "factType": "SKILL", "name": "C#", "value": "C#", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": true, "verifiedAt": "2026-10-20T08:15:30+00:00", "createdAt": "2026-10-20T08:15:30+00:00", "updatedAt": "2026-10-20T08:15:30+00:00" },
            { "id": "{{InventedCertification}}", "factType": "CERTIFICATION", "name": "C#, Azure, Kubernetes", "value": "C#, Azure, Kubernetes", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": true, "verifiedAt": "2026-10-20T08:15:30+00:00", "createdAt": "2026-10-20T08:15:30+00:00", "updatedAt": "2026-10-20T08:15:30+00:00" },
            { "id": "{{VerifiedByUser}}", "factType": "SKILL", "name": "Azure", "value": "Azure", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": true, "verifiedAt": "2026-10-21T08:00:00+00:00", "createdAt": "2026-10-20T08:15:30+00:00", "updatedAt": "2026-10-21T08:00:00+00:00" },
            { "id": "{{UnverifiedByUser}}", "factType": "PREFERENCE", "name": "Relocation", "value": "Relocation", "sourceType": "RESUME", "sourceReference": "master-resume.docx", "isVerified": false, "verifiedAt": null, "createdAt": "2026-10-20T08:15:30+00:00", "updatedAt": "2026-10-21T08:05:00+00:00" },
            { "id": "{{ManualVerified}}", "factType": "SKILL", "name": "Leadership", "value": "Led a team of five", "sourceType": "MANUAL", "sourceReference": "Performance review 2025", "isVerified": true, "verifiedAt": "2026-10-19T10:00:00+00:00", "createdAt": "2026-10-19T09:59:00+00:00", "updatedAt": "2026-10-19T10:00:00+00:00" }
          ]
        }
        """;

    private const string EarlierAudit = $$"""
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-10-21T09:00:00+00:00",
          "data": [
            { "id": "22222222-2222-4222-8222-222222222222", "userId": "21d571da-d871-4a06-8e14-ac5018560c25", "action": "FACT_VERIFIED", "targetType": "CandidateFact", "targetId": "{{ManualVerified}}", "outcome": "SUCCESS", "details": null, "correlationId": null, "at": "2026-10-19T10:00:00+00:00" },
            { "id": "33333333-3333-4333-8333-333333333333", "userId": "21d571da-d871-4a06-8e14-ac5018560c25", "action": "MASTER_RESUME_ANALYZED", "targetType": "RuntimeSettings", "targetId": "local", "outcome": "SUCCESS", "details": "master-resume.docx => facts:4", "correlationId": null, "at": "2026-10-20T08:15:31+00:00" },
            { "id": "55555555-5555-4555-8555-555555555555", "userId": "21d571da-d871-4a06-8e14-ac5018560c25", "action": "FACT_VERIFIED", "targetType": "CandidateFact", "targetId": "{{VerifiedByUser}}", "outcome": "SUCCESS", "details": null, "correlationId": null, "at": "2026-10-21T08:00:00+00:00" }
          ]
        }
        """;

    private const string EarlierProfile = """
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-10-19T09:00:00+00:00",
          "data": { "id": "4f1f0ce8-b352-499d-86b4-1b6102cd873b", "name": "Asha Verma", "currentRole": "Staff Engineer", "currentCompany": "Fabrikam" }
        }
        """;

    [Fact]
    public async Task Upload_StoresTheResume_AndAddsNothingToTheProfile()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);

        var upload = await UploadAsync(client, TestDocuments.Docx(Resume));

        Assert.True(File.Exists(upload.GetProperty("masterResumePath").GetString()));
        Assert.True(upload.GetProperty("importReviewAvailable").GetBoolean());
        Assert.False(upload.TryGetProperty("analysis", out _));
        await AssertNothingSavedAsync(client, factory.DataDirectory);
        var actions = await AuditActionsAsync(client);
        Assert.Contains("MASTER_RESUME_UPLOADED", actions);
        Assert.DoesNotContain(actions, a => a.StartsWith("FACT_", StringComparison.Ordinal) || a == "MASTER_RESUME_ANALYZED");
    }

    [Fact]
    public async Task Preview_ShowsWhatTheResumeSaysWithItsEvidence_AndSavesNothing()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        var document = TestDocuments.Docx(Resume);
        await UploadAsync(client, document);

        var preview = await PreviewAsync(client);

        Assert.Equal("master-Resume.docx", preview.GetProperty("documentName").GetString());
        Assert.Equal(TestDocuments.Sha256(document), preview.GetProperty("documentHash").GetString());
        Assert.Equal("HEURISTIC", preview.GetProperty("method").GetString());
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("llmProvider").ValueKind);
        var items = preview.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            ["SKILL:C#", "SKILL:Azure", "SKILL:Docker", "EXPERIENCE:2021-Present Senior Backend Engineer at Contoso", "EDUCATION:Master of Science, University of Leeds"],
            items.Select(i => $"{i.GetProperty("factType").GetString()}:{i.GetProperty("name").GetString()}"));
        Assert.All(items, i => Assert.Equal("NEW", i.GetProperty("status").GetString()));
        var skill = Item(preview, "SKILL", "Azure");
        Assert.Equal("Skills", skill.GetProperty("section").GetString());
        Assert.Equal(4, skill.GetProperty("paragraph").GetInt32());
        Assert.Equal("C#, Azure, Docker", skill.GetProperty("excerpt").GetString());

        var fields = preview.GetProperty("profile").EnumerateArray().ToDictionary(f => f.GetProperty("field").GetString()!);
        Assert.Equal(("Asha Verma", "NEW"), (fields["NAME"].GetProperty("proposed").GetString(), fields["NAME"].GetProperty("status").GetString()));
        Assert.Equal(("Senior Backend Engineer", "NEW"), (fields["CURRENT_ROLE"].GetProperty("proposed").GetString(), fields["CURRENT_ROLE"].GetProperty("status").GetString()));
        Assert.Equal(("Contoso", "NEW"), (fields["CURRENT_COMPANY"].GetProperty("proposed").GetString(), fields["CURRENT_COMPANY"].GetProperty("status").GetString()));
        Assert.Equal(LinkedInUrl, preview.GetProperty("linkedIn").GetProperty("detected").GetString());
        Assert.Equal("NEW", preview.GetProperty("linkedIn").GetProperty("status").GetString());

        await AssertNothingSavedAsync(client, factory.DataDirectory);
        var actions = await AuditActionsAsync(client);
        Assert.Contains("RESUME_IMPORT_PREVIEWED", actions);
        Assert.DoesNotContain(actions, a => a.StartsWith("FACT_", StringComparison.Ordinal) || a.StartsWith("PROFILE_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Confirm_SavesOnlyWhatWasAccepted_AsUnverifiedFactsWithTheirSource()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        var document = TestDocuments.Docx(Resume);
        await UploadAsync(client, document);
        var preview = await PreviewAsync(client);
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        var response = await ConfirmAsync(client, preview,
            items: [Id(Item(preview, "SKILL", "C#")), Id(Item(preview, "EXPERIENCE", "2021-Present Senior Backend Engineer at Contoso"))],
            fields: ["NAME", "CURRENT_ROLE"]);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, result.GetProperty("created").GetArrayLength());
        Assert.Equal(["NAME", "CURRENT_ROLE"], result.GetProperty("updatedProfileFields").EnumerateArray().Select(f => f.GetString()!));
        Assert.False(result.GetProperty("linkedInUrlAccepted").GetBoolean());

        var facts = await FactsAsync(client);
        Assert.Equal(["C#", "2021-Present Senior Backend Engineer at Contoso"], facts.Select(f => f.GetProperty("name").GetString()!));
        Assert.All(facts, fact =>
        {
            Assert.False(fact.GetProperty("isVerified").GetBoolean());
            Assert.Equal(JsonValueKind.Null, fact.GetProperty("verifiedAt").ValueKind);
            Assert.True(fact.GetProperty("needsReview").GetBoolean());
            Assert.Equal("RESUME", fact.GetProperty("sourceType").GetString());
            var source = Assert.Single(fact.GetProperty("provenance").EnumerateArray());
            Assert.Equal("master-Resume.docx", source.GetProperty("documentName").GetString());
            Assert.Equal(TestDocuments.Sha256(document), source.GetProperty("documentHash").GetString());
            Assert.Equal("HEURISTIC", source.GetProperty("method").GetString());
            Assert.Equal(JsonValueKind.Null, source.GetProperty("llmProvider").ValueKind);
            Assert.InRange(source.GetProperty("importedAt").GetDateTimeOffset(), before, DateTimeOffset.UtcNow.AddSeconds(1));
        });
        var skillSource = facts[0].GetProperty("provenance")[0];
        Assert.Equal(("Skills", 4, "C#, Azure, Docker"),
            (skillSource.GetProperty("section").GetString(), skillSource.GetProperty("paragraph").GetInt32(), skillSource.GetProperty("excerpt").GetString()));

        // Only the accepted profile fields changed, and the LinkedIn URL that was not accepted is not stored.
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile");
        Assert.Equal("Asha Verma", profile.GetProperty("name").GetString());
        Assert.Equal("Senior Backend Engineer", profile.GetProperty("currentRole").GetString());
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("currentCompany").ValueKind);
        // The profile's history says that the two fields were accepted from the resume.
        Assert.All(profile.GetProperty("history").EnumerateArray(), change =>
            Assert.Equal(("RESUME_IMPORT", "master-Resume.docx"), (change.GetProperty("source").GetString(), change.GetProperty("sourceReference").GetString())));
        Assert.Equal(["NAME", "CURRENT_ROLE"], profile.GetProperty("history").EnumerateArray().Select(change => change.GetProperty("field").GetString()!));
        var preferences = await client.GetFromJsonAsync<JsonElement>("/api/settings/job-search-preferences");
        Assert.Equal(JsonValueKind.Null, preferences.GetProperty("resumeLinkedInProfileUrl").ValueKind);

        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(0, dashboard.GetProperty("verifiedFacts").GetInt32());
        Assert.Equal(2, dashboard.GetProperty("factsNeedingReview").GetInt32());

        var actions = await AuditActionsAsync(client);
        Assert.Equal(2, actions.Count(a => a == "FACT_CREATED"));
        Assert.Contains("PROFILE_UPDATED_FROM_IMPORT", actions);
        Assert.Contains("RESUME_IMPORT_CONFIRMED", actions);
        Assert.DoesNotContain("FACT_VERIFIED", actions);
        Assert.DoesNotContain("LINKEDIN_URL_ACCEPTED_FROM_IMPORT", actions);

        // Verifying stays a separate action by the signed-in user.
        var verified = await client.PostAsync($"/api/candidate-profile/facts/{facts[0].GetProperty("id").GetGuid()}/verify", null);
        verified.EnsureSuccessStatusCode();
        var verifiedFact = await verified.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(verifiedFact.GetProperty("isVerified").GetBoolean());
        Assert.False(verifiedFact.GetProperty("needsReview").GetBoolean());
        Assert.Equal(1, verifiedFact.GetProperty("provenance").GetArrayLength());
        dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(1, dashboard.GetProperty("verifiedFacts").GetInt32());
        Assert.Equal(1, dashboard.GetProperty("factsNeedingReview").GetInt32());
        Assert.Contains("FACT_VERIFIED", await AuditActionsAsync(client));
    }

    [Fact]
    public async Task Confirm_StoresTheLinkedInUrl_OnlyWhenItIsAccepted()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx(Resume));
        var preview = await PreviewAsync(client);

        var response = await ConfirmAsync(client, preview, linkedIn: true);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var preferences = await client.GetFromJsonAsync<JsonElement>("/api/settings/job-search-preferences");
        Assert.Equal(LinkedInUrl, preferences.GetProperty("resumeLinkedInProfileUrl").GetString());
        Assert.Equal(JsonValueKind.Null, preferences.GetProperty("linkedInProfileUrl").ValueKind);
        Assert.Empty(await FactsAsync(client));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/candidate-profile")).StatusCode);
        Assert.Contains("LINKEDIN_URL_ACCEPTED_FROM_IMPORT", await AuditActionsAsync(client));
    }

    [Fact]
    public async Task APdfResume_IsReadLineByLine_AndImportedTheSameWay()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        var document = TestDocuments.Pdf(Resume);
        await UploadAsync(client, document, "Resume.pdf");

        var preview = await PreviewAsync(client);

        Assert.Equal("master-Resume.pdf", preview.GetProperty("documentName").GetString());
        Assert.Equal(TestDocuments.Sha256(document), preview.GetProperty("documentHash").GetString());
        Assert.Equal(
            ["SKILL:C#", "SKILL:Azure", "SKILL:Docker", "EXPERIENCE:2021-Present Senior Backend Engineer at Contoso", "EDUCATION:Master of Science, University of Leeds"],
            preview.GetProperty("items").EnumerateArray().Select(i => $"{i.GetProperty("factType").GetString()}:{i.GetProperty("name").GetString()}"));
        var skill = Item(preview, "SKILL", "Azure");
        Assert.Equal(("Skills", 4, "C#, Azure, Docker"),
            (skill.GetProperty("section").GetString(), skill.GetProperty("paragraph").GetInt32(), skill.GetProperty("excerpt").GetString()));
        Assert.Equal(LinkedInUrl, preview.GetProperty("linkedIn").GetProperty("detected").GetString());

        (await ConfirmAsync(client, preview, items: [Id(skill)])).EnsureSuccessStatusCode();
        var fact = Assert.Single(await FactsAsync(client));
        Assert.False(fact.GetProperty("isVerified").GetBoolean());
        Assert.Equal("master-Resume.pdf", fact.GetProperty("provenance")[0].GetProperty("documentName").GetString());
    }

    [Fact]
    public async Task AWordResume_IsReadWithItsTabsAndLineBreaks_SoWordsDoNotRunTogether()
    {
        // Word keeps a tab and a line break as elements of their own. Without them this paragraph reads
        // "Engineer at Contoso2021 - PresentBuilt the billing platform".
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx("Asha Verma", "Experience", "Engineer at Contoso\t2021 - Present\nBuilt the billing platform"));

        var preview = await PreviewAsync(client);

        var items = preview.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            ["EXPERIENCE:Engineer at Contoso 2021 - Present", "EXPERIENCE:Built the billing platform"],
            items.Select(i => $"{i.GetProperty("factType").GetString()}:{i.GetProperty("name").GetString()}"));
        Assert.All(items, i => Assert.Equal(2, i.GetProperty("paragraph").GetInt32()));
        Assert.Equal("Engineer at Contoso 2021 - Present", items[0].GetProperty("excerpt").GetString());
        var company = preview.GetProperty("profile").EnumerateArray().Single(f => f.GetProperty("field").GetString() == "CURRENT_COMPANY");
        Assert.Equal("Contoso", company.GetProperty("proposed").GetString());
    }

    [Fact]
    public async Task ImportedFacts_StayOutOfMatchingDiscoveryAndFormAnswers_UntilTheUserVerifiesThem()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx(Resume));
        var preview = await PreviewAsync(client);
        (await ConfirmAsync(client, preview, items: AllItemIds(preview), fields: ["NAME", "CURRENT_ROLE"])).EnsureSuccessStatusCode();
        var imported = await FactsAsync(client);
        Assert.Equal(5, imported.Count);

        var match = await AnalyzeNewJobAsync(client);
        Assert.Empty(match.GetProperty("matchedSkills").EnumerateArray());
        (await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 5 })).EnsureSuccessStatusCode();
        Assert.Empty(Assert.Single(factory.Source.Requests).Skills);
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/jobs/skill-demand")).GetProperty("resumeSkills").EnumerateArray());
        var answers = await PrepareFormAnswersAsync(client, factory);
        Assert.Equal("Asha Verma", answers["Full name"]);
        Assert.DoesNotContain(imported, fact => answers.ContainsKey(fact.GetProperty("name").GetString()!));

        // The same paths use a fact as soon as the user verifies it, so the checks above are not passing by accident.
        var skill = imported.Single(f => f.GetProperty("name").GetString() == "C#");
        (await client.PostAsync($"/api/candidate-profile/facts/{skill.GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();

        match = await AnalyzeNewJobAsync(client);
        Assert.Equal(["C#"], match.GetProperty("matchedSkills").EnumerateArray().Select(s => s.GetString()!));
        (await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 5 })).EnsureSuccessStatusCode();
        Assert.Equal(["C#"], factory.Source.Requests[^1].Skills);
        Assert.Equal(["C#"], (await client.GetFromJsonAsync<JsonElement>("/api/jobs/skill-demand")).GetProperty("resumeSkills").EnumerateArray().Select(s => s.GetString()!));
        answers = await PrepareFormAnswersAsync(client, factory);
        Assert.Equal("C#", answers["C#"]);
        Assert.False(answers.ContainsKey("Azure"));
        Assert.False(answers.ContainsKey("Docker"));
    }

    [Fact]
    public async Task AJobMatchedOnAFactThatIsNoLongerVerified_IsMatchedAgain_BeforeItsSkillsAreUsed()
    {
        const string summary = "Backend engineer with nine years of experience building payment services for European banks.";
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx([.. Resume[..2], summary, .. Resume[2..]]));
        var preview = await PreviewAsync(client);
        (await ConfirmAsync(client, preview, items: AllItemIds(preview), fields: ["NAME", "CURRENT_ROLE"])).EnsureSuccessStatusCode();
        var facts = await FactsAsync(client);
        var skillId = facts.Single(f => f.GetProperty("name").GetString() == "C#").GetProperty("id").GetGuid();
        var otherSkillId = facts.Single(f => f.GetProperty("name").GetString() == "Azure").GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/candidate-profile/facts/{skillId}/verify", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/candidate-profile/facts/{otherSkillId}/verify", null)).EnsureSuccessStatusCode();

        // The job is matched while both skills are verified, and the match is stored with the job.
        var jobId = await CreateJobAsync(client);
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        Assert.Equal(["C#", "Azure"], await StoredMatchedSkillsAsync(client, jobId));

        // The user withdraws one verification. The stored match still names the skill, but it is not used as it
        // stands: before an email or an application is written, the job is matched again.
        (await client.PostAsync($"/api/candidate-profile/facts/{skillId}/invalidate", null)).EnsureSuccessStatusCode();
        Assert.Equal(["C#", "Azure"], await StoredMatchedSkillsAsync(client, jobId));

        var email = await client.PostAsJsonAsync($"/api/jobs/{jobId}/recruiter-email", new { recipient = "jane@contoso.example" });
        Assert.True(email.IsSuccessStatusCode, await email.Content.ReadAsStringAsync());
        var emailBody = (await email.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("body").GetString();
        Assert.Contains("my background in Azure is", emailBody);
        Assert.DoesNotContain("C#", emailBody);
        Assert.Equal(["Azure"], await StoredMatchedSkillsAsync(client, jobId));

        // The same for "Prepare application", with a second job matched on a skill that is then withdrawn.
        (await client.PostAsync($"/api/candidate-profile/facts/{skillId}/verify", null)).EnsureSuccessStatusCode();
        var secondJobId = await CreateJobAsync(client);
        (await client.PostAsync($"/api/jobs/{secondJobId}/analyze", null)).EnsureSuccessStatusCode();
        Assert.Equal(["C#", "Azure"], await StoredMatchedSkillsAsync(client, secondJobId));
        (await client.PostAsync($"/api/candidate-profile/facts/{skillId}/invalidate", null)).EnsureSuccessStatusCode();

        var prepared = await client.PostAsync($"/api/jobs/{secondJobId}/prepare", null);
        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        var result = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["Azure"], result.GetProperty("job").GetProperty("match").GetProperty("matchedSkills").EnumerateArray().Select(s => s.GetString()!));
        var letter = result.GetProperty("coverLetter").GetProperty("body").GetString();
        Assert.Contains("My verified experience includes Azure,", letter);
        Assert.DoesNotContain("C#", letter);
        var change = Assert.Single(result.GetProperty("resume").GetProperty("changes").EnumerateArray());
        Assert.Equal(summary, change.GetProperty("oldText").GetString());
        Assert.EndsWith("with verified experience in Azure.", change.GetProperty("newText").GetString());
        Assert.Equal(["CandidateFact:Azure"], change.GetProperty("evidence").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal(["Azure"], await StoredMatchedSkillsAsync(client, secondJobId));
    }

    [Fact]
    public async Task Confirm_RefusesWhatThePreviewDidNotPropose_AndSavesNothing()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx(Resume));
        var preview = await PreviewAsync(client);
        var skill = Id(Item(preview, "SKILL", "C#"));

        var unknownPreview = await client.PostAsJsonAsync("/api/candidate-profile/import/confirm", new { previewId = Guid.NewGuid(), acceptedItemIds = new[] { skill } });
        Assert.Equal(HttpStatusCode.Conflict, unknownPreview.StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmAsync(client, preview)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmAsync(client, preview, items: [skill, "i999"])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmAsync(client, preview, items: [skill], replace: ["made-up"])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmAsync(client, preview, items: [skill], fields: ["SALARY"])).StatusCode);
        // A profile needs a name and a role; accepting the name alone is refused before the fact is stored.
        var incompleteProfile = await ConfirmAsync(client, preview, items: [skill], fields: ["NAME"]);
        Assert.Equal(HttpStatusCode.BadRequest, incompleteProfile.StatusCode);
        Assert.Contains("name and a current role", await incompleteProfile.Content.ReadAsStringAsync());
        await AssertNothingSavedAsync(client, factory.DataDirectory);

        // The preview describes one file. Once that file is replaced, its proposals can no longer be accepted.
        await UploadAsync(client, TestDocuments.Docx([.. Resume, "Certifications", "Azure Developer Associate"]));
        var changedFile = await ConfirmAsync(client, preview, items: [skill]);
        Assert.Equal(HttpStatusCode.Conflict, changedFile.StatusCode);
        Assert.Contains("changed after this preview", await changedFile.Content.ReadAsStringAsync());
        await AssertNothingSavedAsync(client, factory.DataDirectory);
    }

    [Fact]
    public async Task Confirm_StoresAFactInTheUsersWords_StillUnverified_AndRefusesWordingForAFactThatWasNotAccepted()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx(Resume));
        var preview = await PreviewAsync(client);
        var previewId = preview.GetProperty("previewId").GetGuid();
        var job = Id(Item(preview, "EXPERIENCE", "2021-Present Senior Backend Engineer at Contoso"));
        var skill = Id(Item(preview, "SKILL", "C#"));

        var notAccepted = await client.PostAsJsonAsync("/api/candidate-profile/import/confirm", new
        {
            previewId,
            acceptedItemIds = new[] { skill },
            editedItems = new[] { new { itemId = job, name = "Senior Backend Engineer at Contoso", value = "Senior Backend Engineer at Contoso" } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, notAccepted.StatusCode);
        Assert.Contains("was reworded but not accepted", await notAccepted.Content.ReadAsStringAsync());
        await AssertNothingSavedAsync(client, factory.DataDirectory);

        var confirmed = await client.PostAsJsonAsync("/api/candidate-profile/import/confirm", new
        {
            previewId,
            acceptedItemIds = new[] { job },
            editedItems = new[] { new { itemId = job, name = "Senior Backend Engineer at Contoso", value = "Senior Backend Engineer at Contoso since 2021" } }
        });

        Assert.True(confirmed.IsSuccessStatusCode, await confirmed.Content.ReadAsStringAsync());
        var fact = Assert.Single(await FactsAsync(client));
        Assert.Equal(("Senior Backend Engineer at Contoso", "Senior Backend Engineer at Contoso since 2021"), (fact.GetProperty("name").GetString(), fact.GetProperty("value").GetString()));
        Assert.False(fact.GetProperty("isVerified").GetBoolean());
        Assert.True(fact.GetProperty("needsReview").GetBoolean());
        // The evidence is the resume's own line, so the user can compare it with their wording before verifying.
        Assert.Equal("2021-Present Senior Backend Engineer at Contoso", Assert.Single(fact.GetProperty("provenance").EnumerateArray()).GetProperty("excerpt").GetString());
        Assert.DoesNotContain("FACT_VERIFIED", await AuditActionsAsync(client));
    }

    [Fact]
    public async Task ImportEndpoints_RequireSignIn_AndAResumeOnFile()
    {
        using var factory = new ImportApiFactory();
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/candidate-profile/import/preview", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/candidate-profile/import/confirm", new { previewId = Guid.NewGuid() })).StatusCode);

        var client = await SignedInClientAsync(factory);
        var withoutResume = await client.PostAsync("/api/candidate-profile/import/preview", null);
        Assert.Equal(HttpStatusCode.Conflict, withoutResume.StatusCode);
        Assert.Contains("Upload one in Settings", await withoutResume.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ImportingAgain_StoresNothingTwice_AndDeletesNothing()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx(Resume));
        var first = await PreviewAsync(client);
        (await ConfirmAsync(client, first, items: AllItemIds(first))).EnsureSuccessStatusCode();
        var docker = (await FactsAsync(client)).Single(f => f.GetProperty("name").GetString() == "Docker");
        (await client.PostAsync($"/api/candidate-profile/facts/{docker.GetProperty("id").GetGuid()}/verify", null)).EnsureSuccessStatusCode();

        // The same file again: everything is already there with this file as its source.
        var again = await PreviewAsync(client);
        Assert.All(again.GetProperty("items").EnumerateArray(), item =>
        {
            Assert.Equal("DUPLICATE", item.GetProperty("status").GetString());
            Assert.True(item.GetProperty("sourceAlreadyRecorded").GetBoolean());
        });
        var repeated = await (await ConfirmAsync(client, again, items: AllItemIds(again))).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, repeated.GetProperty("created").GetArrayLength());
        Assert.Equal(0, repeated.GetProperty("sourceAdded").GetArrayLength());
        Assert.Equal(5, repeated.GetProperty("skipped").GetArrayLength());
        Assert.Equal(5, (await FactsAsync(client)).Count);

        // A newer resume without Docker and with Terraform.
        var newer = Resume.Select(line => line == "C#, Azure, Docker" ? "C#, Azure, Terraform" : line).ToArray();
        await UploadAsync(client, TestDocuments.Docx(newer));
        var second = await PreviewAsync(client);
        Assert.Equal("NEW", Item(second, "SKILL", "Terraform").GetProperty("status").GetString());
        var existing = Item(second, "SKILL", "C#");
        Assert.Equal("DUPLICATE", existing.GetProperty("status").GetString());
        Assert.False(existing.GetProperty("sourceAlreadyRecorded").GetBoolean());
        Assert.Equal(["Docker"], second.GetProperty("importedEarlierNotInDocument").EnumerateArray().Select(f => f.GetProperty("name").GetString()!));

        var result = await (await ConfirmAsync(client, second, items: [Id(Item(second, "SKILL", "Terraform")), Id(existing)])).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["Terraform"], result.GetProperty("created").EnumerateArray().Select(f => f.GetProperty("name").GetString()!));
        Assert.Equal(["C#"], result.GetProperty("sourceAdded").EnumerateArray().Select(f => f.GetProperty("name").GetString()!));

        var facts = await FactsAsync(client);
        Assert.Equal(6, facts.Count);
        Assert.Equal(2, facts.Single(f => f.GetProperty("name").GetString() == "C#").GetProperty("provenance").GetArrayLength());
        Assert.False(facts.Single(f => f.GetProperty("name").GetString() == "Terraform").GetProperty("isVerified").GetBoolean());
        // The fact the newer resume no longer mentions is kept, and the user's verification of it with it.
        var kept = facts.Single(f => f.GetProperty("name").GetString() == "Docker");
        Assert.True(kept.GetProperty("isVerified").GetBoolean());
        Assert.DoesNotContain("FACT_DELETED", await AuditActionsAsync(client));
    }

    [Fact]
    public async Task Preview_KeepsOnlyWhatAModelReturnedThatTheResumeSays_AndRecordsWhichModelReadIt()
    {
        var model = new ScriptedModel("""
            {"name":"Asha Verma","currentRole":"Principal Architect","currentCompany":"Contoso",
             "skills":["C#","Kubernetes"],
             "experience":["2021-Present Senior Backend Engineer at Contoso"],
             "education":[],
             "certifications":["Azure Solutions Architect Expert"],
             "preferences":["Remote"]}
            """);
        using var factory = new ImportApiFactory(model: model);
        var client = await SignedInClientAsync(factory);
        await UploadAsync(client, TestDocuments.Docx(Resume));

        var preview = await PreviewAsync(client);

        Assert.Equal(("LLM", "OpenAI", "test-model"),
            (preview.GetProperty("method").GetString(), preview.GetProperty("llmProvider").GetString(), preview.GetProperty("llmModel").GetString()));
        Assert.Equal(["SKILL:C#", "EXPERIENCE:2021-Present Senior Backend Engineer at Contoso"],
            preview.GetProperty("items").EnumerateArray().Select(i => $"{i.GetProperty("factType").GetString()}:{i.GetProperty("name").GetString()}"));
        Assert.Equal(["Kubernetes", "Azure Solutions Architect Expert", "Remote"],
            preview.GetProperty("unsupported").EnumerateArray().Select(u => u.GetProperty("text").GetString()!));
        var fields = preview.GetProperty("profile").EnumerateArray().ToDictionary(f => f.GetProperty("field").GetString()!);
        Assert.Equal("Asha Verma", fields["NAME"].GetProperty("proposed").GetString());
        Assert.Equal("NONE", fields["CURRENT_ROLE"].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, fields["CURRENT_ROLE"].GetProperty("proposed").ValueKind);
        Assert.Contains(preview.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("Principal Architect"));

        var request = Assert.Single(model.Requests);
        Assert.Contains("untrusted data", request.SystemPrompt);
        Assert.Contains("### RESUME_TEXT:\nAsha Verma\n", request.Messages[0].Content);
        Assert.EndsWith("\n### END_RESUME_TEXT", request.Messages[0].Content);

        (await ConfirmAsync(client, preview, items: AllItemIds(preview))).EnsureSuccessStatusCode();
        var facts = await FactsAsync(client);
        Assert.Equal(["C#", "2021-Present Senior Backend Engineer at Contoso"], facts.Select(f => f.GetProperty("name").GetString()!));
        Assert.All(facts, fact =>
        {
            Assert.False(fact.GetProperty("isVerified").GetBoolean());
            var source = Assert.Single(fact.GetProperty("provenance").EnumerateArray());
            Assert.Equal(("LLM", "OpenAI", "test-model"),
                (source.GetProperty("method").GetString(), source.GetProperty("llmProvider").GetString(), source.GetProperty("llmModel").GetString()));
        });
    }

    [Fact]
    public async Task Start_PutsFactsVerifiedWithoutTheUserBackToUnverified_AndLeavesEverythingElseAlone()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"ajh-import-api-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "candidate-facts.json"), EarlierFacts);
            await File.WriteAllTextAsync(Path.Combine(directory, "audit.json"), EarlierAudit);
            await File.WriteAllTextAsync(Path.Combine(directory, "candidate.json"), EarlierProfile);
            var original = await File.ReadAllBytesAsync(Path.Combine(directory, "candidate-facts.json"));

            using (var factory = new ImportApiFactory(directory))
            {
                var client = await SignedInClientAsync(factory);

                var facts = (await FactsAsync(client)).ToDictionary(f => f.GetProperty("id").GetString()!);
                Assert.Equal(5, facts.Count);
                foreach (var id in new[] { AutoVerified, InventedCertification })
                {
                    Assert.False(facts[id].GetProperty("isVerified").GetBoolean());
                    Assert.Equal(JsonValueKind.Null, facts[id].GetProperty("verifiedAt").ValueKind);
                    Assert.True(facts[id].GetProperty("needsReview").GetBoolean());
                }
                Assert.True(facts[VerifiedByUser].GetProperty("isVerified").GetBoolean());
                Assert.Equal(DateTimeOffset.Parse("2026-10-21T08:00:00+00:00"), facts[VerifiedByUser].GetProperty("verifiedAt").GetDateTimeOffset());
                Assert.False(facts[UnverifiedByUser].GetProperty("isVerified").GetBoolean());
                Assert.True(facts[ManualVerified].GetProperty("isVerified").GetBoolean());
                Assert.False(facts[ManualVerified].GetProperty("needsReview").GetBoolean());
                Assert.Equal("Led a team of five", facts[ManualVerified].GetProperty("value").GetString());
                Assert.Equal(DateTimeOffset.Parse("2026-10-19T10:00:00+00:00"), facts[ManualVerified].GetProperty("updatedAt").GetDateTimeOffset());

                var profile = await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile");
                Assert.Equal(("Asha Verma", "Staff Engineer", "Fabrikam"),
                    (profile.GetProperty("name").GetString(), profile.GetProperty("currentRole").GetString(), profile.GetProperty("currentCompany").GetString()));

                var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
                Assert.Equal(2, dashboard.GetProperty("verifiedFacts").GetInt32());
                Assert.Equal(3, dashboard.GetProperty("factsNeedingReview").GetInt32());

                var backup = Assert.Single(Directory.GetDirectories(Path.Combine(directory, "backups"), "pre-fact-review-*"));
                Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(backup, "candidate-facts.json")));
                var actions = await AuditActionsAsync(client);
                Assert.Equal(2, actions.Count(a => a == "FACT_VERIFICATION_RESET"));
                Assert.Single(actions, a => a == "AUTO_VERIFIED_FACTS_RESET");

                // The user reviews one of them and confirms it.
                (await client.PostAsync($"/api/candidate-profile/facts/{AutoVerified}/verify", null)).EnsureSuccessStatusCode();
            }

            // The next start leaves the user's decision alone and has nothing more to reset.
            using (var restarted = new ImportApiFactory(directory))
            {
                var client = await SignedInClientAsync(restarted);
                var facts = (await FactsAsync(client)).ToDictionary(f => f.GetProperty("id").GetString()!);
                Assert.True(facts[AutoVerified].GetProperty("isVerified").GetBoolean());
                Assert.False(facts[InventedCertification].GetProperty("isVerified").GetBoolean());
                Assert.True(facts[VerifiedByUser].GetProperty("isVerified").GetBoolean());
                Assert.True(facts[ManualVerified].GetProperty("isVerified").GetBoolean());
                Assert.Single(Directory.GetDirectories(Path.Combine(directory, "backups"), "pre-fact-review-*"));
                Assert.Single(await AuditActionsAsync(client), a => a == "AUTO_VERIFIED_FACTS_RESET");
            }
        }
        finally
        {
            if (Directory.Exists(directory)) { try { Directory.Delete(directory, true); } catch { /* best effort */ } }
        }
    }

    [Fact]
    public async Task WhenTheStoredFactsCannotBeTidiedUp_TheApplicationStillStarts_AndUsesNoFactTheUserDidNotVerify()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"ajh-import-api-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var factsPath = Path.Combine(directory, "candidate-facts.json");
            await File.WriteAllTextAsync(factsPath, EarlierFacts);
            await File.WriteAllTextAsync(Path.Combine(directory, "audit.json"), EarlierAudit);
            await File.WriteAllTextAsync(Path.Combine(directory, "candidate.json"), EarlierProfile);
            // A file stands where the backups folder belongs, so no copy of the facts can be taken and none is changed.
            await File.WriteAllTextAsync(Path.Combine(directory, "backups"), "not a folder");
            var original = await File.ReadAllBytesAsync(factsPath);

            using (var factory = new ImportApiFactory(directory))
            {
                var client = await SignedInClientAsync(factory);

                // On disk the facts still say "verified". None of them is treated as verified, not even the one
                // the audit trail will confirm once the check can run: until then nothing names who verified it.
                Assert.Equal(original, await File.ReadAllBytesAsync(factsPath));
                var facts = (await FactsAsync(client)).ToDictionary(f => f.GetProperty("id").GetString()!);
                foreach (var id in new[] { AutoVerified, InventedCertification, VerifiedByUser })
                {
                    Assert.False(facts[id].GetProperty("isVerified").GetBoolean());
                    Assert.Equal(JsonValueKind.Null, facts[id].GetProperty("verifiedAt").ValueKind);
                    Assert.True(facts[id].GetProperty("needsReview").GetBoolean());
                }
                Assert.True(facts[ManualVerified].GetProperty("isVerified").GetBoolean());

                var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
                Assert.Equal(1, dashboard.GetProperty("verifiedFacts").GetInt32());
                Assert.Equal(4, dashboard.GetProperty("factsNeedingReview").GetInt32());

                // The job asks for C# and Azure, which the stored facts claim as verified skills.
                Assert.Empty((await AnalyzeNewJobAsync(client)).GetProperty("matchedSkills").EnumerateArray());
                (await client.PostAsJsonAsync("/api/jobs/discover", new { maxResults = 5 })).EnsureSuccessStatusCode();
                Assert.Equal(["Leadership"], Assert.Single(factory.Source.Requests).Skills);
                await UploadAsync(client, TestDocuments.Docx(Resume));
                var answers = await PrepareFormAnswersAsync(client, factory);
                Assert.False(answers.ContainsKey("C#"));
                Assert.False(answers.ContainsKey("Azure"));
                Assert.False(answers.ContainsKey("C#, Azure, Kubernetes"));

                // The user's own verification still works, and is all that makes a fact usable.
                (await client.PostAsync($"/api/candidate-profile/facts/{AutoVerified}/verify", null)).EnsureSuccessStatusCode();
                Assert.Equal(["C#"], (await AnalyzeNewJobAsync(client)).GetProperty("matchedSkills").EnumerateArray().Select(s => s.GetString()!));
            }

            // With the obstacle gone, the next start tidies up: one fact is reset, and the two the user verified stay.
            File.Delete(Path.Combine(directory, "backups"));
            using (var restarted = new ImportApiFactory(directory))
            {
                var client = await SignedInClientAsync(restarted);
                var facts = (await FactsAsync(client)).ToDictionary(f => f.GetProperty("id").GetString()!);
                Assert.True(facts[AutoVerified].GetProperty("isVerified").GetBoolean());
                Assert.True(facts[VerifiedByUser].GetProperty("isVerified").GetBoolean());
                Assert.False(facts[InventedCertification].GetProperty("isVerified").GetBoolean());
                Assert.True(facts[ManualVerified].GetProperty("isVerified").GetBoolean());
                Assert.Single(Directory.GetDirectories(Path.Combine(directory, "backups"), "pre-fact-review-*"));
                Assert.Single(await AuditActionsAsync(client), a => a == "FACT_VERIFICATION_RESET");

                using var stored = JsonDocument.Parse(await File.ReadAllTextAsync(factsPath));
                var onDisk = stored.RootElement.GetProperty("data").EnumerateArray().ToDictionary(f => f.GetProperty("id").GetString()!);
                Assert.False(onDisk[InventedCertification].GetProperty("isVerified").GetBoolean());
                Assert.Equal("21d571da-d871-4a06-8e14-ac5018560c25", onDisk[VerifiedByUser].GetProperty("verifiedBy").GetString());
            }
        }
        finally
        {
            if (Directory.Exists(directory)) { try { Directory.Delete(directory, true); } catch { /* best effort */ } }
        }
    }

    [Fact]
    public async Task DataImport_OfAnExportFromAnEarlierVersion_ResetsTheFactsItVerifiedWithoutTheUser()
    {
        using var factory = new ImportApiFactory();
        var client = await SignedInClientAsync(factory);
        using var form = new MultipartFormDataContent();
        var archive = new ByteArrayContent(Zip(("candidate-facts.json", EarlierFacts), ("audit.json", EarlierAudit)));
        archive.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(archive, "file", "export.zip");

        var response = await client.PostAsync("/api/data/import", form);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(2, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("factsResetForReview").GetInt32());
        var facts = (await FactsAsync(client)).ToDictionary(f => f.GetProperty("id").GetString()!);
        Assert.False(facts[AutoVerified].GetProperty("isVerified").GetBoolean());
        Assert.False(facts[InventedCertification].GetProperty("isVerified").GetBoolean());
        Assert.True(facts[VerifiedByUser].GetProperty("isVerified").GetBoolean());
        Assert.True(facts[ManualVerified].GetProperty("isVerified").GetBoolean());
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(2, dashboard.GetProperty("verifiedFacts").GetInt32());
        Assert.Equal(3, dashboard.GetProperty("factsNeedingReview").GetInt32());
    }

    private static async Task<HttpClient> SignedInClientAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var status = await client.GetFromJsonAsync<JsonElement>("/api/auth/status");
        var credentials = new { username = "jordan", password = "correct-horse-battery-staple" };
        if (!status.GetProperty("configured").GetBoolean())
        {
            (await client.PostAsJsonAsync("/api/auth/setup", credentials)).EnsureSuccessStatusCode();
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        return client;
    }

    private static async Task<JsonElement> UploadAsync(HttpClient client, byte[] document, string fileName = "Resume.docx")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(document);
        file.Headers.ContentType = new MediaTypeHeaderValue(fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? "application/pdf"
            : "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        form.Add(file, "file", fileName);
        var response = await client.PostAsync("/api/settings/master-resume", form);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> PreviewAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/candidate-profile/import/preview", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> ConfirmAsync(HttpClient client, JsonElement preview,
        IReadOnlyList<string>? items = null, IReadOnlyList<string>? replace = null, IReadOnlyList<string>? fields = null, bool linkedIn = false) =>
        client.PostAsJsonAsync("/api/candidate-profile/import/confirm", new
        {
            previewId = preview.GetProperty("previewId").GetGuid(),
            acceptedItemIds = items,
            replaceValueItemIds = replace,
            acceptedProfileFields = fields,
            acceptLinkedInUrl = linkedIn
        });

    private static JsonElement Item(JsonElement preview, string factType, string name) =>
        preview.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("factType").GetString() == factType && i.GetProperty("name").GetString() == name);

    private static string Id(JsonElement item) => item.GetProperty("id").GetString()!;

    private static List<string> AllItemIds(JsonElement preview) => preview.GetProperty("items").EnumerateArray().Select(Id).ToList();

    private static async Task<List<JsonElement>> FactsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/candidate-profile/facts")).EnumerateArray().ToList();

    private static async Task<List<string>> AuditActionsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray().Select(e => e.GetProperty("action").GetString()!).ToList();

    /// <summary>The matched skills saved with the job, as the Jobs pages read them.</summary>
    private static async Task<List<string>> StoredMatchedSkillsAsync(HttpClient client, Guid jobId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{jobId}")).GetProperty("match").GetProperty("matchedSkills").EnumerateArray().Select(s => s.GetString()!).ToList();

    /// <summary>No fact, no profile and no LinkedIn URL exist, in the API or on disk.</summary>
    private static async Task AssertNothingSavedAsync(HttpClient client, string dataDirectory)
    {
        Assert.Empty(await FactsAsync(client));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/candidate-profile")).StatusCode);
        var preferences = await client.GetFromJsonAsync<JsonElement>("/api/settings/job-search-preferences");
        Assert.Equal(JsonValueKind.Null, preferences.GetProperty("resumeLinkedInProfileUrl").ValueKind);
        Assert.Equal(JsonValueKind.Null, preferences.GetProperty("effectiveLinkedInProfileUrl").ValueKind);
        foreach (var file in new[] { "candidate-facts.json", "candidate.json", "job-search-preferences.json" })
        {
            Assert.False(File.Exists(Path.Combine(dataDirectory, file)), $"{file} was written.");
        }

        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(0, dashboard.GetProperty("verifiedFacts").GetInt32());
        Assert.Equal(0, dashboard.GetProperty("factsNeedingReview").GetInt32());
    }

    /// <summary>Creates a job that asks for the resume's skills, analyses it, and returns its match.</summary>
    private static async Task<JsonElement> AnalyzeNewJobAsync(HttpClient client)
    {
        var jobId = await CreateJobAsync(client);
        var analyzed = await client.PostAsync($"/api/jobs/{jobId}/analyze", null);
        Assert.True(analyzed.IsSuccessStatusCode, await analyzed.Content.ReadAsStringAsync());
        return (await analyzed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("job").GetProperty("match");
    }

    /// <summary>Prepares a browser application for a new job and returns the answers offered to the form filler.</summary>
    private static async Task<IReadOnlyDictionary<string, string>> PrepareFormAnswersAsync(HttpClient client, ImportApiFactory factory)
    {
        var jobId = await CreateJobAsync(client);
        var prepared = await client.PostAsJsonAsync($"/api/submissions/jobs/{jobId}/prepare", new { adapter = (string?)null });
        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        return factory.Browser.Prepared[^1].Answers;
    }

    private static async Task<Guid> CreateJobAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            title = "Backend Engineer",
            company = "Contoso GmbH",
            location = "Berlin, Germany",
            source = "MANUAL",
            url = $"https://careers.example.com/jobs/{Guid.NewGuid():N}",
            description = "We need C#, Azure and Docker experience. Visa sponsorship available."
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private sealed class ImportApiFactory : WebApplicationFactory<Program>
    {
        private readonly bool ownsDirectory;
        private readonly ScriptedModel? model;

        public string DataDirectory { get; }
        public CapturingSource Source { get; } = new();
        public CapturingBrowser Browser { get; } = new();

        /// <param name="existingDataDirectory">A directory the test prepared and removes itself; a new one is created otherwise.</param>
        /// <param name="model">Stands in for a configured language model; the offline Demo provider is used otherwise.</param>
        public ImportApiFactory(string? existingDataDirectory = null, ScriptedModel? model = null)
        {
            this.model = model;
            ownsDirectory = existingDataDirectory is null;
            DataDirectory = existingDataDirectory ?? Path.Combine(Path.GetTempPath(), $"ajh-import-api-tests-{Guid.NewGuid():N}");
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
                services.AddSingleton<IJobDiscoverySource>(Source);
                services.RemoveAll<IBrowserApplyClient>();
                services.AddSingleton<IBrowserApplyClient>(Browser);
                if (model is not null)
                {
                    services.RemoveAll<ILlmProviderResolver>();
                    services.AddSingleton<ILlmProviderResolver>(model);
                }
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("Storage__DataDirectory", null);
            Environment.SetEnvironmentVariable("Runtime__Mode", null);
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", null);
            if (ownsDirectory && Directory.Exists(DataDirectory)) { try { Directory.Delete(DataDirectory, true); } catch { /* best effort */ } }
        }
    }

    private sealed class CapturingSource : IJobDiscoverySource
    {
        public List<JobDiscoveryRequest> Requests { get; } = [];
        public string Name => "Capturing";

        public Task<JobSourceResult> SearchAsync(JobDiscoveryRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(JobSourceResult.Complete([]));
        }
    }

    private sealed class CapturingBrowser : IBrowserApplyClient
    {
        public List<FillPreviewRequest> Prepared { get; } = [];

        public Task<FillPreviewResponse> PrepareAsync(FillPreviewRequest request, CancellationToken cancellationToken)
        {
            Prepared.Add(request);
            return Task.FromResult(new FillPreviewResponse($"session-{Prepared.Count}", "Generic", [], [], null));
        }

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
