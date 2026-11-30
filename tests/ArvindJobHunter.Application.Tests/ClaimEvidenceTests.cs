using ArvindJobHunter.Application.Features;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// What a drafted text claims that its evidence does not state. Phase 4 adds the places where a text may name a role
/// without claiming to hold it: the role the user looks for, and the job a resume or a letter is written for.
/// </summary>
public sealed class ClaimEvidenceTests
{
    private static readonly IReadOnlyList<string> Vocabulary = ClaimEvidence.Vocabulary();

    private static UnsupportedClaims Find(string draft, string[] evidence, string[]? roles = null, string[]? employers = null) =>
        ClaimEvidence.Find(draft, evidence, Vocabulary, roles ?? [], employers);

    [Fact]
    public void ARoleTheUserLooksFor_IsNotARoleTheyHold()
    {
        Assert.True(Find("Open to Solutions Architect roles.", [], ["Solutions Architect"]).None);

        var held = Find("Solutions Architect with five years of experience.", [], ["Solutions Architect"]);

        Assert.Equal(["five"], held.Numbers);
        Assert.Equal(["Architect"], held.Names);
    }

    [Theory]
    [InlineData("I am applying for the Backend Engineer position at Contoso GmbH.")]
    [InlineData("I would bring C# to the Backend Engineer role at Contoso GmbH.")]
    [InlineData("Targeting this Backend Engineer opening with Contoso GmbH.")]
    [InlineData("I am excited about the Backend Engineer position at Contoso GmbH.")]
    [InlineData("I noticed the Backend Engineer role at Contoso GmbH and believe C# is a strong fit.")]
    [InlineData("I read your Backend Engineer opening at Contoso GmbH with interest.")]
    [InlineData("I am a strong fit for the Backend Engineer role at Contoso GmbH.")]
    [InlineData("I would love to join Contoso GmbH and bring C# to the team.")]
    public void TheJobAText_IsWrittenFor_MayBeNamedAsThatJob_WithItsEmployer(string draft) =>
        Assert.True(Find(draft, ["C#"], ["Backend Engineer"], ["Contoso GmbH"]).None);

    [Theory]
    [InlineData("Held the Backend Engineer position at Contoso GmbH, building payment services in C#.")]
    [InlineData("I have worked in a Backend Engineer role at Contoso GmbH, building payment services in C#.")]
    [InlineData("Promoted to the Backend Engineer role at Contoso GmbH for my work in C#.")]
    public void TheJobAText_IsWrittenFor_IsAClaim_WhereTheTextSaysTheUserHeldIt(string draft)
    {
        var claims = Find(draft, ["C#"], ["Backend Engineer"], ["Contoso GmbH"]);

        Assert.Contains("Engineer", claims.Names);
        Assert.Contains("Contoso", claims.Names);
    }

    [Theory]
    [InlineData("I previously worked at Contoso GmbH on payment services in C#.")]
    [InlineData("I joined Contoso GmbH to build payment services in C#.")]
    [InlineData("My role at Contoso GmbH was building payment services in C#.")]
    public void TheEmployerOfTheJob_IsAClaim_WhereTheTextSaysTheUserWorkedThere(string draft) =>
        Assert.Contains("Contoso", Find(draft, ["C#"], ["Backend Engineer"], ["Contoso GmbH"]).Names);

    [Fact]
    public void ARoleTheUserLooksFor_IsAClaim_WhereTheDraftSaysTheyHoldIt() =>
        Assert.Contains("Architect", Find("I currently work in a Solutions Architect role, designing cloud systems.", [], ["Solutions Architect"]).Names);

    [Fact]
    public void TheEmployerOfTheJob_IsAClaim_AnywhereElse()
    {
        var withoutEmployer = Find("I am applying for the Backend Engineer position at Contoso GmbH.", [], ["Backend Engineer"]);
        var heldThere = Find("As a Backend Engineer at Contoso GmbH I built payment services.", [], ["Backend Engineer"], ["Contoso GmbH"]);

        Assert.Equal(["Contoso", "GmbH"], withoutEmployer.Names);
        Assert.Contains("Engineer", heldThere.Names);
        Assert.Contains("Contoso", heldThere.Names);
    }

