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
    [InlineData("We sponsor international candidates.")]
    // A negation that belongs to another clause does not take the offer back (review of step 2.1, finding 5).
    [InlineData("Don't worry, we offer visa sponsorship.")]
    [InlineData("Don't worry, we sponsor visas.")]
    [InlineData("For candidates with no visa, sponsorship is available.")]
    [InlineData("We offer visa sponsorship and do not accept agency CVs.")]
    [InlineData("We sponsor visas, so you don't need to live here already.")]
    [InlineData("We offer visa sponsorship and relocation support, so don't hesitate to apply.")]
    // A sentence broken over two lines is one sentence.
    [InlineData("We are happy to offer\nvisa sponsorship for this position.")]
    // A label with its value on the next line or in the next cell.
    [InlineData("Visa sponsorship:\nYes")]
    [InlineData("<table><tr><td>Remote work</td><td>No</td></tr><tr><td>Visa sponsorship</td><td>Available</td></tr></table>")]
    [InlineData("Remote work:\nNo\nVisa sponsorship:\nYes")]
    [InlineData("✅ Visa sponsorship\n❌ Company car")]
    // What is said afterwards about something else does not take the offer back.
    [InlineData("Visa sponsorship is available for this role, however we do not cover relocation costs.")]
    [InlineData("We sponsor visas and relocation is not included.")]
    [InlineData("We offer visa sponsorship and relocation is not included.")]
    [InlineData("Visa sponsorship available, no agencies please.")]
    [InlineData("Sponsorship is available for nationals of countries that do not need an ATAS certificate.")]
    [InlineData("We sponsor visas, but we do not cover visa fees.")]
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
    // Review of step 2.1, finding 1: a negation inside or after the words that look like an offer.
    [InlineData("Visa sponsorship is no longer available.")]
    [InlineData("Unfortunately, visa sponsorship for non-EU applicants is not available.")]
    [InlineData("Visa sponsorship in the UK is not provided.")]
    [InlineData("Visa sponsorship available: No")]
    [InlineData("Applicants with visa sponsorship requirements unfortunately cannot be taken forward.")]
    // Finding 2: a short line is not an offer because it is short.
    [InlineData("Visa sponsorship (not available)")]
    [InlineData("Work visas are not sponsored.")]
    [InlineData("We have stopped sponsoring visas.")]
    [InlineData("❌ Visa sponsorship")]
    [InlineData("✅ Company car\n❌ Visa sponsorship")]
    // Finding 3: a list item, a table cell or a broken line is read with the heading, the value or the line it belongs to.
    [InlineData("What we don't offer:\n- Visa sponsorship\n- Relocation")]
    [InlineData("<p>Unfortunately we are not able to offer the following:</p><ul><li>Visa sponsorship</li><li>Relocation support</li></ul>")]
    [InlineData("<table><tr><td>Visa sponsorship</td><td>No</td></tr></table>")]
    [InlineData("Visa sponsorship:\nNo")]
    [InlineData("Please note that we cannot offer\nvisa sponsorship for this position.")]
    [InlineData("Please note that we cannot offer<br>visa sponsorship for this position.")]
    [InlineData("This position is not eligible for U.S. Visa sponsorship.")]
    // Finding 4: no licence, or a role only for people who need no sponsorship.
    [InlineData("We do not hold a sponsorship licence.")]
    [InlineData("We don't have a Skilled Worker sponsor licence.")]
    [InlineData("Unfortunately we are not a Home Office licensed sponsor.")]
    [InlineData("This role is only open to candidates who do not require visa sponsorship.")]
    [InlineData("We can only consider candidates who do not require visa sponsorship.")]
    // Finding 6: a refusal that names no visa.
    [InlineData("We are not sponsoring at this time.")]
    [InlineData("Sponsorship for this contract is not available.")]
    [InlineData("We are unable to provide a Certificate of Sponsorship.")]
    [InlineData("This role cannot be sponsored.")]
    // This one was read as unclear in step 2.1, because the words between "sponsorship" and the negation were not on a
    // fixed list. It says that sponsorship is not offered.
    [InlineData("Visa sponsorship, relocation and bonuses are not part of this contract role.")]
    [InlineData("Visa sponsorship and remote work are not offered.")]
    [InlineData("Sponsorship is something we do not offer.")]
    [InlineData("Please do not apply if you require sponsorship.")]
    [InlineData("Sponsorship: Unfortunately not available")]
    [InlineData("We cannot at present offer visa sponsorship.")]
    [InlineData("We do not at this time sponsor visas.")]
    [InlineData("Regrettably, sponsorship will not be possible.")]
    [InlineData("Visa sponsorship will not be provided.")]
    [InlineData("Candidates must not require sponsorship now or in the future.")]
    [InlineData("At present we do not have a sponsor licence, so cannot support visa applications.")]
    [InlineData("We're unable to assist with visa applications.")]
    [InlineData("Sponsorship\nNo")]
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
    [InlineData("Visa sponsorship\nCase by case")]
    [InlineData("Visa and relocation support available.")]
    [InlineData("The company is a registered sponsor and will support your visa application.")]
    [InlineData("We sponsor work visas for exceptional candidates only.")]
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
    [InlineData("Don't worry about visa sponsorship during the interview.")]
    [InlineData("Visa sponsorship, relocation and bonuses are things we stopped offering, and nothing replaced them.")]
    // A sentence that offers one thing and negates another names both, and is not taken apart.
    [InlineData("We provide relocation and visa sponsorship is not available.")]
    // Review of step 2.1: what sounds like an offer and is taken back or made doubtful in the same sentence is unclear,
    // not an offer. Reading an offer as unclear costs little; reading a refusal as an offer does not.
    [InlineData("Visa sponsorship is unlikely to be available.")]
    [InlineData("We rarely sponsor visas.")]
    [InlineData("We sponsor visas for no one.")]
    [InlineData("Visa sponsorship is available, though not for contractors.")]
    [InlineData("Sponsorship is available but not for this role.")]
    [InlineData("Visa sponsorship is not a problem.")]
    // What the applicant must have or do says nothing about what the employer offers.
    [InlineData("Applicants must already hold a valid EU Blue Card.")]
    [InlineData("Candidates must arrange their own work permit.")]
    [InlineData("Applicants must be eligible to work in the UK without restriction.")]
    [InlineData("You don't have to handle the visa paperwork yourself.")]
    // A question, a condition and a preference are not statements of what is offered.
    [InlineData("Are you able to work in the UK without sponsorship?")]
    [InlineData("If you do not require sponsorship, you can start sooner.")]
    [InlineData("Preference will be given to candidates who do not require sponsorship.")]
    [InlineData("Sponsorship is available, but we do not offer it for contract roles.")]
    [InlineData("Sponsorship may not be available for all roles.")]
    [InlineData("Visa sponsorship available, not for interns.")]
    [InlineData("We used to offer visa sponsorship and no longer do.")]
    // What the applicant needs or does not need is not what the employer offers.
    [InlineData("No sponsorship is required for EU citizens.")]
    [InlineData("Sponsorship is not required for this role.")]
    [InlineData("We do not discriminate on visa status.")]
    // The words alone, outside a list and without a value, do not say that it is offered.
    [InlineData("We are hiring engineers for our Berlin office.\nVisa sponsorship\nApply today and tell us about yourself.")]
    [InlineData("We have not yet decided whether sponsorship may be offered.")]
    [InlineData("It is not certain that visa sponsorship could be offered for this role.")]
    // A question is not a statement, whether or not it has the word "sponsorship" in it.
    [InlineData("Do you need visa support to work in Germany?")]
    [InlineData("Will the company help with my work permit?")]
    // What is possible and then taken back is not possible.
    [InlineData("Sponsorship may be available, but not for this role.")]
    [InlineData("We may consider sponsorship, though not for contractors.")]
    // A later clause that turns and negates sponsoring itself takes the statement back.
    [InlineData("We offer visa sponsorship, although we are not a licensed sponsor.")]
    [InlineData("Visa sponsorship is available, though we are not yet a licensed sponsor.")]
    [InlineData("We hold a sponsor licence, although it does not cover this role.")]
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
    // "Visa" the card scheme beside a sponsor of another kind (review of step 2.1, finding 8).
    [InlineData("Our sponsor bank handles Visa settlement.")]
    [InlineData("Experience with event sponsorship and visa processing is a plus.")]
    [InlineData("Merchants who do not accept Visa are out of scope.")]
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
    [InlineData("Backend Engineer - Visa Sponsorship Available", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Backend Engineer | Visa Sponsorship", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Engineer (Visa Sponsorship N/A)", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    // A job that is about sponsorship does not thereby offer it.
    [InlineData("Visa Sponsorship Coordinator", SponsorshipStatus.UNKNOWN)]
    public void TheTitleIsRead_AsALineOfItsOwn(string title, SponsorshipStatus expected)
    {
        var evidence = Read("C# and Azure.", title);

        Assert.Equal(expected, evidence.Status);
        if (expected != SponsorshipStatus.NOT_MENTIONED) Assert.Equal(title, evidence.Snippet);
    }

    [Fact]
    public void AnItemUnderAHeadingThatSaysWhatIsNotOffered_IsARefusal_AndTheSentenceShowsBoth()
    {
        var evidence = Read("What we offer:\n- 30 days of holiday\n- A pension\nWhat we don't offer:\n- Visa sponsorship\n- A company car");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("What we don't offer: Visa sponsorship", evidence.Snippet);
    }

    [Fact]
    public void AHeadingAppliesToItsOwnList_NotToTheNextOne()
    {
        var evidence = Read("What we don't offer:\n- A company car\n- Remote work\nWhat we offer:\n- Visa sponsorship\n- A pension");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
        Assert.Equal("Visa sponsorship", evidence.Snippet);
    }

    [Fact]
    public void ALabelWithItsValueOnTheNextLine_IsShownAsOneSentence()
    {
        var evidence = Read("<table><tr><td>Location</td><td>Berlin</td></tr><tr><td>Visa sponsorship</td><td>No</td></tr></table>");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Visa sponsorship: No", evidence.Snippet);
    }

    [Theory]
    [InlineData("Please note that we cannot sponsor visas for this role", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Visa sponsorship is available for this role", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    public void AStatementAtTheEndOfALongRunWithoutFullStops_IsStillRead(string statement, SponsorshipStatus expected)
    {
        // Sources that strip the tags of a list leave one run of words. Step 2.1 cut such a run after 1,000 characters
        // and read nothing of the rest (review, finding 6).
        var run = string.Join(' ', Enumerable.Repeat("you will build reliable payment services with our platform team", 30));
        Assert.True(run.Length > 1_800);

        var evidence = Read($"{run} {statement}");

        Assert.Equal(expected, evidence.Status);
        Assert.Contains(statement, evidence.Snippet);
    }

    [Fact]
    public void AStatementAnywhereInALongRunWithoutFullStops_IsReadWhole_WhereverTheRunIsCut()
    {
        // A run that is longer than a sentence may be is read in parts that overlap. A part that begins or ends in the
        // middle of a statement must not be read for it: "... we do not offer | visa sponsorship for this role ..." is
        // not an offer, and the half of a refusal is not shown beside the refusal as a sentence that offers.
        const string refusal = "please note that we do not offer visa sponsorship for this role";
        const string offer = "visa sponsorship is available for this role";
        const string word = "platform ";
        var tail = string.Concat(Enumerable.Repeat(word, 220));
        for (var words = 50; words <= 170; words++)
        {
            var lead = string.Concat(Enumerable.Repeat(word, words));
            var refused = Read($"{lead}{refusal} {tail}");
            var offered = Read($"{lead}{offer} {tail}");

            Assert.True(refused.Status == SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, $"With {lead.Length} characters before it, the refusal was read as {refused.Status}.");
            Assert.True(refused.ConflictingSnippet is null, $"With {lead.Length} characters before it, a part of the refusal was read as an offer: {refused.ConflictingSnippet}");
            Assert.True(offered.Status == SponsorshipStatus.EXPLICITLY_AVAILABLE, $"With {lead.Length} characters before it, the offer was read as {offered.Status}.");
        }
    }

    [Theory]
    [InlineData(60_000)]
    [InlineData(250_000)]
    public void ALongRunOfBlanks_DoesNotSlowTheReadingDown(int blanks)
    {
        // Review of step 2.1, finding 12: the time grew with the square of such a run.
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var evidence = Read("C# and Azure." + new string(' ', blanks) + "Visa sponsorship is available." + new string('\t', blanks) + "Hybrid working.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
    }

    [Fact]
    public void AVeryLongPosting_IsReadInBoundedTime()
    {
        var text = string.Join('\n', Enumerable.Range(0, 20_000).Select(line => $"Line {line}: we build services with C# and Azure for banks, and visa questions are answered by HR."));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var evidence = Read(text);

        Assert.Equal(SponsorshipStatus.UNKNOWN, evidence.Status);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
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
    public void AJobFromEarlierRules_IsReadOnce_ForAsLongAsItIsTheSameJob()
    {
        var job = Job.Create("Engineer", "Contoso", "Paris, France", "Fake", null, "C# and Azure. We do not provide visa sponsorship.") with
        {
            Sponsorship = new SponsorshipEvidence(SponsorshipStatus.MENTIONED, "visa sponsorship", "Fake", Now.AddDays(-40))
        };

        var first = SponsorshipClassifier.For(job, Now);
        var later = SponsorshipClassifier.For(job, Now.AddHours(2));
        // A change makes another job, which is read for itself.
        var edited = job with { Description = "C# and Azure. Visa sponsorship is available." };
        var afterTheEdit = SponsorshipClassifier.For(edited, Now.AddHours(3));

        // Every list of the jobs would otherwise read every such posting again.
        Assert.Same(first, later);
        Assert.Equal(Now, later.CheckedAt);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, later.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, afterTheEdit.Status);
        Assert.Equal(Now.AddHours(3), afterTheEdit.CheckedAt);
        // A job with the same content that is another object is not taken for this one.
        var copy = job with { };
        Assert.NotSame(first, SponsorshipClassifier.For(copy, Now.AddHours(4)));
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
