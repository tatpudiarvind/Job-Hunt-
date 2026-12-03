using System.Text.Json;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>From which score a job counts as qualified, and what the score must rest on for that.</summary>
public sealed class JobQualificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static Job Analysed() => Job.Create("Engineer", "Contoso", "Berlin", "MANUAL", null, "C# role")
        .WithAnalysis(new JobAnalysis(["C#"], [], "Senior", "s", [], Now));

    private static JobFitBreakdown Breakdown(int? requiredPoints) => new(1,
        [
            new JobFitComponent(JobFitComponents.RequiredSkills, "Required skills", 45, requiredPoints, "d", [], []),
            new JobFitComponent(JobFitComponents.Role, "Role", 15, 15, "d", [], [])
        ],
        requiredPoints is null ? 15 : 60, []);

    [Theory]
    [InlineData(60, 60, JobStatus.QUALIFIED)]
    [InlineData(61, 60, JobStatus.QUALIFIED)]
    [InlineData(59, 60, JobStatus.ANALYZED)]
    [InlineData(0, 0, JobStatus.QUALIFIED)]
    public void AJobIsQualified_FromTheThresholdOn(int score, int threshold, JobStatus expected)
    {
        var job = Analysed().WithMatch(new JobMatch(score, [], [], "r", Now, Breakdown(requiredPoints: 20)), threshold);

        Assert.Equal(expected, job.Status);
        Assert.Equal(score, job.Match!.Score);
    }

    [Fact]
    public void AScoreThatDoesNotRestOnTheRequiredSkills_QualifiesNoJob_AndIsStoredAllTheSame()
    {
        // The title and the place fit, and the analysis names no required skill to compare the verified skills with.
        var match = new JobMatch(100, [], [], "r", Now, Breakdown(requiredPoints: null));

        var job = Analysed().WithMatch(match, 60);

        Assert.Equal(JobStatus.ANALYZED, job.Status);
        Assert.Same(match, job.Match);
    }

    [Fact]
    public void ARequiredPartThatEarnedNothing_WasEvaluated_AndOneThatIsLeftOutOrNotThereWasNot()
    {
        Assert.True(Breakdown(requiredPoints: 0).RestsOnRequiredSkills());
        Assert.False(Breakdown(requiredPoints: null).RestsOnRequiredSkills());
        Assert.False(new JobFitBreakdown(1, [], 0, []).RestsOnRequiredSkills());
        Assert.False(new JobFitBreakdown(1, null!, 0, []).RestsOnRequiredSkills());
    }

    [Fact]
    public void AMatchOfAnEarlierVersion_HasNoBreakdown_AndIsJudgedByItsScore()
    {
        // A match as it was stored while a model gave the score.
        var stored = JsonSerializer.Deserialize<JobMatch>(
            """{"score":80,"matchedSkills":["C#"],"missingSkills":[],"reason":"r","matchedAt":"2026-11-12T08:00:00+00:00"}""", Web)!;

        Assert.Null(stored.Fit);
        Assert.Equal(JobStatus.QUALIFIED, Analysed().WithMatch(stored, 60).Status);
        Assert.Equal(JobStatus.ANALYZED, Analysed().WithMatch(stored, 81).Status);
    }

    [Fact]
    public void TheBreakdown_IsStoredWithTheMatch_AndWhatIsWorkedOutFromItIsNot()
    {
        var match = new JobMatch(53, ["C#"], ["Kafka"], "r", Now, Breakdown(requiredPoints: 23));

        var json = JsonSerializer.Serialize(match, Web);
        var read = JsonSerializer.Deserialize<JobMatch>(json, Web)!;

        Assert.DoesNotContain("restsOnRequiredSkills", json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(json, JsonSerializer.Serialize(read, Web));
        Assert.Equal(23, read.Fit!.Components[0].Points);
        Assert.Equal(JobFitComponents.RequiredSkills, read.Fit.Components[0].Key);
        Assert.True(read.Fit.RestsOnRequiredSkills());
    }

    [Fact]
    public void AJobThatWasQualified_IsNotQualifiedAnyMore_WhenItIsAnalysedAgainAndScoresLess()
    {
        var qualified = Analysed().WithMatch(new JobMatch(80, [], [], "r", Now, Breakdown(requiredPoints: 36)), 60);
        Assert.Equal(JobStatus.QUALIFIED, qualified.Status);

        var again = qualified.WithAnalysis(qualified.Analysis!).WithMatch(new JobMatch(40, [], [], "r", Now, Breakdown(requiredPoints: 9)), 60);

        Assert.Equal(JobStatus.ANALYZED, again.Status);
        Assert.Equal(40, again.Match!.Score);
    }
}