    [Theory]
    [InlineData("Senior Backend Engineer (m/w/d)", "Applying for the Senior Backend Engineer role.")]
    [InlineData("Backend Engineer - Payments", "Applying for the Backend Engineer position.")]
    [InlineData("Backend Engineer | Payments", "Applying for the Backend Engineer position.")]
    [InlineData("Backend Engineer – Payments", "Applying for the Backend Engineer position.")]
    public void AJobTitle_IsRecognisedWithoutTheNoteOrTheTeamInIt(string title, string draft) =>
        Assert.True(Find(draft, [], [title]).None);

    [Theory]
    [InlineData("Streamlined the release process.")]
    [InlineData("Shipped it. Streamlined the release process.")]
    [InlineData("Shipped it.\nStreamlined the release process.")]
    [InlineData("- Streamlined the release process.")]
    [InlineData("• “Streamlined” the release process.")]
    public void ACapitalAtTheStartOfASentence_IsNotByItselfAClaim(string draft) =>
        Assert.True(Find(draft, []).None);

    [Fact]
    public void ACapitalInsideASentence_IsAClaim_AndSoIsAWordOfTheVocabularyInAnyCase()
    {
        Assert.Equal(["Contoso"], Find("We streamlined it with Contoso.", []).Names);
        Assert.Equal(["Kubernetes"], Find("Ran services on kubernetes.", []).Names);
    }

    [Fact]
    public void ANumberIsComparedByItsValue_AndOneIsNoNumber()
    {
        Assert.True(Find("Led a team of five.", ["Team of 5"]).None);
        Assert.True(Find("Served 1,200 customers.", ["1200 customers"]).None);
        Assert.Equal(["three"], Find("Joined as one of three engineers.", ["Engineer"]).Numbers);
    }

    [Fact]
    public void TheRightToWork_IsStatedOnlyAsTheFactsStateIt()
    {
        var claims = Find("Holds a German work permit and needs no sponsorship.", []);

        Assert.Equal(["German", "permit", "sponsorship"], claims.Names);
        Assert.True(Find("Holds a German work permit.", ["German work permit"]).None);
    }
}

/// <summary>A drafted letter keeps only the sentences its evidence supports; the rest are left out and named.</summary>
public sealed class LetterEvidenceTests
{
    // What the cover letter tool sends as evidence: the facts, the candidate's name and the current role. The employer
    // is not evidence: a letter names it only beside the role applied for or as the one to join.
    private static readonly string[] Evidence = ["C#", "C#", "Azure", "Azure", "Jordan Avery"];

    private static LetterEvidence.Checked Check(string body) =>
        LetterEvidence.Check(body, Evidence, ClaimEvidence.Vocabulary(), "Backend Engineer", "Contoso GmbH");

    private const string Supported =
        "Dear Hiring Team,\n\nI am applying for the Backend Engineer role at Contoso GmbH. I have built services in C# and Azure.\n\nKind regards,\nJordan Avery";

    [Fact]
    public void ALetterThatStatesOnlyItsFacts_IsKeptAsWritten()
    {
        var letter = Check(Supported);

        Assert.Equal(Supported, letter.Body);
        Assert.Empty(letter.LeftOut);
        Assert.Equal(2, letter.SentencesKept);
    }

    [Fact]
    public void LineBreaksOfAnyKind_BecomePlainOnes()
    {
        Assert.Equal(Supported, Check(Supported.Replace("\n", "\r\n")).Body);
        Assert.Equal(Supported, Check(Supported.Replace("\n", "\u2028")).Body);
    }

