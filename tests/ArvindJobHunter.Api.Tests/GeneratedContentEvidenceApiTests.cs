using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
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
            "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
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
            "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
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
        // The change waits for the user's decision; approval is asked for once it is accepted.
        Assert.Equal("PROPOSED", change.GetProperty("decision").GetString());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("resumeApproval").ValueKind);
        Assert.Equal(
            ["1 change(s) proposed. 1 suggested change(s) left out: 1 named no verified fact as evidence."],
            result.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));
        var application = Assert.Single(await ListAsync(client, "/api/applications"));
        Assert.Equal("RESUME_PREPARED", application.GetProperty("status").GetString());
        Assert.Contains(application.GetProperty("history").EnumerateArray(), step => step.GetProperty("reason").GetString() == "Resume changes proposed.");

        await RequestApprovalAsync(client, result);
        Assert.Equal("AWAITING_APPROVAL", Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("status").GetString());
    }

    // Review 3, finding 11. The check that stands before a resume version is saved was never reached by a test: the
    // tests that delete a job during a run have no resume on file, so no change was proposed in them.
    [Fact]
    public async Task AJobDeletedWhileItsResumeChangesAreBeingWritten_GetsNoResumeVersion_NoApprovalAndNoLetter()
    {
        HttpClient? client = null;
        Guid jobId = default;
        var deleted = false;
        var model = new ScriptedModel(request =>
        {
            if (request.JsonSchemaName == "ResumeChanges")
            {
                // The model takes its time, and the user deletes the job in another tab meanwhile.
                client!.DeleteAsync($"/api/jobs/{jobId}").GetAwaiter().GetResult().EnsureSuccessStatusCode();
                deleted = true;
            }

            return request.JsonSchemaName switch
            {
                "JobAnalysis" => """{"requiredSkills":["C#"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
                "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
                "ResumeChanges" => $$"""{"changes":[{"section":"SUMMARY","oldText":"{{Summary}}","newText":"Backend engineer with nine years of C# experience.","evidence":["C#"]}]}""",
                _ => """{"subject":"Application","body":"I would like to apply."}"""
            };
        });
        using var factory = new EvidenceApiFactory(model);
        client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        jobId = await CreateJobAsync(client);

        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);

        Assert.True(deleted);
        Assert.Equal(HttpStatusCode.NotFound, prepared.StatusCode);
        var problem = await prepared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Job not found", problem.GetProperty("title").GetString());
        Assert.Equal("The job was deleted while this run was working on it, so nothing more was saved for it.", problem.GetProperty("detail").GetString());
        Assert.Empty(await ListAsync(client, "/api/resumes"));
        Assert.Empty(await ListAsync(client, "/api/approvals"));
        Assert.Empty(await ListAsync(client, "/api/applications"));
        Assert.Empty(await ListAsync(client, "/api/emails"));
        // The run ended where the job was found to be gone: no letter was asked for after that.
        Assert.Equal(["JobAnalysis", "ResumeChanges"], model.Requests.Select(request => request.JsonSchemaName));
    }

    [Fact]
    public async Task AChangeWhoseEvidenceWasWithdrawn_CanNeitherBeApprovedNorApplied_UntilTheFactIsVerifiedAgain()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        var factId = await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        var prepared = await PrepareAsync(client, jobId);
        var resumeId = prepared.GetProperty("resume").GetProperty("id").GetGuid();
        var approvalId = await RequestApprovalAsync(client, prepared);
        Assert.Equal(["CandidateFact:C#"], Assert.Single(prepared.GetProperty("resume").GetProperty("changes").EnumerateArray()).GetProperty("evidence").EnumerateArray().Select(e => e.GetString()!));
        const string reason = "These resume changes cannot go ahead: the evidence “C#” is not a verified fact now.";

        // The user withdraws the fact the change rests on. The change is still on file, with an open approval.
        (await client.PostAsync($"/api/candidate-profile/facts/{factId}/invalidate", null)).EnsureSuccessStatusCode();

        var approve = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/approve", new { note = "ok" });
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.StartsWith(reason, await ProblemDetailAsync(approve));
        Assert.Equal("PENDING", (await client.GetFromJsonAsync<JsonElement>($"/api/approvals/{approvalId}")).GetProperty("status").GetString());
        // Asking for a new approval of the same changes is refused for the same reason.
        var requested = await client.PostAsync($"/api/resumes/{resumeId}/request-approval", null);
        Assert.Equal(HttpStatusCode.Conflict, requested.StatusCode);
        Assert.StartsWith(reason, await ProblemDetailAsync(requested));
        Assert.Single(await ListAsync(client, "/api/approvals"));
        var blocked = Assert.Single(await ListAsync(client, "/api/audit-logs"), entry => entry.GetProperty("action").GetString() == "APPROVAL_BLOCKED");
        Assert.Equal((approvalId.ToString(), "BLOCKED"), (blocked.GetProperty("targetId").GetString(), blocked.GetProperty("outcome").GetString()));
        // Saying no stays possible, and so does verifying the fact again, which is what the message asks for.
        (await client.PostAsync($"/api/candidate-profile/facts/{factId}/verify", null)).EnsureSuccessStatusCode();
        var approved = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/approve", new { note = "ok" });
        Assert.True(approved.IsSuccessStatusCode, await approved.Content.ReadAsStringAsync());
        Assert.Equal("APPROVED", (await approved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        // Withdrawn again after the approval: the approved change is not applied.
        (await client.PostAsync($"/api/candidate-profile/facts/{factId}/invalidate", null)).EnsureSuccessStatusCode();
        var executed = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/execute", new { idempotencyKey = "evidence-1" });
        Assert.Equal(HttpStatusCode.Conflict, executed.StatusCode);
        var problem = await executed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Execution blocked", problem.GetProperty("title").GetString());
        Assert.StartsWith(reason, problem.GetProperty("detail").GetString());
        Assert.Empty(await ListAsync(client, "/api/approvals/receipts"));
        Assert.Equal("PROPOSED", (await client.GetFromJsonAsync<JsonElement>($"/api/resumes/{resumeId}")).GetProperty("status").GetString());
        Assert.Contains(await ListAsync(client, "/api/audit-logs"), entry => entry.GetProperty("action").GetString() == "EXECUTION_BLOCKED");

        // With the fact verified once more the same approval runs.
        (await client.PostAsync($"/api/candidate-profile/facts/{factId}/verify", null)).EnsureSuccessStatusCode();
        var done = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/execute", new { idempotencyKey = "evidence-2" });
        Assert.True(done.IsSuccessStatusCode, await done.Content.ReadAsStringAsync());
        Assert.Equal("SUCCESS", (await done.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result").GetString());
    }

    [Fact]
    public async Task ARejection_IsRecorded_AlsoWhenTheEvidenceWasWithdrawn()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        var factId = await AddVerifiedSkillAsync(client, "C#");
        var prepared = await PrepareAsync(client, await CreateJobAsync(client));
        var approvalId = await RequestApprovalAsync(client, prepared);
        (await client.PostAsync($"/api/candidate-profile/facts/{factId}/invalidate", null)).EnsureSuccessStatusCode();

        var rejected = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/reject", new { note = "no longer true" });

        Assert.True(rejected.IsSuccessStatusCode, await rejected.Content.ReadAsStringAsync());
        Assert.Equal("REJECTED", (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task AJobMatchedBeforeASkillWasVerified_IsMatchedAgain_SoThatVerifyingAsAskedLeadsSomewhere()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        var jobId = await CreateJobAsync(client);
        // Analysed while nothing is verified: the stored match names no skill.
        var analyzed = await client.PostAsync($"/api/jobs/{jobId}/analyze", null);
        Assert.True(analyzed.IsSuccessStatusCode, await analyzed.Content.ReadAsStringAsync());
        Assert.Empty((await analyzed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("job").GetProperty("match").GetProperty("matchedSkills").EnumerateArray());
        var first = await PrepareAsync(client, jobId);
        Assert.Contains("no fact about you is verified yet", first.GetProperty("notes").EnumerateArray().First().GetString());

        // The user does what the note asks for, and prepares again.
        await AddVerifiedSkillAsync(client, "C#");
        var second = await PrepareAsync(client, jobId);

        // The job was matched again, so the skill that is verified now is used. It is matched from the analysis that
        // is stored: this used to expect "AnalyzeJobTool" first, which read the posting a second time and, with an AI
        // provider, sent it a second time (review 3, finding 2).
        Assert.Equal(["MatchJobTool", "ReadResumeTool", "CustomizeResumeTool", "GenerateCoverLetterTool"], ToolsCalled(second));
        Assert.Equal(["C#"], second.GetProperty("job").GetProperty("match").GetProperty("matchedSkills").EnumerateArray().Select(s => s.GetString()!));
        Assert.Equal(["CandidateFact:C#"], Assert.Single(second.GetProperty("resume").GetProperty("changes").EnumerateArray()).GetProperty("evidence").EnumerateArray().Select(e => e.GetString()!));
        Assert.Contains("My verified experience includes C#,", second.GetProperty("coverLetter").GetProperty("body").GetString());
        Assert.Empty(second.GetProperty("notes").EnumerateArray());

        // Nothing was verified or withdrawn since, so preparing once more does not match the job a third time.
        var third = await PrepareAsync(client, jobId);
        Assert.Equal(["ReadResumeTool", "CustomizeResumeTool", "GenerateCoverLetterTool"], ToolsCalled(third));
    }

    [Fact]
    public async Task PreparingAgainWithNothingToPropose_LeavesAnApplicationThatHasAResumeWhereItIs()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        var factId = await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        var first = await PrepareAsync(client, jobId);
        var resumeId = first.GetProperty("resume").GetProperty("id").GetGuid();
        Assert.Equal("RESUME_PREPARED", Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("status").GetString());
        (await client.PostAsync($"/api/candidate-profile/facts/{factId}/invalidate", null)).EnsureSuccessStatusCode();

        var second = await PrepareAsync(client, jobId);

        // Nothing can be proposed now. The earlier resume is still on the application, which does not step back.
        Assert.Equal(JsonValueKind.Null, second.GetProperty("resume").ValueKind);
        var application = Assert.Single(await ListAsync(client, "/api/applications"));
        Assert.Equal("RESUME_PREPARED", application.GetProperty("status").GetString());
        Assert.Equal(resumeId, application.GetProperty("resumeVersionId").GetGuid());
        Assert.DoesNotContain(application.GetProperty("history").EnumerateArray().Skip(1),
            step => step.GetProperty("to").GetString() == "SHORTLISTED" && step.GetProperty("from").GetString() == "RESUME_PREPARED");
    }

    [Fact]
    public async Task AMasterResumeThatCannotBeRead_IsReportedAsThat_AndNotAsMissing()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        // The file is where the settings say it is, but it is no longer a document that can be opened.
        var path = (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("masterResumePath").GetString()!;
        await File.WriteAllTextAsync(path, "this is not a Word document");

        var prepared = await PrepareAsync(client, jobId);

        Assert.Equal(JsonValueKind.Null, prepared.GetProperty("resume").ValueKind);
        var note = prepared.GetProperty("notes").EnumerateArray().First().GetString()!;
        Assert.StartsWith("No resume change was proposed. The master resume could not be read: ", note);
        Assert.DoesNotContain("no master resume is set", note);
        // No model was asked to change a resume nobody could read; the letter does not depend on the file.
        Assert.Equal(["AnalyzeJobTool", "MatchJobTool", "ReadResumeTool", "GenerateCoverLetterTool"], ToolsCalled(prepared));
        Assert.NotEqual(JsonValueKind.Null, prepared.GetProperty("coverLetter").ValueKind);
        Assert.Empty(await ListAsync(client, "/api/approvals"));
    }

    [Fact]
    public async Task TheUserDecidesOnEachChange_AndApprovalIsAskedForOnlyTheAcceptedOnes()
    {
        var model = new ScriptedModel(request => request.JsonSchemaName switch
        {
            "JobAnalysis" => """{"requiredSkills":["C#"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
            "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
            "ResumeChanges" => $$"""
                {"changes":[
                  {"section":"SUMMARY","oldText":"{{Summary}}","newText":"Backend engineer with nine years of experience building C# payment services for European banks.","evidence":["C#"]},
                  {"section":"SKILLS","oldText":"C#, Azure","newText":"Azure, C#","evidence":["C#"]}
                ]}
                """,
            _ => """{"subject":"Application","body":"I would like to apply."}"""
        });
        using var factory = new EvidenceApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var prepared = await PrepareAsync(client, await CreateJobAsync(client));
        var resumeId = prepared.GetProperty("resume").GetProperty("id").GetGuid();
        Assert.Equal(["c1", "c2"], prepared.GetProperty("resume").GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("id").GetString()!));

        var accepted = await DecideAsync(client, resumeId, "c1", "accepted");
        var rejected = await DecideAsync(client, resumeId, "c2", "REJECTED");
        var again = await DecideAsync(client, resumeId, "c1", "ACCEPTED");

        var changes = again.GetProperty("changes").EnumerateArray().ToList();
        Assert.Equal(["ACCEPTED", "REJECTED"], changes.Select(c => c.GetProperty("decision").GetString()!));
        Assert.All(changes, c => Assert.NotEqual(JsonValueKind.Null, c.GetProperty("decidedAt").ValueKind));
        Assert.Equal(accepted.GetProperty("changes")[0].GetProperty("decidedAt").GetString(), changes[0].GetProperty("decidedAt").GetString());
        Assert.Equal("REJECTED", rejected.GetProperty("changes")[1].GetProperty("decision").GetString());
        // Deciding as before records nothing new.
        var audit = await ListAsync(client, "/api/audit-logs");
        Assert.Single(audit, entry => entry.GetProperty("action").GetString() == "RESUME_CHANGE_ACCEPTED");
        var rejection = Assert.Single(audit, entry => entry.GetProperty("action").GetString() == "RESUME_CHANGE_REJECTED");
        Assert.Equal((resumeId.ToString(), "c2 (SKILLS)"), (rejection.GetProperty("targetId").GetString(), rejection.GetProperty("details").GetString()));

        var requested = await client.PostAsync($"/api/resumes/{resumeId}/request-approval", null);

        Assert.True(requested.IsSuccessStatusCode, await requested.Content.ReadAsStringAsync());
        var summary = (await requested.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("summary").GetString()!;
        Assert.StartsWith("Apply 1 resume change(s) for job ", summary);
        Assert.Contains(". Left out: 1 rejected and 0 undecided change(s)", summary);
        // The approval names what it covers: the accepted change, and not the rejected one.
        Assert.Contains($"\n\nChanges:\n- c1 SUMMARY: “{Summary}” → “Backend engineer with nine years of experience building C# payment services for European banks.”", summary);
        Assert.DoesNotContain("SKILLS", summary);
    }

    [Fact]
    public async Task ChangingADecision_WithdrawsTheApprovalAskedForBefore_AndTheApplicationWaitsForANewOne()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var prepared = await PrepareAsync(client, await CreateJobAsync(client));
        var resumeId = prepared.GetProperty("resume").GetProperty("id").GetGuid();
        var approvalId = await RequestApprovalAsync(client, prepared);
        Assert.Equal("AWAITING_APPROVAL", Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("status").GetString());

        var rejected = await DecideAsync(client, resumeId, "c1", "REJECTED");

        Assert.Equal(("PROPOSED", JsonValueKind.Null), (rejected.GetProperty("status").GetString(), rejected.GetProperty("approvalId").ValueKind));
        Assert.Equal("INVALIDATED", (await client.GetFromJsonAsync<JsonElement>($"/api/approvals/{approvalId}")).GetProperty("status").GetString());
        var application = Assert.Single(await ListAsync(client, "/api/applications"));
        Assert.Equal("RESUME_PREPARED", application.GetProperty("status").GetString());
        Assert.Equal("The accepted resume changes changed; approval is asked for again.", application.GetProperty("history").EnumerateArray().Last().GetProperty("reason").GetString());
        var tooEarly = await client.PostAsync($"/api/resumes/{resumeId}/request-approval", null);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        Assert.Equal("No change is accepted yet. Accept the changes you want in your resume, then ask for approval.", await ProblemDetailAsync(tooEarly));

        // Undecided again, then accepted: a new approval is asked for, and the application waits for it.
        var reopened = await DecideAsync(client, resumeId, "c1", "PROPOSED");
        Assert.Equal(JsonValueKind.Null, reopened.GetProperty("changes")[0].GetProperty("decidedAt").ValueKind);
        var newApprovalId = await RequestApprovalAsync(client, prepared);

        Assert.NotEqual(approvalId, newApprovalId);
        Assert.Equal("AWAITING_APPROVAL", Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("status").GetString());
        var actions = (await ListAsync(client, "/api/audit-logs")).Select(entry => entry.GetProperty("action").GetString()).ToList();
        Assert.Contains("RESUME_CHANGE_REOPENED", actions);
        Assert.Contains("APPROVAL_INVALIDATED", actions);
    }

    [Fact]
    public async Task ADecision_IsRefused_ForAnUnknownVersionChangeOrDecision_AndOnceTheResumeIsWritten()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var prepared = await PrepareAsync(client, await CreateJobAsync(client));
        var resumeId = prepared.GetProperty("resume").GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/resumes/{Guid.NewGuid()}/changes/c1/decision", new { status = "ACCEPTED" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/c9/decision", new { status = "ACCEPTED" })).StatusCode);
        foreach (var status in new[] { "MAYBE", "APPROVED", "" })
        {
            var invalid = await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/c1/decision", new { status });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("A change is ACCEPTED, REJECTED or PROPOSED.", (await invalid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("status")[0].GetString());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/c1/decision", new { })).StatusCode);

        var versions = factory.Services.GetRequiredService<IRepository<ResumeVersion>>();
        var version = (await versions.GetAsync(resumeId, CancellationToken.None))!;
        await versions.UpsertAsync(version.MarkGenerated(Path.Combine(Path.GetTempPath(), "written.docx")), CancellationToken.None);
        var written = await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/c1/decision", new { status = "ACCEPTED" });

        Assert.Equal(HttpStatusCode.Conflict, written.StatusCode);
        Assert.Equal("This tailored resume was already written. Choose “Prepare application” again to change it.", await ProblemDetailAsync(written));
        Assert.Equal("PROPOSED", (await client.GetFromJsonAsync<JsonElement>($"/api/resumes/{resumeId}")).GetProperty("changes")[0].GetProperty("decision").GetString());
    }

    // A version proposed before changes were checked for what they claim. Its change counts as accepted, as it did then,
    // but it states a number no fact states; it can no longer be approved or accepted again, only rejected.
    [Fact]
    public async Task AChangeStoredByAnEarlierVersion_ThatStatesWhatItsFactsDoNot_CannotBeApproved_OnlyRejected()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        var now = DateTimeOffset.UtcNow;
        var legacy = new ResumeVersion(Guid.NewGuid(), jobId, "master.docx", null, ResumeVersionStatus.PROPOSED,
            [new ResumeChange("SUMMARY", Summary, "Backend engineer with twelve years of C# experience.", ["CandidateFact:C#"])], null, now, now);
        await factory.Services.GetRequiredService<IRepository<ResumeVersion>>().UpsertAsync(legacy, CancellationToken.None);
        const string reason = "These resume changes cannot go ahead: the change to “SUMMARY” states “twelve”, which neither the facts it names nor the text it replaces state. " +
                              "Reject that change, or add and verify the fact that states it on the Profile page and choose “Prepare application” again.";

        var stored = await client.GetFromJsonAsync<JsonElement>($"/api/resumes/{legacy.Id}");
        var requested = await client.PostAsync($"/api/resumes/{legacy.Id}/request-approval", null);

        Assert.Equal(("c1", JsonValueKind.Null), (stored.GetProperty("changes")[0].GetProperty("id").GetString(), stored.GetProperty("changes")[0].GetProperty("decision").ValueKind));
        Assert.Equal(HttpStatusCode.Conflict, requested.StatusCode);
        Assert.Equal(reason, await ProblemDetailAsync(requested));
        Assert.Equal("REJECTED", (await DecideAsync(client, legacy.Id, "c1", "REJECTED")).GetProperty("changes")[0].GetProperty("decision").GetString());
        var accepted = await client.PostAsJsonAsync($"/api/resumes/{legacy.Id}/changes/c1/decision", new { status = "ACCEPTED" });
        Assert.Equal(HttpStatusCode.Conflict, accepted.StatusCode);
        var problem = await accepted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Change not accepted", reason), (problem.GetProperty("title").GetString(), problem.GetProperty("detail").GetString()));
        Assert.Empty(await ListAsync(client, "/api/approvals"));
    }

    [Fact]
    public async Task ASentenceOfALetterOrAnEmailThatNoVerifiedFactStates_IsLeftOut_AndANoteNamesIt()
    {
        var model = new ScriptedModel(request => request.JsonSchemaName switch
        {
            "JobAnalysis" => """{"requiredSkills":["C#"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
            "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
            "ResumeChanges" => """{"changes":[]}""",
            "RecruiterEmail" => """{"subject":"Backend Engineer at Contoso GmbH","body":"Hello Jane,\n\nMy experience includes C#. I have twelve years of it.\n\nBest regards,"}""",
            _ => """{"subject":"Application","body":"Dear Hiring Team,\n\nMy experience includes C#. I led a team of twelve engineers.\n\nKind regards,"}"""
        });
        using var factory = new EvidenceApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        const string advice = " If one is true, add the fact on the Profile page, verify it, and draft again.";

        var prepared = await PrepareAsync(client, jobId);

        Assert.Equal(
            ["No resume change was proposed.", "The cover letter leaves out 1 sentence(s) of the draft that stated what no verified fact states: “I led a team of twelve engineers.”" + advice],
            prepared.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));
        Assert.Equal("Dear Hiring Team,\n\nMy experience includes C#.\n\nKind regards,", Assert.Single(await ListAsync(client, "/api/emails")).GetProperty("body").GetString());

        (await client.PutAsJsonAsync($"/api/jobs/{jobId}/recruiter-contact", new { status = "USER_PROVIDED", name = "Jane", email = "jane@contoso.example", source = "Company careers page" })).EnsureSuccessStatusCode();
        var drafted = await client.PostAsJsonAsync($"/api/jobs/{jobId}/recruiter-email", new { recipient = (string?)null });

        Assert.True(drafted.IsSuccessStatusCode, await drafted.Content.ReadAsStringAsync());
        var email = await drafted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("jane@contoso.example", "Backend Engineer at Contoso GmbH"), (email.GetProperty("to").GetString(), email.GetProperty("subject").GetString()));
        Assert.Equal("Hello Jane,\n\nMy experience includes C#.\n\nBest regards,", email.GetProperty("body").GetString());
        Assert.Equal(
            ["The email leaves out 1 sentence(s) of the draft that stated what no verified fact states: “I have twelve years of it.”" + advice],
            email.GetProperty("notes").EnumerateArray().Select(note => note.GetString()!));
    }

    // ---- The keyword estimate (step 4.1) and the side-by-side review (step 4.4)

    [Fact]
    public async Task TheKeywordEstimate_NeedsAnAnalysisAndAMaster_AndReadsTheMasterOrATailoredVersion()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);

        var notAnalyzed = await client.GetAsync($"/api/jobs/{jobId}/ats-estimate");
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        var noMaster = await client.GetAsync($"/api/jobs/{jobId}/ats-estimate");

        Assert.Equal(HttpStatusCode.Conflict, notAnalyzed.StatusCode);
        Assert.Equal("Analyze the job first: the estimate compares your resume with the skills the analysis read in the posting.", await ProblemDetailAsync(notAnalyzed));
        Assert.Equal(HttpStatusCode.Conflict, noMaster.StatusCode);
        Assert.Equal("No master resume is on file for this job. Upload one in Settings.", await ProblemDetailAsync(noMaster));

        await UploadResumeAsync(client);
        var master = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{jobId}/ats-estimate");

        Assert.Equal(("MASTER", AtsEstimatorRules), (master.GetProperty("source").GetString(), master.GetProperty("rulesVersion").GetString()));
        Assert.Contains("estimate", master.GetProperty("disclaimer").GetString());
        var terms = master.GetProperty("terms").EnumerateArray().ToDictionary(t => t.GetProperty("term").GetString()!, t => t.GetProperty("found").GetBoolean());
        Assert.True(terms["C#"]);
        Assert.Equal(terms.Count(t => t.Value), master.GetProperty("required").GetProperty("found").GetInt32() + master.GetProperty("preferred").GetProperty("found").GetInt32());
        Assert.Contains(master.GetProperty("checks").EnumerateArray(), check => check.GetProperty("key").GetString() == "fileType" && check.GetProperty("outcome").GetString() == "OK");

        var prepared = await PrepareAsync(client, jobId);
        var resumeId = prepared.GetProperty("resume").GetProperty("id").GetGuid();
        var tailored = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{jobId}/ats-estimate?resumeVersionId={resumeId}");

        Assert.Equal(("TAILORED", resumeId.ToString()), (tailored.GetProperty("source").GetString(), tailored.GetProperty("resumeVersionId").GetString()));
        // Nothing is accepted yet, so the copy reads as the master does.
        Assert.Equal(master.GetProperty("score").GetInt32(), tailored.GetProperty("score").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{jobId}/ats-estimate?resumeVersionId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{Guid.NewGuid()}/ats-estimate")).StatusCode);
        // A version is read only for its own job.
        var otherJob = await CreateJobAsync(client);
        (await client.PostAsync($"/api/jobs/{otherJob}/analyze", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/jobs/{otherJob}/ats-estimate?resumeVersionId={resumeId}")).StatusCode);
    }

    private const string AtsEstimatorRules = "ats-estimate-1";

    [Fact]
    public async Task TheReview_ShowsTheMasterAndTheCopySideBySide_WithTheOutcomeOfEachChange_AndTheEstimateBeforeAndAfter()
    {
        var model = new ScriptedModel(request => request.JsonSchemaName switch
        {
            "JobAnalysis" => """{"requiredSkills":["C#","Kubernetes"],"niceToHaveSkills":[],"seniorityLevel":"Senior","summary":"s","responsibilities":[]}""",
            "JobMatch" => throw new InvalidOperationException("No model is asked for a fit score."),
            "ResumeChanges" => $$"""
                {"changes":[
                  {"section":"SUMMARY","oldText":"{{Summary}}","newText":"Backend engineer with nine years of experience building payment services for European banks on Kubernetes.","evidence":["Kubernetes"]},
                  {"section":"SKILLS","oldText":"C#, Azure","newText":"Azure, C#","evidence":["C#"]}
                ]}
                """,
            _ => """{"subject":"Application","body":"I would like to apply."}"""
        });
        using var factory = new EvidenceApiFactory(model);
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        await AddVerifiedSkillAsync(client, "Kubernetes");
        var prepared = await PrepareAsync(client, await CreateJobAsync(client));
        var resumeId = prepared.GetProperty("resume").GetProperty("id").GetGuid();
        await DecideAsync(client, resumeId, "c1", "ACCEPTED");

        var review = await client.GetFromJsonAsync<JsonElement>($"/api/resumes/{resumeId}/review");

        var paragraphs = review.GetProperty("paragraphs").EnumerateArray().ToList();
        Assert.Equal(["Jordan Avery", Summary, "Skills", "C#, Azure"], paragraphs.Select(p => p.GetProperty("master").GetString()!));
        Assert.Equal(["Jordan Avery", "Backend engineer with nine years of experience building payment services for European banks on Kubernetes.", "Skills", "C#, Azure"],
            paragraphs.Select(p => p.GetProperty("tailored").GetString()!));
        Assert.Equal([false, true, false, false], paragraphs.Select(p => p.GetProperty("changed").GetBoolean()));
        Assert.Equal(["c1"], paragraphs[1].GetProperty("changeIds").EnumerateArray().Select(id => id.GetString()!));
        var changes = review.GetProperty("changes").EnumerateArray().ToList();
        Assert.Equal([("c1", "APPLIED", 1), ("c2", "NOT_ACCEPTED", 3)],
            changes.Select(c => (c.GetProperty("id").GetString()!, c.GetProperty("outcome").GetString()!, c.GetProperty("paragraphIndex").GetInt32())));
        Assert.Equal((50, 100), (review.GetProperty("before").GetProperty("score").GetInt32(), review.GetProperty("after").GetProperty("score").GetInt32()));
        Assert.Equal(("MASTER", "TAILORED"), (review.GetProperty("before").GetProperty("source").GetString(), review.GetProperty("after").GetProperty("source").GetString()));
        Assert.Equal(JsonValueKind.Null, review.GetProperty("estimateUnavailable").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/resumes/{Guid.NewGuid()}/review")).StatusCode);
    }

    [Fact]
    public async Task TheReview_SaysWhyThereIsNoEstimate_AndIsRefusedWhenTheMasterIsGone()
    {
        using var factory = new EvidenceApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        var masterPath = (await client.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("masterResumePath").GetString()!;
        var jobId = await CreateJobAsync(client);
        var versions = factory.Services.GetRequiredService<IRepository<ResumeVersion>>();
        var change = new ResumeChange("SKILLS", "C#, Azure", "Azure, C#", ["CandidateFact:C#"]);
        var notAnalyzed = ResumeVersion.Propose(jobId, masterPath, [change]);
        var masterGone = ResumeVersion.Propose(jobId, Path.Combine(Path.GetTempPath(), $"gone-{Guid.NewGuid():N}.docx"), [change]);
        await versions.UpsertAsync(notAnalyzed, CancellationToken.None);
        await versions.UpsertAsync(masterGone, CancellationToken.None);

        var review = await client.GetFromJsonAsync<JsonElement>($"/api/resumes/{notAnalyzed.Id}/review");
        var gone = await client.GetAsync($"/api/resumes/{masterGone.Id}/review");

        Assert.Equal("Analyze the job to see the estimate before and after.", review.GetProperty("estimateUnavailable").GetString());
        Assert.Equal(JsonValueKind.Null, review.GetProperty("before").ValueKind);
        Assert.Equal(["Jordan Avery", Summary, "Skills", "C#, Azure"], review.GetProperty("paragraphs").EnumerateArray().Select(p => p.GetProperty("tailored").GetString()!));
        Assert.Equal(HttpStatusCode.Conflict, gone.StatusCode);
        Assert.Equal("No master resume is on file for this job. Upload one in Settings.", await ProblemDetailAsync(gone));
    }

    private static async Task<JsonElement> DecideAsync(HttpClient client, Guid resumeId, string changeId, string status)
    {
        var decided = await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/{changeId}/decision", new { status });
        Assert.True(decided.IsSuccessStatusCode, await decided.Content.ReadAsStringAsync());
        return await decided.Content.ReadFromJsonAsync<JsonElement>();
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

    private static async Task<Guid> AddVerifiedSkillAsync(HttpClient client, string name)
    {
        var created = await client.PostAsJsonAsync("/api/candidate-profile/facts", new { factType = "SKILL", name, value = name, sourceReference = "Test setup" });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/candidate-profile/facts/{id}/verify", null)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<JsonElement> PrepareAsync(HttpClient client, Guid jobId)
    {
        var prepared = await client.PostAsync($"/api/jobs/{jobId}/prepare", null);
        Assert.True(prepared.IsSuccessStatusCode, await prepared.Content.ReadAsStringAsync());
        return await prepared.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>Accepts every proposed change, as the user does on the job page, and asks for approval of them.</summary>
    private static async Task<Guid> RequestApprovalAsync(HttpClient client, JsonElement prepared)
    {
        var resume = prepared.GetProperty("resume");
        var resumeId = resume.GetProperty("id").GetGuid();
        foreach (var change in resume.GetProperty("changes").EnumerateArray())
        {
            var decided = await client.PostAsJsonAsync($"/api/resumes/{resumeId}/changes/{change.GetProperty("id").GetString()}/decision", new { status = "ACCEPTED" });
            Assert.True(decided.IsSuccessStatusCode, await decided.Content.ReadAsStringAsync());
        }

        var requested = await client.PostAsync($"/api/resumes/{resumeId}/request-approval", null);
        Assert.True(requested.IsSuccessStatusCode, await requested.Content.ReadAsStringAsync());
        var approval = await requested.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PENDING", approval.GetProperty("status").GetString());
        return approval.GetProperty("id").GetGuid();
    }

    private static List<string> ToolsCalled(JsonElement result) =>
        result.GetProperty("run").GetProperty("toolCalls").EnumerateArray().Select(call => call.GetProperty("toolName").GetString()!).ToList();

    private static async Task<string> ProblemDetailAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;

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
