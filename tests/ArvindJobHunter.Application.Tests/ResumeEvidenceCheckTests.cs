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

    private const string OverstatedAdvice =
        " Reject that change, or add and verify the fact that states it on the Profile page and choose “Prepare application” again.";

    private static ResumeChange Rewrite(string oldText, string newText, string section = "SUMMARY") => new(section, oldText, newText, ["CandidateFact:C#"]);

    [Fact]
    public void AChange_MayStateOnlyWhatTheFactsItNamesAndTheTextItReplacesState()
    {
        // Azure is verified, but the change does not name it as evidence.
        var facts = new[] { Verified("C#"), Verified("Azure") };

        Assert.Null(ResumeEvidenceCheck.Problem([Rewrite("Led a team of 12 at Contoso.", "Led a team of 12 at Contoso building C# services.")], facts));
        var problem = ResumeEvidenceCheck.Problem([Rewrite("Led a team at Contoso.", "Led a team of twelve at Contoso on Azure and Kubernetes.")], facts);

        Assert.Equal("These resume changes cannot go ahead: the change to “SUMMARY” states “twelve”, “Azure”, “Kubernetes”, which neither the facts it names nor the text it replaces state." + OverstatedAdvice, problem);
    }

    [Fact]
    public void AChange_MayNameTheJobItIsWrittenFor_AsThatJob_ButNotAsAJobHeld()
    {
        var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "We need C#.");
        const string old = "Engineer building payment services.";
        var targeting = Rewrite(old, "Engineer building payment services, targeting the Backend Engineer position at Contoso GmbH.");

        Assert.Null(ResumeEvidenceCheck.Problem([targeting], [Verified("C#")], job));
        // Without the job, its title and employer are names like any other.
        Assert.NotNull(ResumeEvidenceCheck.Problem([targeting], [Verified("C#")]));
        Assert.Contains("states “Backend”, “Contoso”, “GmbH”",
            ResumeEvidenceCheck.Problem([Rewrite(old, "Engineer building payment services as Backend Engineer at Contoso GmbH.")], [Verified("C#")], job));
    }

    [Fact]
    public void AChange_ThatSaysTheUserHeldTheJob_IsRefused_HoweverItNamesIt()
    {
        var job = Job.Create("Backend Engineer", "Contoso GmbH", "Berlin, Germany", "MANUAL", null, "We need C#.");
        var held = Rewrite("Software developer building payment services in C#.", "Held the Backend Engineer position at Contoso GmbH, building payment services in C#.")
            with { StartsSentence = true };

        Assert.Contains("states “Backend”, “Engineer”, “Contoso”, “GmbH”", ResumeEvidenceCheck.Problem([held], [Verified("C#")], job));
    }

    [Fact]
    public void ACapitalAtTheStartOfAChange_SaysNothingByItself_OnlyWhereTheTextItReplacesBeginsASentence()
    {
        var facts = new[] { Verified("C#") };
        var employer = Rewrite("Fabrikam", "Microsoft", "EXPERIENCE");
        var bullet = Rewrite("Developed services.", "Streamlined C# services.");

        Assert.Contains("states “Microsoft”", ResumeEvidenceCheck.Problem([employer with { StartsSentence = false }], facts));
        Assert.Null(ResumeEvidenceCheck.Problem([bullet with { StartsSentence = true }], facts));
        // A change stored before this was recorded is read as standing inside a sentence.
        Assert.Contains("states “Microsoft”", ResumeEvidenceCheck.Problem([employer], facts));
        Assert.Contains("states “Streamlined”", ResumeEvidenceCheck.Problem([bullet], facts));
    }

    [Fact]
    public void WhatAChangeStates_IsComparedWithItsFacts_OnlyOnceTheyAreAllVerified()
    {
        var problem = ResumeEvidenceCheck.Problem([new ResumeChange("SUMMARY", "old", "Twelve years of Kubernetes.", ["CandidateFact:Kubernetes"])], [Verified("C#")]);

        Assert.Equal("These resume changes cannot go ahead: the evidence “Kubernetes” is not a verified fact now." + Advice, problem);
    }

    [Fact]
    public void ManyOverstatedChanges_AreShortened()
    {
        var changes = Enumerable.Range(1, 7).Select(n => Rewrite("old", $"Led {n + 10} people.", $"S{n}")).ToList();

        var problem = ResumeEvidenceCheck.Problem(changes, [Verified("C#")])!;

        Assert.Contains("the change to “S5” states “15”", problem);
        Assert.DoesNotContain("“S6”", problem);
        Assert.EndsWith(", and 2 more change(s) state what their facts do not. " +
                        "Reject those changes, or add and verify the facts that state them on the Profile page and choose “Prepare application” again.", problem);
    }
}
