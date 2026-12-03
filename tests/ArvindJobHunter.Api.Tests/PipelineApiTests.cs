using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// The application pipeline: the board and the moves it may offer, follow-up drafts the app proposes, offer notes,
/// interview plans and the timeline of an application.
/// </summary>
public sealed class PipelineApiTests
{
    private const string Summary = "Backend engineer with nine years of experience building payment services for European banks.";

    [Fact]
    public async Task Transitions_AreTheMovesOfTheStateMachine_WithTheStagesOfTheBoard_AndWhatTheAppSetsByItself()
    {
        using var factory = new PipelineApiFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/applications/transitions")).StatusCode);
        var client = await SignedInClientAsync(factory);

        var transitions = await client.GetFromJsonAsync<JsonElement>("/api/applications/transitions");

        var moves = transitions.GetProperty("moves");
        Assert.Equal(Enum.GetNames<ApplicationStatus>(), moves.EnumerateObject().Select(move => move.Name));
        Assert.Equal(["MATCHED", "CLOSED"], Strings(moves.GetProperty("DISCOVERED")));
        Assert.Equal(["APPLIED", "AWAITING_APPROVAL", "RESUME_PREPARED", "WITHDRAWN"], Strings(moves.GetProperty("APPROVED")));
        Assert.Empty(Strings(moves.GetProperty("CLOSED")));
        var stages = transitions.GetProperty("stages").EnumerateArray().ToList();
        Assert.Equal(["FOUND", "PREPARING", "APPLIED", "INTERVIEWING", "OFFER", "CLOSED"], stages.Select(stage => stage.GetProperty("key").GetString()!));
        Assert.Equal(["RESUME_PREPARED", "AWAITING_APPROVAL", "APPROVED"], Strings(stages[1].GetProperty("statuses")));
        Assert.Equal("Set by the app when you approve the resume changes. Set by hand, no approval is recorded.",
            transitions.GetProperty("setByTheApp").GetProperty("APPROVED").GetString());
        Assert.False(transitions.GetProperty("setByTheApp").TryGetProperty("INTERVIEW", out _));
        var closing = transitions.GetProperty("closingReasons").EnumerateArray().ToList();
        Assert.Contains(closing, reason => reason.GetProperty("code").GetString() == "ANOTHER_OFFER" && reason.GetProperty("label").GetString() == "Took another offer");
    }

    [Fact]
    public async Task AJob_IsDismissedWithAReasonFromItsList_OrNone_AndAnalysingItOnPurposeTakesItUpAgain_WithTheRoleItMatched()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        var jobId = await CreateJobAsync(client);
        Assert.Contains(await ListAsync(client, "/api/jobs/dismissal-reasons"), reason => reason.GetProperty("code").GetString() == "PAY");

