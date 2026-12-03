using ArvindJobHunter.Agents.Tools;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Agents.Tests;

public sealed class ToolRobustnessTests
{
    private sealed class StubLlm(string content) : ILlmProvider
    {
        public string Name => "Stub";
        public bool IsConfigured => true;
        public int Calls { get; private set; }

        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new LlmResponse(content, Name, "stub"));
        }
    }

    private sealed class ThrowingLlm(Exception error) : ILlmProvider
    {
        public string Name => "Throwing";
        public bool IsConfigured => true;
        public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken) => Task.FromException<LlmResponse>(error);
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));
    }

    private static ToolContext Context(ILlmProvider llm) =>
        new(LocalUser.Id, ExecutionMode.DEMO, llm, AgentRun.Start("Test", "Test", null, ExecutionMode.DEMO, LocalUser.Id, llm.Name));

    private static Job AnalyzedJob() => Job.Create("Engineer", "Contoso", "", "MANUAL", null, "C# role")
        .WithAnalysis(new JobAnalysis(["C#"], [], "Senior", "s", [], DateTimeOffset.UtcNow));

    // Replaces MatchJobTool_AcceptsDecimalAndStringScores. The tool read a score out of a model's answer, in whatever
    // form the model wrote it. It asks no model now, so there is no answer to read: a model that would give another
    // score and other skills stands by here, and it is not asked.
    [Fact]
    public async Task MatchJobTool_AsksNoModel_AndGivesTheScoreOfTheRules()
    {
        var job = AnalyzedJob();
        var facts = new[] { CandidateFact.Create("SKILL", "C#", "C#", "test").SetVerification(true) };
        var llm = new StubLlm("""{"score": 12, "matchedSkills": ["Kubernetes"], "missingSkills": ["C#"], "reason": "what a model might say"}""");

        var result = await new MatchJobTool().ExecuteAsync(new MatchJobInput(job, job.Analysis!, facts), Context(llm), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(0, llm.Calls);
        // The one required skill is verified, and nothing else about this job can be evaluated.
        Assert.Equal(100, result.Value!.Score);
        Assert.Equal(["C#"], result.Value.MatchedSkills);
        Assert.Empty(result.Value.MissingSkills);
        Assert.Equal(JobFitScoring.RulesVersion, result.Value.Fit!.RulesVersion);
        Assert.Equal(JobFitScoring.RequiredSkillsWeight, result.Value.Fit.EvaluatedWeight);
    }

    [Fact]
    public async Task MatchJobTool_Succeeds_WhenTheModelCannotBeReached()
    {
        var job = AnalyzedJob();

        var result = await new MatchJobTool().ExecuteAsync(new MatchJobInput(job, job.Analysis!, []), Context(new ThrowingLlm(new HttpRequestException("down"))), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.Value!.Score);
        Assert.Equal(["C#"], result.Value.MissingSkills);
    }

    [Fact]
    public async Task MatchJobTool_CountsOnlySkillsThatAreTrusted_WhoeverPassesTheFactsIn()
    {
        var job = AnalyzedJob();
        var source = new FactProvenance("cv.docx", new string('a', 64), "Skills", 3, "C#", FactProvenance.Heuristic, null, null, DateTimeOffset.UtcNow);
        // Read from a document and not verified; read from a document and marked verified by nobody; an experience, not a skill.
        var facts = new[]
        {
            CandidateFact.CreateImported("SKILL", "C#", "C#", CandidateFact.ResumeSource, source),
            CandidateFact.CreateImported("SKILL", "C#", "C#", CandidateFact.ResumeSource, source).SetVerification(true),
            CandidateFact.Create("EXPERIENCE", "C#", "Five years of C#", "test").SetVerification(true)
        };

        var result = await new MatchJobTool().ExecuteAsync(new MatchJobInput(job, job.Analysis!, facts), Context(new StubLlm("{}")), CancellationToken.None);

        Assert.Equal(0, result.Value!.Score);
        Assert.Empty(result.Value.MatchedSkills);
        Assert.Equal(["C#"], result.Value.MissingSkills);
    }

    [Fact]
    public async Task GenerateCoverLetterTool_FailsCleanly_WhenTheLlmOmitsTheBody()
    {
        var job = AnalyzedJob().WithMatch(new JobMatch(80, ["C#"], [], "r", DateTimeOffset.UtcNow), 60);
        var facts = new[] { CandidateFact.Create("SKILL", "C#", "C#", "test").SetVerification(true) };

        var result = await new GenerateCoverLetterTool().ExecuteAsync(new GenerateEmailInput(job, job.Match!, "Jordan Avery", "COVER_LETTER", null, facts),
            Context(new StubLlm("""{"subject": "Hello"}""")), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("subject and a body", result.Error);
    }

    [Fact]
    public async Task ToolInvoker_RecordsAndLogsFailures_WithTheException()
    {
        var logger = new CapturingLogger();
        var failure = new HttpRequestException("LLM returned 401 Unauthorized: Incorrect API key provided");
        var context = Context(new ThrowingLlm(failure));

        var (result, run) = await ToolInvoker.InvokeAsync(new AnalyzeJobTool(), new AnalyzeJobInput(AnalyzedJob()), context, CancellationToken.None, logger);

        Assert.False(result.Succeeded);
        var call = Assert.Single(run.ToolCalls);
        Assert.False(call.Succeeded);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("Tool AnalyzeJobTool failed", entry.Message);
        Assert.Same(failure, entry.Exception);
    }

    [Fact]
    public async Task ToolInvoker_TreatsTimeouts_AsToolFailures()
    {
        var context = Context(new ThrowingLlm(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.")));

        var (result, run) = await ToolInvoker.InvokeAsync(new AnalyzeJobTool(), new AnalyzeJobInput(AnalyzedJob()), context, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("Timeout", result.Error);
        Assert.Single(run.ToolCalls);
    }

    [Fact]
    public async Task TheToolCall_RecordsThePromptAndVersionItAskedWith_AlsoWhenTheAnswerCouldNotBeUsed()
    {
        var (answered, run) = await ToolInvoker.InvokeAsync(new AnalyzeJobTool(), new AnalyzeJobInput(AnalyzedJob()),
            Context(new StubLlm("""{"requiredSkills":["C#"],"summary":"A C# role."}""")), CancellationToken.None);
        var (unusable, failedRun) = await ToolInvoker.InvokeAsync(new AnalyzeJobTool(), new AnalyzeJobInput(AnalyzedJob()),
            Context(new StubLlm("""{"summary":"A C# role."}""")), CancellationToken.None);
        var (unasked, matchRun) = await ToolInvoker.InvokeAsync(new MatchJobTool(), new MatchJobInput(AnalyzedJob(), AnalyzedJob().Analysis!, []),
            Context(new StubLlm("{}")), CancellationToken.None);

        Assert.True(answered.Succeeded);
        Assert.Equal("job-analysis@1", Assert.Single(run.ToolCalls).Prompt);
        // Nothing is filled in for the skills the answer left out: the analysis fails, and says why.
        Assert.Equal("The AI provider's answer could not be used: it has no requiredSkills.", unusable.Error);
        Assert.Equal("job-analysis@1", Assert.Single(failedRun.ToolCalls).Prompt);
        Assert.True(unasked.Succeeded);
        Assert.Null(Assert.Single(matchRun.ToolCalls).Prompt);
    }
}
