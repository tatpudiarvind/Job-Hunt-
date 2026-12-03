using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>Phase 2, step 2.5: what a source answered is kept for a short while, for the same search only.</summary>
public sealed class JobSourceMemoryTests
{
    private static readonly DateTimeOffset Morning = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset now = start;
        public void Advance(TimeSpan by) => now += by;
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static JobDiscoveryRequest Request(string role = "Backend Engineer", int maxResults = 20, params string[] skills) =>
        new(null, skills, [], [role], ["Germany"], [], null, SponsorshipFilterMode.RELAXED, maxResults, [], 60);

    private static readonly JobSourceResult Answer = JobSourceResult.Complete([new DiscoveredJobPosting("1", "Backend Engineer", "Contoso", "Berlin", "Fake", "https://example.com/1", "C#", [])]);

    [Fact]
    public void AnAnswer_IsKeptForTenMinutes_AndNotAMomentLonger()
    {
        var clock = new ManualClock(Morning);
        var memory = new JobSourceMemory(clock);
        var key = JobSourceMemory.KeyFor("Fake", Request());

        Assert.Null(memory.Find(key));
        memory.Remember(key, Answer, Morning);
        clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));

        var found = memory.Find(key);
        Assert.Same(Answer, found!.Value.Result);
        Assert.Equal(Morning, found.Value.ReadAt);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(memory.Find(key));
        Assert.Equal(TimeSpan.FromMinutes(10), JobSourceMemory.Lifetime);
    }

    [Fact]
    public void TheNameAnAnswerIsKeptUnder_IsTheSourceAndEverythingTheSearchAskedFor()
    {
        var key = JobSourceMemory.KeyFor("Fake", Request(skills: ["C#", "Azure"]));

        Assert.Equal(key, JobSourceMemory.KeyFor("Fake", Request(skills: ["C#", "Azure"])));
        Assert.NotEqual(key, JobSourceMemory.KeyFor("Other", Request(skills: ["C#", "Azure"])));
        Assert.NotEqual(key, JobSourceMemory.KeyFor("Fake", Request(skills: ["C#"])));
        Assert.NotEqual(key, JobSourceMemory.KeyFor("Fake", Request("Data Engineer", skills: ["C#", "Azure"])));
        Assert.NotEqual(key, JobSourceMemory.KeyFor("Fake", Request(maxResults: 5, skills: ["C#", "Azure"])));
        // The name holds nothing of the search that could be read back: no role and no skill.
        Assert.DoesNotContain("Backend", key);
        Assert.DoesNotContain("Azure", key);
    }

    [Fact]
    public void AnAnswerInPart_IsKept_AndASourceThatFailedOrWasNotAskedIsNot()
    {
        var memory = new JobSourceMemory(new ManualClock(Morning));
        var part = new JobSourceResult([], [new JobSourceProblem("Board a", "was not found (404)")], 2, 1, 0);
        var failed = new JobSourceResult([], [new JobSourceProblem("Board a", "was not found (404)")], 1, 0, 0);
        var notAsked = new JobSourceResult([], [], 0, 0, 0);

        memory.Remember("part", part, Morning);
        memory.Remember("failed", failed, Morning);
        memory.Remember("not asked", notAsked, Morning);

        Assert.Same(part, memory.Find("part")!.Value.Result);
        Assert.Null(memory.Find("failed"));
        Assert.Null(memory.Find("not asked"));
    }

    [Fact]
    public void OnlySoManyAnswersAreKept_AndTheOldestGoesFirst()
    {
        var clock = new ManualClock(Morning);
        var memory = new JobSourceMemory(clock);
        for (var number = 0; number <= JobSourceMemory.MaxEntries; number++)
        {
            memory.Remember($"search {number}", Answer, clock.GetUtcNow());
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Null(memory.Find("search 0"));
        Assert.NotNull(memory.Find("search 1"));
        Assert.NotNull(memory.Find($"search {JobSourceMemory.MaxEntries}"));
    }

    [Fact]
    public void ANewerAnswerToTheSameSearch_TakesThePlaceOfTheOlder()
    {
        var clock = new ManualClock(Morning);
        var memory = new JobSourceMemory(clock);
        var newer = JobSourceResult.Complete([]);

        memory.Remember("search", Answer, Morning);
        clock.Advance(TimeSpan.FromMinutes(4));
        memory.Remember("search", newer, clock.GetUtcNow());

        Assert.Same(newer, memory.Find("search")!.Value.Result);
        Assert.Equal(Morning.AddMinutes(4), memory.Find("search")!.Value.ReadAt);
    }
}