        // A reason an application closes for is none a job is dismissed for.
        var refused = await client.PostAsJsonAsync($"/api/jobs/{jobId}/dismiss", new { reasonCode = "NO_RESPONSE" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.True((await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("reasonCode", out _));
        Assert.NotEqual("DISMISSED", (await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{jobId}")).GetProperty("status").GetString());

        var dismissed = await (await client.PostAsJsonAsync($"/api/jobs/{jobId}/dismiss", new { reasonCode = "pay", note = "Below my range." })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("DISMISSED", "PAY", "Below my range."), (dismissed.GetProperty("status").GetString(), dismissed.GetProperty("dismissal").GetProperty("code").GetString(),
            dismissed.GetProperty("dismissal").GetProperty("note").GetString()));
        Assert.Contains(await AuditAsync(client), entry => entry.GetProperty("action").GetString() == "JOB_DISMISSED" && entry.GetProperty("details").GetString() == "Reason: PAY; note recorded");

        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();

        var taken = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{jobId}");
        Assert.NotEqual("DISMISSED", taken.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, taken.GetProperty("dismissal").ValueKind);
        // The title matched a starting role, as the fit's role part says.
        Assert.Equal("Backend Engineer", taken.GetProperty("roleFamily").GetString());
    }

    [Fact]
    public async Task AClosedApplication_TakesAReasonFromTheClosingList_AndAnOpenOneIsRefused()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        var jobId = await CreateJobAsync(client);
        var id = (await ApplicationOfAsync(client, jobId)).GetProperty("id").GetGuid();

        var open = await client.PutAsJsonAsync($"/api/applications/{id}/closing-reason", new { reasonCode = "PAY" });
        Assert.Equal(HttpStatusCode.Conflict, open.StatusCode);
        Assert.Equal("The application is not closed", (await open.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());

        (await client.PostAsJsonAsync($"/api/applications/{id}/transition", new { status = "CLOSED", reason = "Not for me" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/applications/{id}/closing-reason", new { reasonCode = "DUPLICATE" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/applications/{Guid.NewGuid()}/closing-reason", new { reasonCode = "PAY" })).StatusCode);

        var given = await client.PutAsJsonAsync($"/api/applications/{id}/closing-reason", new { reasonCode = "POSITION_FILLED", note = "Filled internally." });

        given.EnsureSuccessStatusCode();
        var reason = (await given.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("closingReason");
        Assert.Equal(("POSITION_FILLED", "Filled internally."), (reason.GetProperty("code").GetString(), reason.GetProperty("note").GetString()));
        var entries = (await client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}/timeline")).GetProperty("entries").EnumerateArray().ToList();
        Assert.Contains(entries, entry => entry.GetProperty("kind").GetString() == "REASON_GIVEN" && entry.GetProperty("title").GetString() == "Reason it closed: Position filled or closed");
    }

    [Fact]
    public async Task Analytics_CountTheJobsFoundInTheRange_FromTheirRecords_AndTheMovesTheAppMadeReconcileWithTheAuditLog()
    {
        using var factory = new PipelineApiFactory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/analytics")).StatusCode);
        var client = await SignedInClientAsync(factory);
        var jobId = await CreateJobAsync(client);
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        var id = (await ApplicationOfAsync(client, jobId)).GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/applications/{id}/transition", new { status = "CLOSED", reason = "Not for me" })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/applications/{id}/closing-reason", new { reasonCode = "ROLE" })).EnsureSuccessStatusCode();

        var report = await client.GetFromJsonAsync<JsonElement>("/api/analytics");

        Assert.Equal((1, 20), (report.GetProperty("jobsFound").GetInt32(), report.GetProperty("minimumForRate").GetInt32()));
        var found = report.GetProperty("funnel")[0];
        Assert.Equal(("FOUND", 1, jobId), (found.GetProperty("key").GetString(), found.GetProperty("reached").GetInt32(), found.GetProperty("jobIds")[0].GetGuid()));
        string Label(string groups) => report.GetProperty(groups)[0].GetProperty("label").GetString()!;
        Assert.Equal(("Added by hand", "Backend Engineer", "Germany", "No tailored resume"), (Label("bySource"), Label("byRoleFamily"), Label("byCountry"), Label("byResume")));
        var closing = report.GetProperty("closingReasons")[0];
        Assert.Equal(("ROLE", "The role", 1), (closing.GetProperty("code").GetString(), closing.GetProperty("label").GetString(), closing.GetProperty("count").GetInt32()));
        var reconciliation = report.GetProperty("reconciliation");
        Assert.Equal((2, 2, 0, 0), (reconciliation.GetProperty("moves").GetInt32(), reconciliation.GetProperty("events").GetInt32(),
            reconciliation.GetProperty("movesWithoutEventCount").GetInt32(), reconciliation.GetProperty("eventsWithoutMoveCount").GetInt32()));
        Assert.Equal(("CLOSED", "FOUND"), (report.GetProperty("jobs")[0].GetProperty("applicationStatus").GetString(), report.GetProperty("jobs")[0].GetProperty("furthestStage").GetString()));

        var tomorrow = DateTimeOffset.UtcNow.AddDays(1);
        var later = await client.GetFromJsonAsync<JsonElement>($"/api/analytics?from={Uri.EscapeDataString(tomorrow.ToString("O"))}&to={Uri.EscapeDataString(tomorrow.AddDays(7).ToString("O"))}");
        Assert.Equal(0, later.GetProperty("jobsFound").GetInt32());
        var backwards = await client.GetAsync("/api/analytics?from=2026-10-01T00:00:00Z&to=2026-09-01T00:00:00Z");
        Assert.Equal(HttpStatusCode.BadRequest, backwards.StatusCode);
        Assert.True((await backwards.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("to", out _));
    }

    [Fact]
    public async Task AMoveTheTableRefuses_Is409_AndChangesAndAuditsNothing_WhileAnAllowedMoveIsAuditedWithItsReason()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        var jobId = await CreateJobAsync(client);
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        var application = await ApplicationOfAsync(client, jobId);
        var id = application.GetProperty("id").GetGuid();
        Assert.Equal("MATCHED", application.GetProperty("status").GetString());

        var refused = await client.PostAsJsonAsync($"/api/applications/{id}/transition", new { status = "APPLIED", reason = "Dropped on Applied" });

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("Application cannot move from MATCHED to APPLIED.", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
        var unchanged = await ApplicationOfAsync(client, jobId);
        Assert.Equal(("MATCHED", application.GetProperty("history").GetArrayLength()), (unchanged.GetProperty("status").GetString(), unchanged.GetProperty("history").GetArrayLength()));
        Assert.DoesNotContain(await AuditAsync(client), entry => entry.GetProperty("action").GetString() == "APPLICATION_TRANSITION" && entry.GetProperty("outcome").GetString() == "APPLIED");

        var moved = await client.PostAsJsonAsync($"/api/applications/{id}/transition", new { status = "SHORTLISTED", reason = "Moved on the board" });

        moved.EnsureSuccessStatusCode();
        Assert.Equal("SHORTLISTED", (await moved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Contains(await AuditAsync(client), entry => entry.GetProperty("action").GetString() == "APPLICATION_TRANSITION"
            && entry.GetProperty("targetId").GetString() == id.ToString() && entry.GetProperty("details").GetString() == "MATCHED -> SHORTLISTED: Moved on the board");
    }

    [Fact]
    public async Task PreparingAgain_AfterTheResumeChangesWereApproved_TakesTheApplicationBackToPreparing_AndTheEarlierApprovalNoLongerMovesIt()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        await UploadResumeAsync(client);
        await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        var first = await PrepareAsync(client, jobId);
        var earlierApproval = await RequestApprovalAsync(client, first);
        (await client.PostAsJsonAsync($"/api/approvals/{earlierApproval}/approve", new { note = "ok" })).EnsureSuccessStatusCode();
        Assert.Equal("APPROVED", (await ApplicationOfAsync(client, jobId)).GetProperty("status").GetString());

        var second = await PrepareAsync(client, jobId);

        // The new resume version is on the application now, and it waits for the user's decisions.
        var application = await ApplicationOfAsync(client, jobId);
        Assert.Equal(("RESUME_PREPARED", second.GetProperty("resume").GetProperty("id").GetGuid()),
            (application.GetProperty("status").GetString(), application.GetProperty("resumeVersionId").GetGuid()));
        Assert.Equal(("APPROVED", "Resume changes proposed."),
            (application.GetProperty("history").EnumerateArray().Last().GetProperty("from").GetString(), application.GetProperty("history").EnumerateArray().Last().GetProperty("reason").GetString()));

        // Carrying out the earlier approval does not move an application that goes ahead with the newer version.
        (await client.PostAsJsonAsync($"/api/approvals/{earlierApproval}/execute", new { idempotencyKey = $"k-{Guid.NewGuid():N}" })).EnsureSuccessStatusCode();
        Assert.Equal("RESUME_PREPARED", (await ApplicationOfAsync(client, jobId)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task ADueReminderOnFile_GetsADraftProposedAtStartUp_WhichGoesNowhereWithoutApproval_AndAnEditWithdrawsTheApproval()
    {
        var dueAt = DateTimeOffset.UtcNow.AddHours(-1);
        var applicationId = Guid.Empty;
        using var factory = new PipelineApiFactory(async directory =>
        {
            var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "We need C# and Azure experience.");
            var application = JobApplication.Create(job.Id, ApplicationStatus.APPROVED)
                .TransitionTo(ApplicationStatus.APPLIED, "Applied on the careers page.").ScheduleFollowUp(dueAt, "Ask about next steps");
            applicationId = application.Id;
            await new JsonListRepository<Job>(new JsonFileStore<List<Job>>(directory, "jobs.json"), j => j.Id).UpsertAsync(job, CancellationToken.None);
            await new JsonListRepository<JobApplication>(new JsonFileStore<List<JobApplication>>(directory, "applications.json"), a => a.Id).UpsertAsync(application, CancellationToken.None);
        });
        var client = await SignedInClientAsync(factory);

        var draft = await EventuallyAsync(async () => (await ListAsync(client, "/api/emails")).Where(d => d.GetProperty("kind").GetString() == "FOLLOW_UP").Select(d => (JsonElement?)d).SingleOrDefault());

        Assert.Equal(("Following up: Backend Engineer application", "DRAFT"), (draft.GetProperty("subject").GetString(), draft.GetProperty("status").GetString()));
        Assert.Empty(await ListAsync(client, "/api/approvals"));
        Assert.Equal(dueAt, Assert.Single(await ListAsync(client, "/api/applications")).GetProperty("followUpProposedFor").GetDateTimeOffset());
        Assert.Contains(await AuditAsync(client), entry => entry.GetProperty("action").GetString() == "FOLLOW_UP_PROPOSED" && entry.GetProperty("targetId").GetString() == applicationId.ToString());

        // Like any draft, it goes nowhere without the user's approval, and an edit withdraws an approval given before it.
        var draftId = draft.GetProperty("id").GetGuid();
        var requested = await client.PostAsync($"/api/emails/{draftId}/request-approval?send=false", null);
        Assert.True(requested.IsSuccessStatusCode, await requested.Content.ReadAsStringAsync());
        var approvalId = (await requested.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/approvals/{approvalId}/approve", new { note = "ok" })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/emails/{draftId}", new { to = "", subject = "Following up", body = "Hello, a word of my own." })).EnsureSuccessStatusCode();

        var executed = await client.PostAsJsonAsync($"/api/approvals/{approvalId}/execute", new { idempotencyKey = $"k-{Guid.NewGuid():N}" });

        Assert.Equal(HttpStatusCode.Conflict, executed.StatusCode);
        Assert.Equal("INVALIDATED", (await client.GetFromJsonAsync<JsonElement>($"/api/approvals/{approvalId}")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task AnOfferNote_IsSavedListedAndDeleted_ARuleBrokenIsRefusedWithItsReason_AndTheAuditHoldsNoAmount()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        var application = await ApplicationOfAsync(client, await CreateJobAsync(client));
        var id = application.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/applications/{id}/offer")).StatusCode);

        var saved = await client.PutAsJsonAsync($"/api/applications/{id}/offer",
            new { basePay = 72500.5m, currency = "sgd", payPeriod = "year", workMode = "onsite", startDate = "2027-03-01", respondBy = "2026-12-10", benefits = "Medical cover" });

        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var note = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((72500.5m, "SGD", "YEAR", "ONSITE", "2027-03-01", "2026-12-10"), (note.GetProperty("basePay").GetDecimal(), note.GetProperty("currency").GetString(),
            note.GetProperty("payPeriod").GetString(), note.GetProperty("workMode").GetString(), note.GetProperty("startDate").GetString(), note.GetProperty("respondBy").GetString()));
        Assert.Equal(id, Assert.Single(await ListAsync(client, "/api/applications/offers")).GetProperty("applicationId").GetGuid());
        // Noting an offer does not move the application: the user does that.
        Assert.Equal(application.GetProperty("status").GetString(), (await ApplicationOfAsync(client, application.GetProperty("jobId").GetGuid())).GetProperty("status").GetString());

        var refused = await client.PutAsJsonAsync($"/api/applications/{id}/offer", new { basePay = -1, currency = "S$", payPeriod = "YEAR" });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var errors = (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal("The base pay cannot be below zero.", errors.GetProperty("basePay")[0].GetString());
        Assert.Equal("The currency is a code of three letters, such as EUR, GBP or USD.", errors.GetProperty("currency")[0].GetString());
        Assert.Equal(72500.5m, (await client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}/offer")).GetProperty("basePay").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/applications/{Guid.NewGuid()}/offer", new { notes = "A note" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/applications/{id}/offer")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/applications/{id}/offer")).StatusCode);
        Assert.Empty(await ListAsync(client, "/api/applications/offers"));
        var offerEvents = (await AuditAsync(client)).Where(entry => entry.GetProperty("action").GetString()!.StartsWith("OFFER_NOTE_", StringComparison.Ordinal)).ToList();
        Assert.Equal(["OFFER_NOTE_DELETED", "OFFER_NOTE_SAVED"], offerEvents.Select(entry => entry.GetProperty("action").GetString()!).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(offerEvents, entry => (entry.GetProperty("details").GetString() ?? "").Any(char.IsDigit));
    }

    [Fact]
    public async Task AnInterviewPlan_IsBuiltFromTheAnalysis_OnVerifiedFacts_KeepsTheNotes_AndRecordsTheInterviews()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        var factId = await AddVerifiedSkillAsync(client, "C#");
        var jobId = await CreateJobAsync(client);
        var plan = $"/api/jobs/{jobId}/interview-plan";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(plan, null)).StatusCode);
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(plan)).StatusCode);

        var built = await client.PostAsJsonAsync(plan, new { wordWithAi = true });

        Assert.True(built.IsSuccessStatusCode, await built.Content.ReadAsStringAsync());
        var questions = (await built.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("questions").EnumerateArray().ToList();
        var csharp = questions.Single(question => question.GetProperty("restsOn").GetString() == "C#");
        Assert.Equal(("SKILL", "C#", factId), (csharp.GetProperty("kind").GetString(), csharp.GetProperty("outline")[0].GetProperty("text").GetString(),
            Assert.Single(csharp.GetProperty("outline")[0].GetProperty("factIds").EnumerateArray()).GetGuid()));
        Assert.True(questions.Single(question => question.GetProperty("restsOn").GetString() == "Azure").GetProperty("isGap").GetBoolean());
        // The offline provider words nothing, and the plan says so.
        Assert.Equal("No AI provider is configured, so the outlines are your facts in their own words. Nothing was sent.",
            Assert.Single((await client.GetFromJsonAsync<JsonElement>(plan)).GetProperty("buildNotes").EnumerateArray()).GetString());

        var questionId = csharp.GetProperty("id").GetString();
        var noted = await client.PutAsJsonAsync($"{plan}/questions/{questionId}/notes", new { notes = "The payments rewrite." });
        noted.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{plan}/questions/{questionId}/notes", new { notes = new string('x', 2001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{plan}/questions/q-unknown/notes", new { notes = "x" })).StatusCode);
        (await client.PostAsync(plan, null)).EnsureSuccessStatusCode();
        Assert.Equal("The payments rewrite.", (await client.GetFromJsonAsync<JsonElement>(plan)).GetProperty("questions").EnumerateArray()
            .Single(question => question.GetProperty("id").GetString() == questionId).GetProperty("userNotes").GetString());

        var added = await client.PostAsJsonAsync($"{plan}/interviews", new { kind = "technical", at = "2026-12-03T10:00:00+01:00", notes = "With the platform team" });
        Assert.True(added.IsSuccessStatusCode, await added.Content.ReadAsStringAsync());
        var interview = Assert.Single((await added.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("interviews").EnumerateArray());
        Assert.Equal(("TECHNICAL", DateTimeOffset.Parse("2026-12-03T09:00:00Z")), (interview.GetProperty("kind").GetString(), interview.GetProperty("at").GetDateTimeOffset()));
        var interviewId = interview.GetProperty("id").GetGuid();
        var refused = await client.PutAsJsonAsync($"{plan}/interviews/{interviewId}", new { kind = "coffee" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("The kind of interview is one of SCREENING, TECHNICAL, HR, ONSITE, OTHER.",
            (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("kind")[0].GetString());
        Assert.Empty((await (await client.DeleteAsync($"{plan}/interviews/{interviewId}")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("interviews").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{plan}/interviews/{interviewId}")).StatusCode);

        var actions = (await AuditAsync(client)).Select(entry => entry.GetProperty("action").GetString()).ToList();
        Assert.Equal(2, actions.Count(action => action == "INTERVIEW_PLAN_BUILT"));
        Assert.Contains("INTERVIEW_NOTES_SAVED", actions);
        Assert.Contains("INTERVIEW_ADDED", actions);
        Assert.Contains("INTERVIEW_DELETED", actions);
    }

    [Fact]
    public async Task TheTimelineOfAnApplication_IsPutTogetherFromItsRecords_ForASignedInUser()
    {
        using var factory = new PipelineApiFactory();
        var client = await SignedInClientAsync(factory);
        var jobId = await CreateJobAsync(client);
        (await client.PostAsync($"/api/jobs/{jobId}/analyze", null)).EnsureSuccessStatusCode();
        var id = (await ApplicationOfAsync(client, jobId)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/api/applications/{id}/timeline")).StatusCode);

        var timeline = await client.GetFromJsonAsync<JsonElement>($"/api/applications/{id}/timeline");

        var entries = timeline.GetProperty("entries").EnumerateArray().ToList();
        Assert.Equal(("FOUND", "Job added", "Job", jobId.ToString()), (entries[0].GetProperty("kind").GetString(), entries[0].GetProperty("title").GetString(),
            entries[0].GetProperty("source").GetString(), entries[0].GetProperty("sourceId").GetString()));
        Assert.Contains(entries, entry => entry.GetProperty("kind").GetString() == "ANALYZED");
        Assert.Contains(entries, entry => entry.GetProperty("title").GetString() == "Moved to matched" && entry.GetProperty("sourceId").GetString() == id.ToString());
        Assert.Equal(entries.Select(entry => entry.GetProperty("at").GetDateTimeOffset()).Order(), entries.Select(entry => entry.GetProperty("at").GetDateTimeOffset()));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/applications/{Guid.NewGuid()}/timeline")).StatusCode);
    }

    /// <summary>Asks again until something is there: the API's background check runs beside the requests.</summary>
    private static async Task<JsonElement> EventuallyAsync(Func<Task<JsonElement?>> probe)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await probe() is { } found) return found;
            await Task.Delay(100);
        }

        throw new TimeoutException("Nothing was there after ten seconds.");
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<JsonElement>(path)).EnumerateArray().ToList();

    private static IEnumerable<string> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString()!);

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
        return (await requested.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> ApplicationOfAsync(HttpClient client, Guid jobId) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/applications")).EnumerateArray().Single(application => application.GetProperty("jobId").GetGuid() == jobId);

    private static async Task<List<JsonElement>> AuditAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray().ToList();

    private sealed class PipelineApiFactory : WebApplicationFactory<Program>
    {
        private readonly string dataDirectory = Path.Combine(Path.GetTempPath(), $"ajh-pipeline-api-tests-{Guid.NewGuid():N}");

        /// <param name="seed">Writes data files into the data directory before the API starts.</param>
        public PipelineApiFactory(Func<string, Task>? seed = null)
        {
            Environment.SetEnvironmentVariable("Storage__DataDirectory", dataDirectory);
            Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
            if (seed is not null)
            {
                Directory.CreateDirectory(dataDirectory);
                seed(dataDirectory).GetAwaiter().GetResult();
            }

            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");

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
