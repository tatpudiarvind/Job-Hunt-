using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// The keyword estimate: which terms of a posting a resume has, counted once each, with the variants a term is written
/// in, the facts that state a missing one, and checks of the structure. Postings and resumes are made in the tests.
/// </summary>
public sealed class AtsEstimatorTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);

    private static JobAnalysis Analysis(string[] required, string[]? preferred = null) => new(required, preferred ?? [], "Senior", "s", [], At);

    private static CandidateFact Verified(string name) => CandidateFact.Create("SKILL", name, name, "test").SetVerification(true, LocalUser.Id);

    private static readonly string[] Resume =
    [
        "Jordan Avery",
        "jordan@example.com | +49 151 2345 6789",
        "Summary",
        "Backend engineer building C# services.",
        "Experience",
        "Contoso GmbH, 03/2021 – 05/2024",
        "Built CI CD pipelines on Kubernetes (K8s).",
        "Skills",
        "C#, Terraform, Kubernetes",
        "Education",
        "BSc Computer Science, 09/2012 – 06/2016"
    ];

    private static AtsEstimate Estimate(JobAnalysis analysis, string[]? paragraphs = null, CandidateFact[]? facts = null, ResumeLayout? layout = null,
        string file = "master.docx", CountryProfile? country = null) =>
        AtsEstimator.Estimate(new AtsEstimator.Input(AtsKeywordMap.From(analysis), (paragraphs ?? Resume).Select(text => (text, (string?)null)).ToList(),
            facts ?? [], country ?? CountryProfiles.Default, layout ?? new ResumeLayout(0, 0, 0, ""), file), AtsEstimate.Master, null, At);

    private static AtsTerm Term(AtsEstimate estimate, string name) => Assert.Single(estimate.Terms, t => t.Term == name);

    [Fact]
    public void RequiredAndPreferredTerms_AreCountedApart_AndWeighted75To25()
    {
        var estimate = Estimate(Analysis(["C#", "Kubernetes", "CI/CD"], ["Terraform", "GraphQL"]));

        Assert.Equal((3, 3, 100), (estimate.Required.Found, estimate.Required.Total, estimate.Required.Percent));
        Assert.Equal((1, 2, 50), (estimate.Preferred.Found, estimate.Preferred.Total, estimate.Preferred.Percent));
        // 75 × 3/3 + 25 × 1/2 = 87.5
        Assert.Equal(88, estimate.Score);
        Assert.Equal((AtsEstimator.RulesVersion, AtsEstimate.Master), (estimate.RulesVersion, estimate.Source));
        Assert.Contains("estimate", estimate.Disclaimer);
        Assert.Contains("not how any employer's system reads or ranks resumes", estimate.Disclaimer);
    }

    [Fact]
    public void ATerm_IsFoundInTheFormsItIsWrittenIn_AndWhereItStands()
    {
        var estimate = Estimate(Analysis(["C#", "Kubernetes", "CI/CD"]));

        var kubernetes = Term(estimate, "Kubernetes");
        Assert.Equal((3, false), (kubernetes.Occurrences, kubernetes.Repeated));
        Assert.Equal(["Kubernetes", "K8s"], kubernetes.FoundAs);
        Assert.Equal(["Experience", "Skills"], kubernetes.Sections);
        var cicd = Term(estimate, "CI/CD");
        Assert.Equal(["CI CD"], cicd.FoundAs);
        Assert.Equal(["Summary", "Skills"], Term(estimate, "C#").Sections);
        Assert.All(estimate.Terms, term => Assert.Null(term.Advice));
    }

    [Fact]
    public void AMissingTerm_IsNamedAsStatedByAVerifiedFact_OrAsNotToBeAddedUnlessTrue()
    {
        var estimate = Estimate(Analysis(["GraphQL", "Rust"]), facts: [Verified("GraphQL")]);

        var graphQl = Term(estimate, "GraphQL");
        Assert.False(graphQl.Found);
        Assert.Equal(["GraphQL"], graphQl.Evidence);
        Assert.Equal("Not in this resume, though your verified fact “GraphQL” states it. If it matters for this job, say so in your own words.", graphQl.Advice);
        Assert.Equal("Do not add unless true: no verified fact states it.", Term(estimate, "Rust").Advice);
        Assert.Equal(0, estimate.Score);
    }

    [Fact]
    public void ATermThatIsAlsoAWord_CountsOnlyAsWritten()
    {
        var estimate = Estimate(Analysis(["REST", "Go"]), ["I took a rest between projects.", "We go live weekly.", "Built REST APIs in Go."]);

        Assert.Equal(1, Term(estimate, "REST").Occurrences);
        Assert.Equal(1, Term(estimate, "Golang").Occurrences);
        Assert.Equal(["Go"], Term(estimate, "Golang").FoundAs);
    }

    [Fact]
    public void ALongerForm_IsNotCountedAgain_AsTheShorterFormInsideIt()
    {
        var azure = Term(Estimate(Analysis(["Azure"]), ["Microsoft Azure and Azure DevOps."]), "Azure");

        Assert.Equal(2, azure.Occurrences);
        Assert.Equal(["Microsoft Azure", "Azure"], azure.FoundAs);
    }

    [Fact]
    public void ARepeatedTerm_CountsOnce_AndIsFlagged()
    {
        var once = Estimate(Analysis(["C#", "Azure"]), ["C# and Azure."]);
        var often = Estimate(Analysis(["C#", "Azure"]), ["C# and Azure.", "C#", "C#", "C#", "C#", "C# again."]);

        Assert.Equal(once.Score, often.Score);
        Assert.Equal((6, true), (Term(often, "C#").Occurrences, Term(often, "C#").Repeated));
        var check = Assert.Single(often.Checks, c => c.Key == "repetition");
        Assert.Equal((AtsCheck.Info, "“C#” stands 6 times. A term counts once in this estimate, however often it stands."), (check.Outcome, check.Detail));
        Assert.DoesNotContain(once.Checks, c => c.Key == "repetition");
    }

    [Fact]
    public void TwoNamesForOneThing_AreOneTerm_AndARequiredTermIsNotPreferredToo()
    {
        var estimate = Estimate(Analysis(["JS", "C#"], ["JavaScript", "C#", "Terraform"]));

        Assert.Equal(["JavaScript", "C#", "Terraform"], estimate.Terms.Select(t => t.Term));
        Assert.Equal([AtsTerm.RequiredImportance, AtsTerm.RequiredImportance, AtsTerm.PreferredImportance], estimate.Terms.Select(t => t.Importance));
    }

    [Theory]
    [InlineData("CI/CD", new[] { "CI/CD", "CI CD", "CICD" })]
    [InlineData("Node.js", new[] { "Node.js", "NodeJS", "Node js" })]
    [InlineData(".NET", new[] { ".NET", "dotnet" })]
    [InlineData("Objective-C", new[] { "Objective-C", "Objective C", "ObjectiveC" })]
    public void AVariant_IsTheTermWithItsInnerMarksAsSpacesOrLeftOut_OrANameOfTheTable(string term, string[] expected)
    {
        var variants = AtsKeywordMap.VariantsOf(term);

        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), variants.Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void NoTerm_GivesNoScore_AndOneKindAlone_GivesItsShare()
    {
        Assert.Null(Estimate(Analysis([])).Score);
        Assert.Equal(67, Estimate(Analysis(["C#", "Kubernetes", "Rust"])).Score);
        Assert.Equal(50, Estimate(Analysis([], ["C#", "Rust"])).Score);
        Assert.Empty(AtsKeywordMap.From(null));
    }

    private static AtsCheck Check(AtsEstimate estimate, string key) => Assert.Single(estimate.Checks, c => c.Key == key);

    [Fact]
    public void TheStructureChecks_SayWhatTheyFound_AndWhatTheyRestOn()
    {
        var estimate = Estimate(Analysis(["C#"]));

        Assert.All(estimate.Checks, check => Assert.False(string.IsNullOrWhiteSpace(check.RestsOn)));
        Assert.Equal(AtsCheck.Ok, Check(estimate, "headings").Outcome);
        Assert.Equal((AtsCheck.Ok, "Dates are written one way (MM/yyyy)."), (Check(estimate, "dates").Outcome, Check(estimate, "dates").Detail));
        Assert.Equal(AtsCheck.Ok, Check(estimate, "email").Outcome);
        Assert.Equal(AtsCheck.Ok, Check(estimate, "phone").Outcome);
        Assert.Equal([AtsCheck.Ok, AtsCheck.Ok, AtsCheck.Ok, AtsCheck.Ok], new[] { "tables", "textBoxes", "columns", "fileType" }.Select(key => Check(estimate, key).Outcome));
    }

    [Fact]
    public void MissingHeadings_MixedDates_AndContactDetailsOnlyInAHeader_AreReported()
    {
        string[] resume = ["Jordan Avery", "Experience", "Contoso GmbH, March 2021 – 05/2024", "Worked on payments from 2019 - 2021."];
        var estimate = Estimate(Analysis(["C#"]), resume, layout: new ResumeLayout(2, 1, 1, "jordan@example.com, +49 151 2345 6789"));

        Assert.Equal((AtsCheck.Warn, "No heading found for: Summary, Skills, Education. Plain headings help a reader, and a program, find each part."),
            (Check(estimate, "headings").Outcome, Check(estimate, "headings").Detail));
        Assert.Equal((AtsCheck.Warn, "Dates are written 2 ways (month name and year, MM/yyyy). One way throughout is easier to read."),
            (Check(estimate, "dates").Outcome, Check(estimate, "dates").Detail));
        // A range of years is not a telephone number, so the one in the header is the only one.
        Assert.All(new[] { "email", "phone" }, key => Assert.Equal(
            (AtsCheck.Warn, "Only in a page header or footer. Some programs that read resumes leave those out, so the text is the safer place."),
            (Check(estimate, key).Outcome, Check(estimate, key).Detail)));
        Assert.Equal("2 table(s). Some programs that read resumes read the text of a table out of order.", Check(estimate, "tables").Detail);
        Assert.Equal(AtsCheck.Warn, Check(estimate, "textBoxes").Outcome);
        Assert.Equal(AtsCheck.Warn, Check(estimate, "columns").Outcome);
    }

    [Fact]
    public void WithoutALayout_TheLayoutIsNotChecked_AndAFileTypeIsNamed()
    {
        var pdf = AtsEstimator.Estimate(new AtsEstimator.Input(AtsKeywordMap.From(Analysis(["C#"])), [("C#", null)], [], CountryProfiles.Default, null, "master.pdf"),
            AtsEstimate.Master, null, At);

        Assert.Equal((AtsCheck.Info, "Not checked: the layout is read for Word documents only."), (Check(pdf, "layout").Outcome, Check(pdf, "layout").Detail));
        Assert.DoesNotContain(pdf.Checks, c => c.Key is "tables" or "textBoxes" or "columns");
        Assert.Equal(AtsCheck.Info, Check(pdf, "fileType").Outcome);
        Assert.Equal((AtsCheck.Warn, "No e-mail address found."), (Check(pdf, "email").Outcome, Check(pdf, "email").Detail));
        Assert.Equal(AtsCheck.Warn, Check(Estimate(Analysis(["C#"]), file: "resume.odt"), "fileType").Outcome);
    }

    [Fact]
    public void TheHeadingsAndTheUsualDates_OfTheJobsCountry_AreNamedWithoutBeingRequired()
    {
        var estimate = Estimate(Analysis(["C#"]), Resume.Append("Contoso, March 2020").Where(p => !p.Contains("/")).ToArray(), country: CountryProfiles.Get("DE"));

        Assert.Equal("No heading found for: Languages. Plain headings help a reader, and a program, find each part.", Check(estimate, "headings").Detail);
        Assert.StartsWith("The sections a resume usually has in Germany: ", Check(estimate, "headings").RestsOn);
        Assert.Equal((AtsCheck.Ok, "Dates are written one way (month name and year). In Germany MM/yyyy is usual; either reads well."),
            (Check(estimate, "dates").Outcome, Check(estimate, "dates").Detail));
    }

    [Theory]
    [InlineData("Work experience", null, true)]
    [InlineData("SKILLS:", null, true)]
    [InlineData("Projects", "Heading2", true)]
    [InlineData("Experience with Kubernetes and Terraform at scale.", null, false)]
    [InlineData("Built CI/CD pipelines", null, false)]
    public void AHeading_IsAHeadingStyle_OrAShortLineThatNamesAPartOfAResume(string text, string? style, bool expected) =>
        Assert.Equal(expected, AtsEstimator.IsHeading(text, style));
}

