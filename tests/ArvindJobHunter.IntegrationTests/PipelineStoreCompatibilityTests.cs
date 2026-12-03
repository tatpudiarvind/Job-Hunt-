using System.Text.Json;
using System.Text.Json.Serialization;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Persistence;

namespace ArvindJobHunter.IntegrationTests;

/// <summary>The data files of the application pipeline as earlier builds wrote them, read through the real JSON stores.</summary>
public sealed class PipelineStoreCompatibilityTests : IDisposable
{
    private const string ApplicationId = "4f6d2a8e-1b3c-4d5e-8f70-a1b2c3d4e5f6";
    private const string JobId = "8a9b0c1d-2e3f-4a5b-9c6d-7e8f9a0b1c2d";
    private static readonly DateTimeOffset DueAt = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    // Exactly the shape the builds before Phase 5 wrote: no followUpProposedFor.
    private static readonly string EarlierApplications = $$"""
        {
          "schemaVersion": 1,
          "lastUpdated": "2026-11-13T09:00:00+00:00",
          "data": [
            {
              "id": "{{ApplicationId}}", "jobId": "{{JobId}}", "status": "APPLIED", "resumeVersionId": null, "coverLetterDraftId": null, "notes": null,
              "createdAt": "2026-11-10T09:00:00+00:00", "updatedAt": "2026-11-13T09:00:00+00:00",
              "history": [
                { "from": null, "to": "APPROVED", "at": "2026-11-10T09:00:00+00:00", "reason": "Created" },
                { "from": "APPROVED", "to": "APPLIED", "at": "2026-11-13T09:00:00+00:00", "reason": "Submitted via company." }
              ],
              "followUpDueAt": "2026-11-20T09:00:00+00:00", "followUpNote": "No reply after 7 days - consider a follow-up email"
            }
          ]
        }
        """;

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-pipeline-compat-{Guid.NewGuid():N}");

    public PipelineStoreCompatibilityTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    private JsonListRepository<JobApplication> Applications() =>
        new(new JsonFileStore<List<JobApplication>>(directory, "applications.json"), a => a.Id);

    [Fact]
    public async Task AnApplicationOfAnEarlierBuild_LoadsWithNoDraftProposed_AndWhatThisBuildWritesIsReadByThatBuild()
    {
        File.WriteAllText(Path.Combine(directory, "applications.json"), EarlierApplications);

        var loaded = Assert.Single(await Applications().ListAsync(CancellationToken.None));

        Assert.Equal((ApplicationStatus.APPLIED, DueAt, (DateTimeOffset?)null), (loaded.Status, loaded.FollowUpDueAt!.Value, loaded.FollowUpProposedFor));
        Assert.True(loaded.NeedsFollowUpProposal(DueAt.AddMinutes(1)));

        await Applications().UpsertAsync(loaded.MarkFollowUpProposed(), CancellationToken.None);

        var saved = Assert.Single(await Applications().ListAsync(CancellationToken.None));
        Assert.Equal(DueAt, saved.FollowUpProposedFor);
        Assert.False(saved.NeedsFollowUpProposal(DueAt.AddMinutes(1)));
        var earlier = Assert.Single(JsonSerializer.Deserialize<EarlierEnvelope>(File.ReadAllText(Path.Combine(directory, "applications.json")), EarlierOptions)!.Data);
        Assert.Equal((Guid.Parse(ApplicationId), ApplicationStatus.APPLIED, (DateTimeOffset?)DueAt), (earlier.Id, earlier.Status, earlier.FollowUpDueAt));
    }

    [Fact]
    public async Task AnOfferNote_IsWrittenToItsOwnFile_AndReadBackExactly()
    {
        var store = new JsonListRepository<OfferNote>(new JsonFileStore<List<OfferNote>>(directory, "offers.json"), o => o.ApplicationId);
        var note = OfferNote.Entered(Guid.Parse(ApplicationId), Guid.Parse(JobId), 72500.55m, "SGD", "YEAR", "Up to 15%", null, "Singapore", "ONSITE",
            new DateOnly(2027, 3, 1), new DateOnly(2026, 12, 10), "Medical cover", null, DueAt);

        await store.UpsertAsync(note, CancellationToken.None);

        var file = File.ReadAllText(Path.Combine(directory, "offers.json"));
        Assert.Contains("\"basePay\": 72500.55", file);
        Assert.Contains("\"startDate\": \"2027-03-01\"", file);
        var read = Assert.Single(await new JsonListRepository<OfferNote>(new JsonFileStore<List<OfferNote>>(directory, "offers.json"), o => o.ApplicationId).ListAsync(CancellationToken.None));
        Assert.Equal(note, read);
        Assert.False(File.Exists(Path.Combine(directory, "applications.json")));
    }