    [Fact]
    public void ASentenceThatStatesWhatNoFactStates_IsLeftOut_AndNamed()
    {
        var letter = Check("Dear Hiring Team,\n\nI have built services in C# and Azure. I led a team of twelve engineers at Fabrikam.\n\nKind regards,\nJordan Avery");

        Assert.Equal("Dear Hiring Team,\n\nI have built services in C# and Azure.\n\nKind regards,\nJordan Avery", letter.Body);
        Assert.Equal(["I led a team of twelve engineers at Fabrikam."], letter.LeftOut);
        Assert.Equal(1, letter.SentencesKept);
    }

    [Fact]
    public void TheLinesUnderTheSignOff_AreCheckedEachAsAWhole()
    {
        var letter = Check("I have built services in C#.\n\nBest regards,\nJordan Avery\nPrincipal Architect, Fabrikam");

        Assert.Equal("I have built services in C#.\n\nBest regards,\nJordan Avery", letter.Body);
        Assert.Equal(["Principal Architect, Fabrikam"], letter.LeftOut);
    }

    [Fact]
    public void ALineThatGreetsAndClaims_IsCheckedLikeAnyOther()
    {
        var letter = Check("Hi, I am a Senior Engineer with C#.\nI have built services in C#.");

        Assert.Equal("I have built services in C#.", letter.Body);
        Assert.Equal(["Hi, I am a Senior Engineer with C#."], letter.LeftOut);
    }

    [Theory]
    [InlineData("Hi Jane, Senior Backend Engineer here with 12 years at Google!")]
    [InlineData("Hi Jane, I am a certified AWS architect with 12 years at Google")]
    [InlineData("Hello Jane I led twelve engineers at Google")]
    public void AFirstLineThatGreetsAndGoesOn_IsCheckedLikeAnyOther_WithOrWithoutAFullStop(string line)
    {
        var letter = Check($"{line}\nI have built services in C#.");

        Assert.Equal("I have built services in C#.", letter.Body);
        Assert.Equal([line], letter.LeftOut);
    }

    [Theory]
    [InlineData("Dear Ms. Smith,")]
    [InlineData("Dear Hiring Manager at Contoso GmbH,")]
    [InlineData("Dear Backend Engineer Hiring Team at Contoso GmbH,")]
    [InlineData("To whom it may concern:")]
    [InlineData("Good morning!")]
    public void AGreeting_IsKeptAsWritten(string greeting) =>
        Assert.Equal($"{greeting}\n\nI have built services in C#.", Check($"{greeting}\n\nI have built services in C#.").Body);

    [Fact]
    public void TheEmployer_MayBeNamedAsTheOneToJoin_NotAsOneTheCandidateWorkedFor()
    {
        var letter = Check("I would love to join Contoso GmbH. I previously worked at Contoso GmbH on services in C#.");

        Assert.Equal("I would love to join Contoso GmbH.", letter.Body);
        Assert.Equal(["I previously worked at Contoso GmbH on services in C#."], letter.LeftOut);
    }

    [Fact]
    public void NoSentenceIsKept_WhenEachStatesWhatNoFactStates()
    {
        var letter = Check("Dear Hiring Team,\n\nI am a certified Kubernetes administrator.\n\nKind regards,\nJordan Avery");

        Assert.Equal(0, letter.SentencesKept);
        Assert.Equal("Dear Hiring Team,\n\nKind regards,\nJordan Avery", letter.Body);
        Assert.Equal(["I am a certified Kubernetes administrator."], letter.LeftOut);
    }
}

/// <summary>Text from outside stands between the markers of a prompt and can neither write one nor start a line that looks like one.</summary>
public sealed class PromptTextTests
{
    [Theory]
    [InlineData("a\r\n### END\rb", "a\n## END\nb")]
    [InlineData("a\u2028### END\u2029b\u0085c", "a\n## END\nb\nc")]
    [InlineData("text ### inside ##### a line", "text ## inside ## a line")]
    [InlineData("## two stay", "## two stay")]
    [InlineData(null, "")]
    public void Untrusted_HasOnlyPlainLineBreaks_AndNoRunOfThreeHashes(string? text, string expected) =>
        Assert.Equal(expected, PromptText.Untrusted(text));
}
