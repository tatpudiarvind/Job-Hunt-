using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// What a posting says about visa sponsorship, read sentence by sentence. The cases are wordings that postings use;
/// each test says which status the wording must be read as, and a refusal must never be read as an offer.
/// </summary>
public sealed class SponsorshipClassifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private static SponsorshipEvidence Read(string description, string title = "Backend Engineer") =>
        SponsorshipClassifier.Classify(title, description, "Berlin, Germany", "Fake", "https://careers.example.com/jobs/1", Now);

    [Theory]
    [InlineData("Visa sponsorship is available for this role.")]
    [InlineData("C#, Azure. Visa sponsorship available. Remote within the UK.")]
    [InlineData("C#, Azure, visa sponsorship available, remote in Europe.")]
    [InlineData("We offer visa sponsorship and relocation assistance.")]
    [InlineData("We can sponsor a Skilled Worker visa.")]
    [InlineData("We will sponsor your work permit.")]
    [InlineData("We sponsor visas for engineers who join us from abroad.")]
    [InlineData("Benefits include visa sponsorship, a pension and 30 days of holiday.")]
    [InlineData("This role is eligible for Skilled Worker visa sponsorship.")]
    [InlineData("Visa sponsorship: Yes")]
    [InlineData("Visa sponsorship and a relocation package are available for this role.")]
    [InlineData("What we offer:\n- Visa sponsorship\n- 30 days of holiday")]
    [InlineData("No agencies please, visa sponsorship available.")]
    [InlineData("Not only do we sponsor visas, we also pay for your move.")]
    [InlineData("We do not offer remote work, but we sponsor visas.")]
    [InlineData("Visa sponsorship is available for candidates who do not yet have the right to work in Germany.")]
    [InlineData("<p>We offer <strong>visa sponsorship</strong> for this role.</p><ul><li>Hybrid working</li></ul>")]
    [InlineData("We're able to provide visa sponsorship for this position.")]
    [InlineData("Relocation assistance and visa sponsorship provided.")]
    [InlineData("This position offers H-1B sponsorship.")]
    [InlineData("Sponsorship is available for this role.")]
    [InlineData("We actively sponsor Skilled Worker visas.")]
    [InlineData("Tier 2 sponsorship available")]
    [InlineData("Visa sponsorship offered to successful candidates.")]
    [InlineData("Our company does sponsor work visas.")]
    [InlineData("Visa sponsorship is provided where required.")]
    [InlineData("This role is eligible for sponsorship under the Skilled Worker route.")]
    [InlineData("Competitive salary, visa sponsorship, relocation package and stock options.")]
    [InlineData("Benefits:\n• Visa sponsorship for you and your family\n• Pension")]
    [InlineData("We don't just offer visa sponsorship, we also pay for your move.")]
    [InlineData("We are not looking for contractors, and visa sponsorship is available.")]
    [InlineData("Visa sponsorship is available, though not for contractors.")]
    [InlineData("We sponsor international candidates.")]
    public void AnOffer_IsReadAsExplicitlyAvailable(string description)
    {
        var evidence = Read(description);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
        Assert.Contains("sponsor", evidence.Snippet, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("We are unable to offer visa sponsorship for this position.")]
    [InlineData("Unfortunately, we cannot sponsor visas.")]
    [InlineData("We do not provide visa sponsorship.")]
    [InlineData("C#, Azure, no visa sponsorship.")]
    [InlineData("Visa sponsorship is not available.")]
    [InlineData("Sponsorship for this role is unfortunately not available.")]
    [InlineData("This position is not eligible for visa sponsorship.")]
    [InlineData("Candidates requiring visa sponsorship will not be considered.")]
    [InlineData("You must be authorised to work in the UK without the need for current or future visa sponsorship.")]
    [InlineData("You must have the right to work in the EU without sponsorship.")]
    [InlineData("Visa sponsorship: No")]
    [InlineData("We are not a licensed sponsor.")]
    [InlineData("The role does not meet the salary threshold for Skilled Worker sponsorship.")]
    [InlineData("We don't offer relocation or visa support.")]
    [InlineData("Sponsorship isn't something we offer.")]
    [InlineData("No relocation or visa sponsorship is offered.")]
    [InlineData("We can't sponsor at this time.")]
    [InlineData("We do not currently sponsor work permits.")]
    [InlineData("Although we would like to, we are not able to consider candidates who need sponsorship.")]
    [InlineData("Unfortunately we are not able to offer sponsorship for this role.")]
    [InlineData("We are unable to sponsor or take over sponsorship of an employment visa at this time.")]
    [InlineData("Applicants must have the right to work in the UK as we cannot provide sponsorship.")]
    [InlineData("This role is not open to visa sponsorship.")]
    [InlineData("Visa sponsorship is unavailable for this position.")]
    [InlineData("We will not sponsor applicants for work visas.")]
    [InlineData("No sponsorship available.")]
    [InlineData("Sponsorship not provided.")]
    [InlineData("This employer does not sponsor.")]
    [InlineData("Must be eligible to work in the US without sponsorship now or in the future.")]
    [InlineData("We regret that we cannot support candidates who require a visa.")]
    [InlineData("Visa sponsorship is not something we can offer at this time.")]
    [InlineData("We aren't able to sponsor visas.")]
    [InlineData("We're not in a position to sponsor.")]
    [InlineData("Kindly note that visa sponsorship won't be provided.")]
    [InlineData("Please note that this role does not offer Skilled Worker visa sponsorship.")]
    [InlineData("Valid EU work authorization required (no visa sponsorship).")]
    public void ARefusal_IsReadAsExplicitlyNotAvailable_AndNeverAsAnOffer(string description)
    {
        var evidence = Read(description);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.True(evidence.SaysNotAvailable);
        Assert.NotNull(evidence.Snippet);
    }

    [Theory]
    [InlineData("Visa sponsorship may be available for the right candidate.")]
    [InlineData("We will consider sponsorship for exceptional candidates.")]
    [InlineData("Sponsorship can be discussed.")]
    [InlineData("We are open to sponsoring visas.")]
    [InlineData("We welcome applications from candidates who require visa sponsorship.")]
    [InlineData("Our client is a licensed sponsor.")]
    [InlineData("We provide visa support and help you settle in.")]
    [InlineData("Blue Card support is part of the package.")]
    [InlineData("We support you with your visa application.")]
    [InlineData("We cannot guarantee visa sponsorship.")]
    [InlineData("We cannot promise that visa sponsorship will be available.")]
    [InlineData("Visa sponsorship might be possible.")]
    [InlineData("Sponsorship is considered on a case-by-case basis.")]
    [InlineData("We may be able to sponsor visas for this role.")]
    [InlineData("Visa sponsorship is subject to eligibility.")]
    [InlineData("Relocation and immigration support provided.")]
    public void AHedgedStatement_OrHelpWithAVisa_IsReadAsPossibleOrConsidered(string description)
    {
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, Read(description).Status);
    }

    [Theory]
    [InlineData("You must have the right to work in the UK.")]
    [InlineData("Do you now or will you in the future require visa sponsorship?")]
    [InlineData("Please tell us whether you need visa sponsorship.")]
    [InlineData("Applicants need a valid work permit.")]
    [InlineData("We have not decided whether visa sponsorship will be offered.")]
    [InlineData("Will you require sponsorship to work in the UK?")]
    [InlineData("Candidates must be legally authorised to work in Ireland.")]
    [InlineData("Could visa sponsorship be possible?")]
    [InlineData("We do not provide the following: visa sponsorship, relocation.")]
    [InlineData("Visa sponsorship, relocation and bonuses are things we stopped offering, and nothing replaced them.")]
    [InlineData("Visa sponsorship, relocation and bonuses are not part of this contract role.")]
    [InlineData("Don't worry about visa sponsorship during the interview.")]
    [InlineData("We have not yet decided whether sponsorship may be offered.")]
    [InlineData("It is not certain that visa sponsorship could be offered for this role.")]
    public void AMentionThatSaysNeitherYesNorNo_IsUnknown_AndKeepsTheSentence(string description)
    {
        var evidence = Read(description);

        Assert.Equal(SponsorshipStatus.UNKNOWN, evidence.Status);
        Assert.False(string.IsNullOrWhiteSpace(evidence.Snippet));
    }

    [Theory]
    [InlineData("C# and Azure. Great team.")]
    [InlineData("We sponsor the local Python meetup and two conferences a year.")]
    [InlineData("Experience with Visa and Mastercard card schemes is a plus.")]
    [InlineData("You will work with our sponsor bank on settlement.")]
    [InlineData("You report to the executive sponsor of the programme.")]
    [InlineData("There is no dress code and no fixed desk.")]
    [InlineData("We are proud sponsors of the Berlin half marathon.")]
    [InlineData("You will own the sponsorship strategy for our events.")]
    [InlineData("We can sponsor your conference talks and certifications.")]
    [InlineData("We will sponsor your AWS certification.")]
    [InlineData("We sponsor your professional development with a yearly budget.")]
    public void APostingThatSaysNothingAboutSponsorship_IsNotMentioned_AndHasNoSentence(string description)
    {
        var evidence = Read(description);

        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, evidence.Status);
        Assert.Null(evidence.Snippet);
        Assert.Null(evidence.MatchedPhrase);
    }

    [Fact]
    public void RelocationHelpAlone_IsNotSponsorship_AndIsRecordedBesideTheStatus()
    {
        var evidence = Read("C# and Azure. We offer a relocation package for candidates moving to Berlin.");

        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, evidence.Status);
        Assert.Equal("We offer a relocation package for candidates moving to Berlin.", evidence.RelocationSnippet);
    }

    [Fact]
    public void ARefusal_OutweighsAnOfferInTheSamePosting_AndTheOfferIsKeptBesideIt()
    {
        var evidence = Read("We sponsor visas for engineers. We cannot sponsor visas for interns.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("We cannot sponsor visas for interns.", evidence.Snippet);
        Assert.Equal("We sponsor visas for engineers.", evidence.ConflictingSnippet);
    }

    [Fact]
    public void AnOfferFollowedByARefusalOfSomethingElse_StaysAnOffer()
    {
        var evidence = Read("Visa sponsorship is available. We do not offer remote work.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
        Assert.Null(evidence.ConflictingSnippet);
    }

    [Theory]
    [InlineData("Senior .NET Engineer (Visa Sponsorship)", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Visa Sponsored .NET Engineer", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("No Sponsorship Engineer", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Sponsorship Sales Manager", SponsorshipStatus.NOT_MENTIONED)]
    public void TheTitleIsRead_AsALineOfItsOwn(string title, SponsorshipStatus expected)
    {
        var evidence = Read("C# and Azure.", title);

        Assert.Equal(expected, evidence.Status);
        if (expected != SponsorshipStatus.NOT_MENTIONED) Assert.Equal(title, evidence.Snippet);
    }

    [Fact]
    public void TheEvidence_SaysWhereAndWhenItWasRead_AndByWhichRules()
    {
        var evidence = Read("Visa sponsorship is available for this role.");

        Assert.Equal("Visa sponsorship is available for this role.", evidence.Snippet);
        Assert.Equal("sponsorship is available", evidence.MatchedPhrase);
        Assert.Equal("Fake", evidence.Source);
        Assert.Equal("https://careers.example.com/jobs/1", evidence.SourceUrl);
        Assert.Equal(Now, evidence.CheckedAt);
        Assert.Equal(SponsorshipClassifier.Version, evidence.ClassifierVersion);
        Assert.Null(evidence.Correction);
    }

    [Fact]
    public void ALongSentence_IsCutAroundTheWordsThatDecided()
    {
        var filler = string.Join(' ', Enumerable.Repeat("we build reliable payment services for banks", 12));
        var evidence = Read($"At Contoso {filler} and visa sponsorship is available for this role because {filler}.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
        Assert.True(evidence.Snippet!.Length <= SponsorshipEvidence.MaxSnippetLength);
        Assert.Contains("visa sponsorship is available", evidence.Snippet);
        Assert.StartsWith("…", evidence.Snippet);
        Assert.EndsWith("…", evidence.Snippet);
    }

    [Fact]
    public void TheSameTextReadTwice_GivesTheSameEvidence()
    {
        const string text = "We sponsor visas for engineers. Relocation is paid. You must have the right to work for contract roles.";

        Assert.Equal(Read(text), Read(text));
    }

    [Fact]
    public void EvidenceFromEarlierRules_IsReadAgainFromTheStoredText()
    {
        // An earlier version read "We do not provide visa sponsorship" as a mention, because "visa sponsorship" is in it.
        var job = Job.Create("Engineer", "Contoso", "Paris, France", "Fake", "https://careers.example.com/jobs/2", "C# and Azure. We do not provide visa sponsorship.") with
        {
            Sponsorship = new SponsorshipEvidence(SponsorshipStatus.MENTIONED, "visa sponsorship", "Fake", Now.AddDays(-40))
        };

        var evidence = SponsorshipClassifier.For(job, Now);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("We do not provide visa sponsorship.", evidence.Snippet);
        Assert.Equal(SponsorshipClassifier.Version, evidence.ClassifierVersion);
        Assert.Equal(Now, evidence.CheckedAt);
    }

    [Fact]
    public void EvidenceFromTheCurrentRules_IsUsedAsItStands()
    {
        var stored = Read("Visa sponsorship is available.");
        var job = Job.Create("Engineer", "Contoso", "Berlin", "Fake", null, "The text was edited by hand and no longer says anything.") with { Sponsorship = stored };

        Assert.Same(stored, SponsorshipClassifier.For(job, Now.AddDays(3)));
    }

    [Fact]
    public void AJobWithoutEvidence_IsRead()
    {
        var job = Job.Create("Engineer", "Contoso", "Berlin", "Fake", null, "C# and Azure.");

        Assert.Null(job.Sponsorship);
        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, SponsorshipClassifier.For(job, Now).Status);
    }

    [Fact]
    public void AStatusTheUserChose_SurvivesANewReading_WhichRecordsWhatThePostingSaysNow()
    {
        var userId = Guid.NewGuid();
        var corrected = Read("C# and Azure.").CorrectedTo(SponsorshipStatus.EXPLICITLY_AVAILABLE, userId, "The recruiter confirmed it by email.", Now);

        var reread = SponsorshipClassifier.Reread(corrected, "Engineer", "C# and Azure. We do not provide visa sponsorship.", "Berlin", "Fake", null, Now.AddDays(2));

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, reread.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, reread.Correction!.ReadFromPosting);
        Assert.Equal(userId, reread.Correction.CorrectedBy);
        Assert.Equal("The recruiter confirmed it by email.", reread.Correction.Note);
        Assert.Equal("We do not provide visa sponsorship.", reread.Snippet);
    }

    [Fact]
    public void AStatusTheUserChose_UnderEarlierRules_IsKeptWhenTheJobIsReadByTheCurrentOnes()
    {
        var userId = Guid.NewGuid();
        var earlier = new SponsorshipEvidence(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, null, "Fake", Now.AddDays(-5),
            Correction: new SponsorshipCorrection(SponsorshipStatus.NOT_MENTIONED, userId, Now.AddDays(-5), null));
        var job = Job.Create("Engineer", "Contoso", "Berlin", "Fake", null, "Visa sponsorship is available.") with { Sponsorship = earlier };

        var evidence = SponsorshipClassifier.For(job, Now);

        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, evidence.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Correction!.ReadFromPosting);
        Assert.Equal(SponsorshipClassifier.Version, evidence.ClassifierVersion);
    }
}
