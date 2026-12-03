using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Domain.Tests;

/// <summary>An outline point stands only while every fact it cites is verified and still says what it said when the point was made.</summary>
public sealed class OutlinePointTests
{
    private static readonly CandidateFact Skill = CandidateFact.Create("SKILL", "C#", "C#", "typed in");
    private static readonly CandidateFact Experience = CandidateFact.Create("EXPERIENCE", "Backend Engineer at Contoso", "Built payment services in C#", "typed in");

    private static readonly IReadOnlyDictionary<Guid, string> Trusted = new Dictionary<Guid, string>
    {
        [Skill.Id] = OutlinePoint.VersionOf(Skill),
        [Experience.Id] = OutlinePoint.VersionOf(Experience),
    };

    [Fact]
    public void APointRestsOnItsFacts_OnlyAsTheyWereWhenItWasMade()
    {
        var point = new OutlinePoint("I built payment services in C#.", [Experience.Id, Skill.Id], OutlinePoint.Ai,
            [OutlinePoint.VersionOf(Experience), OutlinePoint.VersionOf(Skill)]);
        var reworded = Experience with { Value = "Built card payment services in C#" };

        Assert.True(point.RestsOn(Trusted));
        Assert.False(point.RestsOn(new Dictionary<Guid, string>(Trusted) { [Experience.Id] = OutlinePoint.VersionOf(reworded) }));
        Assert.False(point.RestsOn(new Dictionary<Guid, string> { [Experience.Id] = OutlinePoint.VersionOf(Experience) }));
        // The versions are those of the facts in their order.
        Assert.False((point with { FactVersions = [OutlinePoint.VersionOf(Skill), OutlinePoint.VersionOf(Experience)] }).RestsOn(Trusted));
    }

    [Fact]
    public void APointWithoutTheVersionsOfAllItsFacts_OrWithoutFacts_RestsOnNothing()
    {
        Assert.False(new OutlinePoint("C#", [Skill.Id], OutlinePoint.Rules).RestsOn(Trusted));
        Assert.False(new OutlinePoint("C#", [Skill.Id, Experience.Id], OutlinePoint.Rules, [OutlinePoint.VersionOf(Skill)]).RestsOn(Trusted));
        Assert.False(new OutlinePoint("C#", [], OutlinePoint.Rules, []).RestsOn(Trusted));
    }

    [Fact]
    public void TheVersionOfAFact_IsWhatItSays_NotWhetherItIsVerified()
    {
        Assert.Equal(OutlinePoint.VersionOf(Skill), OutlinePoint.VersionOf(Skill.SetVerification(true, Guid.NewGuid())));
        Assert.NotEqual(OutlinePoint.VersionOf(Skill), OutlinePoint.VersionOf(Skill with { Name = "C# 12" }));
        Assert.NotEqual(OutlinePoint.VersionOf(Skill), OutlinePoint.VersionOf(Skill with { FactType = "TOOL" }));
    }
}