/// <summary>The text of a tailored copy, worked out in memory by the writer's rule: each change in the first paragraph that has its original text.</summary>
public sealed class TailoredTextTests
{
    private static ResumeParagraph P(int index, string text, string? display = null) => new(index, text, null, display);

    private static ResumeChange Change(string id, string oldText, string newText) => new("SUMMARY", oldText, newText, ["CandidateFact:C#"], id, ResumeChange.Accepted);

    [Fact]
    public void EachChange_ReplacesTheFirstPlaceItsTextStands_AndAChangeWhoseTextIsGone_IsSkipped()
    {
        var master = new[] { P(0, "Jordan Avery"), P(1, "Engineer at Contoso. Engineer at Contoso."), P(2, "Engineer at Contoso.") };

        var result = TailoredText.Apply(master, [Change("c1", "Engineer", "Backend engineer"), Change("c2", "Jordan Avery!", "x"), Change("c3", "Engineer at Contoso.", "Lead at Contoso.")]);

        Assert.Equal(["Jordan Avery", "Backend engineer at Contoso. Lead at Contoso.", "Engineer at Contoso."], result.Paragraphs.Select(p => p.Text));
        Assert.Equal(["c1", "c3"], result.Paragraphs[1].Changes.Select(c => c.Id));
        Assert.Equal("c2", Assert.Single(result.Skipped).Id);
        Assert.Equal("Engineer at Contoso. Engineer at Contoso.", result.Paragraphs[1].MasterText);
    }

    [Fact]
    public void AParagraph_ReadsAsOnThePage_UnlessAChangeRewroteIt()
    {
        var master = new[] { P(0, "Engineer at Contoso2021", "Engineer at Contoso\t2021"), P(1, "Skills") };

        var unchanged = TailoredText.Apply(master, []);
        var changed = TailoredText.Apply(master, [Change("c1", "Engineer", "Lead engineer")]);

        Assert.Equal("Engineer at Contoso\t2021", unchanged.Paragraphs[0].Text);
        Assert.Equal("Lead engineer at Contoso2021", changed.Paragraphs[0].Text);
        Assert.Equal("Engineer at Contoso\t2021", changed.Paragraphs[0].MasterText);
    }
}
