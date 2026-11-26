using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// The evidence of a resume change is checked against the facts as they are now, each time the change moves towards
/// the resume. These tests cover the rule itself; the gates that apply it are tested where they stand.
/// </summary>
public sealed class ResumeEvidenceCheckTests
{
    private const string Advice =
        " Verify the fact again on the Profile page, or choose “Prepare application” again so that the changes rest on what is verified now.";

    private static CandidateFact Verified(string name, string factType = "SKILL") =>
        CandidateFact.Create(factType, name, name, "test").SetVerification(true, LocalUser.Id);

    private static ResumeChange Change(params string[] evidence) => new("SUMMARY", "old", "new", evidence);

    [Fact]
    public void Changes_MayGoAhead_WhileEverythingTheyNameIsAVerifiedFact()
    {
        var facts = new[] { Verified("C#"), Verified(" Azure "), Verified("BSc Computer Science", "EDUCATION") };

        Assert.Null(ResumeEvidenceCheck.Problem([Change("CandidateFact:C#", "CandidateFact:Azure"), Change("CandidateFact:BSc Computer Science")], facts));
        // A reference is the same fact whatever its case and the space around it.
        Assert.Null(ResumeEvidenceCheck.Problem([Change(" candidatefact: c# ")], facts));
        Assert.Null(ResumeEvidenceCheck.Problem([], facts));
    }

    [Fact]
    public void AChange_IsHeldBack_WhenAnyFactItNamesIsNotVerifiedNow()
    {
        // C# and Kubernetes were both verified when the change was proposed. Kubernetes was withdrawn since.
        var problem = ResumeEvidenceCheck.Problem([Change("CandidateFact:C#", "CandidateFact:Kubernetes")], [Verified("C#")]);

        Assert.Equal("These resume changes cannot go ahead: the evidence “Kubernetes” is not a verified fact now." + Advice, problem);
    }

    [Fact]
    public void AFactThatIsStoredButNotVerified_IsNotEvidence()
    {
        var unverified = CandidateFact.Create("SKILL", "Kubernetes", "Kubernetes", "test");
        var withdrawn = Verified("Docker").SetVerification(false, LocalUser.Id);
        var trusted = new[] { unverified, withdrawn, Verified("C#") }.Where(f => f.IsTrusted()).ToList();

        var problem = ResumeEvidenceCheck.Problem([Change("CandidateFact:Kubernetes"), Change("CandidateFact:Docker"), Change("CandidateFact:C#")], trusted);

        Assert.Equal("These resume changes cannot go ahead: the evidence “Kubernetes”, “Docker” is not a verified fact now." + Advice, problem);
    }

    [Fact]
    public void EvidenceThatNamesNoFact_AsEarlierVersionsStoredIt_DoesNotCount_AndNeitherDoesAChangeWithoutAny()
    {
        var facts = new[] { Verified("Kubernetes") };

        var problem = ResumeEvidenceCheck.Problem([Change("Job asks for Kubernetes"), Change(), Change("", "  ")], facts);

        Assert.Equal(
            "These resume changes cannot go ahead: the evidence “Job asks for Kubernetes” is not a verified fact now, and 2 change(s) name no evidence." + Advice,
            problem);
    }

    [Fact]
    public void ALongListOfNames_IsShortened_AndEachNameOnce()
    {
        var changes = Enumerable.Range(1, 8).Select(n => Change($"CandidateFact:Skill {n}", "CandidateFact:skill 1")).ToList();
        var longName = new string('x', 200);

        var problem = ResumeEvidenceCheck.Problem(changes, [])!;
        var shortened = ResumeEvidenceCheck.Problem([Change($"CandidateFact:{longName}")], [])!;

        Assert.Contains("the evidence “Skill 1”, “Skill 2”, “Skill 3”, “Skill 4”, “Skill 5” and 3 more is not a verified fact now", problem);
        Assert.Contains($"“{new string('x', 80)}…”", shortened);
        Assert.DoesNotContain(longName, shortened);
    }
}