    [Fact]
    public async Task AnInterviewPlan_IsWrittenToItsOwnFile_AndReadBackWithItsQuestionsNotesAndInterviews()
    {
        var fact = Guid.NewGuid();
        var plan = InterviewPlan.Empty(Guid.Parse(JobId), DueAt)
            .Rebuilt(1, [new InterviewQuestion(InterviewQuestion.IdFor(InterviewQuestion.Skill, "C#"), InterviewQuestion.Skill, "The posting asks for C#.", "C#",
                [new OutlinePoint("C#", [fact], OutlinePoint.Rules, ["0123456789abcdef"])])], null, null, ["A note of the build."], DueAt)
            .WithNotes(InterviewQuestion.IdFor(InterviewQuestion.Skill, "C#"), "My notes.", DueAt)
            .WithInterview(ScheduledInterview.Entered(Guid.NewGuid(), "hr", DueAt.AddDays(1), null, DueAt), DueAt);
        JsonListRepository<InterviewPlan> Plans() => new(new JsonFileStore<List<InterviewPlan>>(directory, "interview-plans.json"), p => p.JobId);

        await Plans().UpsertAsync(plan, CancellationToken.None);

        var read = Assert.Single(await Plans().ListAsync(CancellationToken.None));
        var question = Assert.Single(read.Questions);
        Assert.Equal(("My notes.", "C#", fact, false), (question.UserNotes, question.Outline[0].Text, question.Outline[0].FactIds[0], question.IsGap));
        Assert.Equal(["0123456789abcdef"], question.Outline[0].FactVersions!);
        Assert.Equal(plan.Interviews, read.Interviews);
        Assert.Equal(["A note of the build."], read.BuildNotes);
    }

    [Fact]
    public async Task AnApplicationOfAnEarlierBuild_HasNoClosingReason_AndOneGivenWhenItClosesIsReadBackByBothBuilds()
    {
        File.WriteAllText(Path.Combine(directory, "applications.json"), EarlierApplications);
        var loaded = Assert.Single(await Applications().ListAsync(CancellationToken.None));
        Assert.Null(loaded.ClosingReason);
        // An application that is still open has no reason to give.
        Assert.Throws<InvalidOperationException>(() => loaded.WithClosingReason(OutcomeReasons.Given(OutcomeReasons.Closing, "PAY", null, DueAt)));

        var closed = loaded.TransitionTo(ApplicationStatus.REJECTED, "Turned down")
            .WithClosingReason(OutcomeReasons.Given(OutcomeReasons.Closing, "no_reason_given", " By email. ", DueAt));
        await Applications().UpsertAsync(closed, CancellationToken.None);

        var read = Assert.Single(await Applications().ListAsync(CancellationToken.None));
        Assert.Equal(new OutcomeReason("NO_REASON_GIVEN", "By email.", DueAt), read.ClosingReason);
        var earlier = Assert.Single(JsonSerializer.Deserialize<EarlierEnvelope>(File.ReadAllText(Path.Combine(directory, "applications.json")), EarlierOptions)!.Data);
        Assert.Equal(ApplicationStatus.REJECTED, earlier.Status);
    }

    [Fact]
    public async Task AnAgentRunOfAnEarlierBuild_HasToolCallsWithoutAPrompt_AndAPromptRecordedNowIsReadBack()
    {
        // As the builds before Phase 6 wrote it: a tool call names no prompt.
        var runId = Guid.NewGuid();
        File.WriteAllText(Path.Combine(directory, "agent-runs.json"), $$"""
            {"schemaVersion":1,"lastUpdated":"2026-11-13T09:00:05+00:00","data":[
              {"id":"{{runId}}","agentName":"JobApplicationAgent","workflow":"AnalyzeAndMatch","jobId":"{{JobId}}","status":"COMPLETED","mode":"DEMO",
               "startedBy":"{{Guid.Empty}}","startedAt":"2026-11-13T09:00:00+00:00","completedAt":"2026-11-13T09:00:05+00:00","error":null,"llmProvider":"OpenAI",
               "toolCalls":[{"toolName":"AnalyzeJobTool","inputSummary":"{}","outputSummary":"3 required","succeeded":true,"at":"2026-11-13T09:00:04+00:00","durationMs":4000}]}]}
            """);
        JsonListRepository<AgentRun> Runs() => new(new JsonFileStore<List<AgentRun>>(directory, "agent-runs.json"), run => run.Id);

        var loaded = Assert.Single(await Runs().ListAsync(CancellationToken.None));
        Assert.Null(Assert.Single(loaded.ToolCalls).Prompt);

        await Runs().UpsertAsync(loaded.WithToolCall(new AgentToolCall("CustomizeResumeTool", "{}", "1 change", true, DueAt, 5, "resume-changes@1")), CancellationToken.None);

        Assert.Equal([null, "resume-changes@1"], Assert.Single(await Runs().ListAsync(CancellationToken.None)).ToolCalls.Select(call => call.Prompt));
    }

    // An application as a build from before Phase 5 reads it.
    private sealed record EarlierApplication(
        Guid Id, Guid JobId, ApplicationStatus Status, Guid? ResumeVersionId, Guid? CoverLetterDraftId, string? Notes,
        DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<ApplicationTransition> History,
        DateTimeOffset? FollowUpDueAt = null, string? FollowUpNote = null);

    private sealed record EarlierEnvelope(int SchemaVersion, DateTimeOffset LastUpdated, List<EarlierApplication> Data);

    private static readonly JsonSerializerOptions EarlierOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
}
