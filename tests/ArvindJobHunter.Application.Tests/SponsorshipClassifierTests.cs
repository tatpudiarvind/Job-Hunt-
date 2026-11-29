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

    private static SponsorshipEvidence Read(string description, string title = "Backend Engineer", string? company = null) =>
        SponsorshipClassifier.Classify(title, description, "Berlin, Germany", "Fake", "https://careers.example.com/jobs/1", Now, company);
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
    [InlineData("We sponsor visas, but we do not cover visa fees.")]
    // Issue 3: a value after words that stand between "sponsorship" and the colon
    [InlineData("Visa sponsorship available (Y/N): Y")]
    [InlineData("Visa sponsorship available for this role: Yes")]
    // Issue 4: questions, conditions and "only"
    [InlineData("Do you offer visa sponsorship? Yes.")]
    [InlineData("Is visa sponsorship available?\nYes")]
    // Issue 10: refusals that were read as less, and refusals that were none
    [InlineData("<p>What we don't offer:</p><ul><li>Company car</li></ul><h3>Benefits</h3><ul><li>Visa sponsorship</li></ul>")]
    // Statements that offer, in the shapes the rules know
    [InlineData("The salary is competitive and visa sponsorship is available.")]
    [InlineData("This is a permanent position with visa sponsorship available.")]
    [InlineData("Please note that visa sponsorship is available.")]
    [InlineData("We are pleased to confirm that we sponsor visas.")]
    [InlineData("Here at Contoso, we sponsor visas.")]
    [InlineData("You will receive visa sponsorship and a relocation package.")]
    [InlineData("Will sponsor visas.")]
    [InlineData("Offering visa sponsorship for this role.")]
    [InlineData("If required, visa sponsorship is available.")]
    [InlineData("What we offer\nVisa sponsorship\nPension")]
    [InlineData("<h3>Benefits</h3><ul><li>Visa sponsorship</li><li>Pension</li></ul>")]
    [InlineData("Benefits: pension, visa sponsorship and relocation; no remote work.")]
    [InlineData("&lt;p&gt;We offer visa sponsorship.&lt;/p&gt;")]
    [InlineData("&lt;h3&gt;Benefits&lt;/h3&gt;&lt;ul&gt;&lt;li&gt;Visa sponsorship&lt;/li&gt;&lt;/ul&gt;")]
    [InlineData("Yes, we sponsor visas.")]
    [InlineData("We sponsor visas as quickly as possible.")]
    [InlineData("Our package includes a pension, 30 days of holiday and visa sponsorship.")]
    [InlineData("We cover visa sponsorship costs.")]
    [InlineData("This position comes with visa sponsorship.")]
    [InlineData("In Germany, we can sponsor a Blue Card.")]
    [InlineData("We value diversity and visa sponsorship is available.")]
    [InlineData("Benefits • Visa sponsorship • Pension")]
    // Offered to some, or under a condition
    [InlineData("If you are relocating from outside the EU, we offer visa sponsorship.")]
    // Adversarial probes of every way to an offer. None of the UNKNOWN/POSSIBLE/REFUSAL lines may be read as an offer.
    [InlineData("Visa sponsorship is available if you need it.")]
    [InlineData("We sponsor visas when needed.")]
    [InlineData("We provide successful candidates with visa sponsorship.")]
    [InlineData("We can provide you with visa sponsorship.")]
    [InlineData("We offer successful candidates visa sponsorship.")]
    [InlineData("Our client is a fintech scale-up. They offer visa sponsorship.")]
    [InlineData("We can sponsor.")]
    [InlineData("Visa sponsorship offered: Y")]
    [InlineData("No visa? No problem: we offer visa sponsorship.")]
    [InlineData("If you need it we offer visa sponsorship.")]
    [InlineData("We do not require candidates to have their own visa: sponsorship is available.")]
    [InlineData("Our client offers visa sponsorship.")]
    [InlineData("Successful candidates will receive visa sponsorship.")]
    [InlineData("VISA SPONSORSHIP AVAILABLE!!!")]
    [InlineData("**Visa sponsorship available**")]
    [InlineData("Visa sponsorship is available.\nNo agencies.")]
    [InlineData("<table><tr><td>Relocation</td><td>No</td></tr><tr><td>Visa sponsorship</td><td>Yes</td></tr></table>")]
    // The sentence after an offer
    [InlineData("We offer visa sponsorship and relocation. We do not offer remote work.")]
    // A job whose work is sponsorship, and lines that name duties
    [InlineData("Competitive salary, pension, visa sponsorship.")]
    // Sponsorship of another kind, where no visa is named
    [InlineData("We offer sponsorship.")]
    [InlineData("We offer sponsorship for this role.")]
    [InlineData("We offer sponsorship to successful candidates.")]
    // More that must not be read as a refusal or an offer
    [InlineData("If you do not have the right to work in the UK, we offer visa sponsorship.")]
    // Postings as sources give them: lists, tables, labels and questions in HTML
    [InlineData("<p>About us</p><h3>What you'll do</h3><ul><li>Build services</li></ul><h3>What we offer</h3><ul><li>Competitive salary</li><li>Visa sponsorship and relocation support</li><li>25 days holiday</li></ul>")]
    [InlineData("<p><strong>Visa sponsorship:</strong> Available for this role</p>")]
    [InlineData("<ul><li>Location: London</li><li>Salary: £70k</li><li>Sponsorship: Yes</li></ul>")]
    [InlineData("<ul><li>Location: London</li><li>Visa: We sponsor Skilled Worker visas</li></ul>")]
    [InlineData("Visa Sponsorship Available: Yes (Tier 2)")]
    // Wordings of refusals and offers that postings in the US and the UK use
    [InlineData("This position is eligible for H-1B sponsorship.")]
    [InlineData("We are a UKVI-licensed sponsor and can sponsor Skilled Worker visas for this role.")]
    [InlineData("We hire globally and offer visa sponsorship.")]
    [InlineData("We provide relocation assistance and sponsor visas where needed.")]
    [InlineData("The company is growing fast and sponsors Skilled Worker visas.")]
    [InlineData("The successful candidate will be offered visa sponsorship.")]
    [InlineData("Visa sponsorship is available for this position, and we will support your relocation to Berlin.")]
    [InlineData("No visa sponsorship is required for EU citizens; for everyone else, we sponsor Blue Cards.")]
    // A second round of wordings that try every way to an offer
    [InlineData("Perks & Benefits\nVisa sponsorship")]
    [InlineData("Should you need it, visa sponsorship is available.")]
    [InlineData("We offer sponsorship of visas.")]
    [InlineData("No worries, visa sponsorship is available.")]
    [InlineData("Yes we sponsor visas, no we do not sponsor every visa type.")]
    [InlineData("Visa sponsorship is available to eligible candidates.")]
    [InlineData("We have a sponsor licence and regularly sponsor Skilled Worker visas.")]
    [InlineData("Visa sponsorship can be arranged.")]
    [InlineData("Visa sponsorship can be provided.")]
    [InlineData("We are able to offer sponsorship for the Skilled Worker visa.")]
    [InlineData("Contrary to what you may have read, visa sponsorship is available.")]
    // Sponsorship "for" something, where no visa is named
    [InlineData("Sponsorship is available for candidates who join us from abroad.")]
    [InlineData("Sponsorship for this role is available.")]
    [InlineData("We offer sponsorship for work visas.")]
    [InlineData("Sponsorship is available to employees relocating to our Dublin office.")]
    // Items of a list
    [InlineData("What we offer:\n- Visa sponsorship for those who need it")]
    [InlineData("Benefits:\n- Visa sponsorship if needed")]
    [InlineData("Benefits:\n- Visa sponsorship (where required)")]
    // Headings: a question that names what is offered, a line that has the reader choose, a sentence before a list
    [InlineData("What's in it for you?\n- Visa sponsorship\n- Pension")]
    [InlineData("<h3>What's in it for you?</h3><ul><li>Visa sponsorship</li><li>Pension</li></ul>")]
    [InlineData("Why join us?\n- Visa sponsorship")]
    [InlineData("<p>Here is what we offer to everyone who joins our engineering team</p><ul><li>Visa sponsorship</li><li>Pension</li></ul>")]
    [InlineData("<p>Here is what we offer to everyone who joins our engineering team</p><ul><li><p>Visa sponsorship</p></li><li><p>Pension</p></li></ul>")]
    [InlineData("Here is what we offer to everyone who joins our engineering team:\nVisa sponsorship\nPension")]
    [InlineData("We offer a great package.\n- Visa sponsorship\n- Pension")]
    // A statement beside another
    [InlineData("We are growing fast and we sponsor visas.")]
    // The sentence after a statement: what takes it back, what takes some of it back, and what says something else
    [InlineData("We offer visa sponsorship. This role does not have any direct reports.")]
    [InlineData("We offer visa sponsorship. This role is not one of those you can do half-asleep.")]
    [InlineData("We offer visa sponsorship. This role does not include any travel.")]
    [InlineData("We offer visa sponsorship. This position does not provide any company car.")]
    [InlineData("We offer visa sponsorship. This role does not have one fixed location.")]
    [InlineData("We offer visa sponsorship. This role does not qualify for this bonus scheme.")]
    [InlineData("We offer visa sponsorship and this role does not have any direct reports.")]
    [InlineData("We offer visa sponsorship. This is not a remote role.")]
    [InlineData("We offer visa sponsorship. It does not matter where you are from.")]
    [InlineData("We offer visa sponsorship. That is not all: we also pay for your flight.")]
    [InlineData("We offer visa sponsorship. This does not mean you have to move at once.")]
    [InlineData("We offer visa sponsorship. These are not the only benefits.")]
    [InlineData("Sponsorship may be considered for contractors. For this role, we offer visa sponsorship.")]
    [InlineData("We offer visa sponsorship. Apply today!")]
    [InlineData("We offer visa sponsorship. The same conditions apply to relocation.")]
    [InlineData("We offer visa sponsorship. It applies to all of our roles.")]
    [InlineData("We offer visa sponsorship. It is available from day one.")]
    [InlineData("We offer visa sponsorship. This is available to all new joiners.")]
    // A long list of things
    [InlineData("We offer relocation, remote work, a company car, private medical insurance, gym membership, stock options and visa sponsorship.")]
    // A statement and what restricts it or takes it back later in the sentence
    [InlineData("Visa sponsorship is available for candidates without the right to work in the UK.")]
    [InlineData("We sponsor visas without any cost to you.")]
    [InlineData("We do not only offer visa sponsorship, we also pay for your relocation.")]
    [InlineData("Visa sponsorship is available, but this role is fully remote.")]
    [InlineData("We offer visa sponsorship. But this role is fully remote.")]
    [InlineData("We offer visa sponsorship. Remote work is offered at some sites, but not for this role.")]
    // Where a clause begins
    [InlineData("At Contoso we sponsor visas.")]
    [InlineData("For this role we offer visa sponsorship.")]
    [InlineData("We hire globally so we sponsor visas.")]
    [InlineData("We do not accept agency CVs and we sponsor visas.")]
    [InlineData("Candidates do not need a degree and we sponsor visas.")]
    // Headings: what a line begins with, whom it speaks to, and what it is about
    [InlineData("What you can expect from us:\n- Visa sponsorship\n- Pension")]
    [InlineData("You will get a great package.\n- Visa sponsorship\n- Pension")]
    [InlineData("Some of our benefits:\n- Visa sponsorship\n- Pension")]
    [InlineData("Salary and benefits\n- Visa sponsorship\n- Pension")]
    [InlineData("In return, you will receive\nVisa sponsorship\nPension")]
    [InlineData("What we offer:\nPension • Visa sponsorship • Gym")]
    [InlineData("Benefits\nPension.\nVisa sponsorship.")]
    [InlineData("Benefits\nGreat pension.\n- Visa sponsorship\n- Gym")]
    [InlineData("Sounds like you?\n- Competitive salary, pension, visa sponsorship")]
    [InlineData("Benefits:\n- Visa sponsorship package")]
    // Labels and values
    [InlineData("Visa sponsorship (Yes)")]
    [InlineData("Will sponsor: Yes")]
    // Words that have the shape of an offer
    [InlineData("We offer<span>visa sponsorship</span> for this role.")]
    [InlineData("We sponsor visas.\nnot a remote role.")]
    // More of the same kinds
    [InlineData("===\n- Competitive salary, pension, visa sponsorship")]
    [InlineData("Join us and get all of this.\n- Competitive salary, pension, visa sponsorship")]
    // An item that ends in a colon introduces the items after it
    [InlineData("- What we offer:\n- Visa sponsorship\n- Pension")]
    [InlineData("• Benefits:\n• Visa sponsorship\n• Pension")]
    [InlineData("- Our package:\n  Visa sponsorship\n  Pension")]
    // A list mark on a line of its own belongs to the line after it
    [InlineData("We offer a great package.\n•\nVisa sponsorship\n•\nPension")]
    [InlineData("We offer the following.\n-\nVisa sponsorship\n-\nPension")]
    // A sentence or an item that ends in a negation is no heading for the next line
    [InlineData("<p>Relocation is not provided.</p><p>Visa sponsorship is available.</p>")]
    [InlineData("Remote work is not offered.\nWe sponsor visas for this role.")]
    [InlineData("Benefits:\n- 28 days holiday, bank holidays excluded\n- Visa sponsorship")]
    [InlineData("Parking is not available • Visa sponsorship is available • Pension")]
    // Labels and values side by side
    [InlineData("<span>Relocation: No</span><span>Visa sponsorship: Yes</span>")]
    [InlineData("<b>Remote:</b> No <b>Visa sponsorship:</b> Yes")]
    [InlineData("<div><strong>Remote working:</strong> No <strong>Visa sponsorship:</strong> Available</div>")]
    // People who need none, said as a fact
    [InlineData("British and Irish citizens do not require visa sponsorship; for everyone else we sponsor Skilled Worker visas.")]
    [InlineData("EU/EEA nationals can work in Ireland without sponsorship; for others we provide sponsorship.")]
    [InlineData("We know how hard it is to move without sponsorship. We sponsor visas.")]
    // Fees are refused, not sponsorship
    [InlineData("We sponsor visas. We do not cover visa fees for dependants.")]
    [InlineData("We sponsor visas. However, we do not cover visa costs.")]
    // A statement that the gate for other kinds of sponsorship used to hide
    [InlineData("Your visa will be sponsored by the company.")]
    // Common wordings that were not read
    [InlineData("Work visa sponsorship is available.")]
    [InlineData("Full UK visa sponsorship is available.")]
    [InlineData("Benefits:\n- Work visa sponsorship")]
    // A title
    [InlineData("Visa sponsorship is available for candidates outside the EU.")]
    [InlineData("We offer visa sponsorship for applicants based abroad.")]
    [InlineData("Visa sponsorship is available for candidates who need it.")]
    [InlineData("We sponsor visas for international candidates.")]
    [InlineData("We offer visa sponsorship to help you relocate.")]
    [InlineData("We sponsor Skilled Worker visas for this role.")]
    // Review 3: each of these rests on one rule (they keep the mutation check honest)
    [InlineData("We are the only bank in Berlin with a full licence, and we sponsor visas.")]
    [InlineData("For other nationalities, we sponsor visas.")]
    [InlineData("We offer visa sponsorship too.")]
    [InlineData("We provide visa sponsorship for you and your family.")]
    [InlineData("We offer visa sponsorship from day one.")]
    [InlineData("We sponsor visas in Germany.")]
    [InlineData("We sponsor visas here at Contoso.")]
    [InlineData("We sponsor visas under the Skilled Worker route.")]
    // "with this role", "within this position": for this role.
    [InlineData("Visa sponsorship is available with this role.")]
    [InlineData("Visa sponsorship is available within this position.")]
    [InlineData("We offer visa sponsorship with this position.")]
    [InlineData("Visa sponsorship: Available in this role")]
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
    [InlineData("We do not provide the following: visa sponsorship, relocation.")]
    // A sentence that offers one thing and negates another names both, and is not taken apart.
    [InlineData("We provide relocation and visa sponsorship is not available.")]
    // not an offer. Reading an offer as unclear costs little; reading a refusal as an offer does not.
    [InlineData("Sponsorship is available but not for this role.")]
    // A question, a condition and a preference are not statements of what is offered.
    [InlineData("We used to offer visa sponsorship and no longer do.")]
    // What is possible and then taken back is not possible.
    [InlineData("Sponsorship may be available, but not for this role.")]
    // A later clause that turns and negates sponsoring itself takes the statement back.
    [InlineData("We hold a sponsor licence, although it does not cover this role.")]
    // Second review, issue 1: a negation before a comma, a colon or an inserted phrase
    [InlineData("We cannot offer relocation, remote work and visa sponsorship.")]
    [InlineData("We are unable to offer relocation, remote working and visa sponsorship.")]
    [InlineData("Unfortunately, we cannot offer relocation packages, company cars, and visa sponsorship.")]
    [InlineData("This role does not offer remote working, relocation support and visa sponsorship.")]
    [InlineData("We do not provide the following: relocation and visa sponsorship.")]
    [InlineData("We cannot, unfortunately, offer visa sponsorship for this position.")]
    [InlineData("Please note that we are unable, at this time, to offer visa sponsorship.")]
    [InlineData("We're not, however, able to sponsor visas.")]
    // Issue 2: a bare item or label is not an offer by default
    [InlineData("<h3>What we don't offer</h3><ul><li>Visa sponsorship</li><li>Relocation</li></ul>")]
    [InlineData("<p><strong>What we can't offer</strong></p><ul><li>Visa sponsorship</li><li>Relocation</li></ul>")]
    [InlineData("<h2>Unfortunately we cannot offer</h2><ul><li>Visa sponsorship</li></ul>")]
    [InlineData("Please note that we cannot offer the following.\n- Visa sponsorship")]
    [InlineData("Unfortunately, due to the nature of this role, we are unable to offer the following:\n- Visa sponsorship")]
    [InlineData("We do not offer: • Remote work • Visa sponsorship • Stock options")]
    [InlineData("Excluded:\n- Visa sponsorship")]
    [InlineData("Job type\nFull-time\nVisa sponsorship\nNot available for this role")]
    [InlineData("Job type\nFull-time\nVisa sponsorship\nUnfortunately not")]
    [InlineData("Job type\nFull-time\nVisa sponsorship\nNot at this time")]
    [InlineData("Job type\nFull-time\nVisa sponsorship\nNo, sorry")]
    [InlineData("<table><tr><td>Visa sponsorship</td><td>Not available for this role</td></tr></table>")]
    [InlineData("Unfortunately we are unable to provide\nVisa Sponsorship for this role.")]
    [InlineData("<li><p>What we don't offer:</p></li><li><p>Visa sponsorship</p></li>")]
    // Issue 3: a value after words that stand between "sponsorship" and the colon
    [InlineData("Visa sponsorship available for this role: No")]
    [InlineData("Sponsorship offered for this position: No")]
    [InlineData("Is visa sponsorship available for this position: No")]
    [InlineData("Employer will sponsor visas: No")]
    [InlineData("Visa sponsorship available (Y/N): N")]
    [InlineData("Visa sponsorship: Not available for this role")]
    [InlineData("Visa sponsorship - not available")]
    // Issue 4: questions, conditions and "only"
    [InlineData("Visa sponsorship is available for certain positions. Unfortunately, this position does not qualify.")]
    [InlineData("We sponsor visas, but this role does not qualify.")]
    [InlineData("We sponsor visas for many roles. This is not one of them.")]
    [InlineData("Do you offer visa sponsorship? No.")]
    [InlineData("Is visa sponsorship available?\nUnfortunately not")]
    // Issue 10: refusals that were read as less, and refusals that were none
    [InlineData("Candidates requiring sponsorship are excluded from consideration.")]
    [InlineData("Sponsorship is out of the question, even for exceptional candidates.")]
    [InlineData("Sponsorship unfortunately cannot be offered for this role.")]
    [InlineData("This role does not come with sponsorship.")]
    [InlineData("You will provide technical leadership to the team Visa sponsorship is not available for this role")]
    [InlineData("Not included: relocation and visa sponsorship.")]
    [InlineData("Not included: visa sponsorship")]
    // More refusals
    [InlineData("We don't do visa sponsorship.")]
    [InlineData("We cannot help with sponsorship.")]
    [InlineData("Neither relocation nor visa sponsorship is offered.")]
    [InlineData("We do not have visa sponsorship available for this role.")]
    [InlineData("We do not have relocation and visa sponsorship available.")]
    [InlineData("We have never sponsored a visa.")]
    [InlineData("We are a licensed sponsor, but this role does not qualify for sponsorship.")]
    // Adversarial probes of every way to an offer. None of the UNKNOWN/POSSIBLE/REFUSAL lines may be read as an offer.
    [InlineData("We offer zero visa sponsorship.")]
    [InlineData("We offer relocation, not visa sponsorship.")]
    [InlineData("We offer relocation but not visa sponsorship.")]
    [InlineData("Visa sponsorship available: N")]
    [InlineData("Can sponsor: No")]
    [InlineData("Benefits\n- No visa sponsorship")]
    [InlineData("The following benefits are no longer available:\n- Visa sponsorship")]
    [InlineData("Benefits we cannot offer at the moment:\n- Visa sponsorship")]
    [InlineData("Benefits:\n✅ Pension\n❌ Visa sponsorship")]
    [InlineData("What we offer:\n- Visa sponsorship is not available")]
    [InlineData("We offer:\n- Relocation\nWe don't offer:\n- Visa sponsorship")]
    [InlineData("What we don't offer:\nWe are a small team and cannot offer everything.\nVisa sponsorship")]
    [InlineData("We don’t offer visa sponsorship.")]
    [InlineData("- Visa sponsorship: ✗")]
    [InlineData("Visa sponsorship available\nNo")]
    [InlineData("Benefit | Available\nVisa sponsorship | No")]
    [InlineData("<table><tr><th>Benefit</th><th>Available</th></tr><tr><td>Visa sponsorship</td><td>No</td></tr></table>")]
    [InlineData("✓ Visa sponsorship not available")]
    [InlineData("We are not able to sponsor visas, sorry.")]
    [InlineData("This role offers no visa sponsorship.")]
    [InlineData("This role does not include visa sponsorship.")]
    // The sentence after an offer
    [InlineData("We offer visa sponsorship. Just not for this role.")]
    [InlineData("We offer visa sponsorship. Not for this role, though.")]
    // Postings as sources give them: lists, tables, labels and questions in HTML
    [InlineData("<h3>Requirements</h3><ul><li>5 years of C#</li><li>Right to work in the UK (we are unable to sponsor visas)</li></ul>")]
    [InlineData("<h3>Please note</h3><p>We are not able to offer visa sponsorship for this role at this time.</p>")]
    [InlineData("<p><strong>Visa sponsorship:</strong> Unfortunately we cannot sponsor visas for this role.</p>")]
    [InlineData("<p>Sponsorship: This role is not eligible for visa sponsorship.</p>")]
    [InlineData("<h4>Do you offer visa sponsorship?</h4><p>Unfortunately not at the moment.</p>")]
    [InlineData("Sponsorship: Not available (UK right to work required)")]
    // Wordings of refusals and offers that postings in the US and the UK use
    [InlineData("Applicants must be authorized to work for any employer in the U.S. We are unable to sponsor or take over sponsorship of an employment Visa at this time.")]
    [InlineData("Sponsorship for employment visa status is not available for this position.")]
    [InlineData("We are unable to offer employment-based visa sponsorship for this position, now or in the future.")]
    [InlineData("Must be legally authorized to work in the United States without the need for employer sponsorship, now or at any time in the future.")]
    [InlineData("We do not offer sponsorship for this role, unfortunately.")]
    [InlineData("Candidates must already have the right to work in the UK; unfortunately we can't offer sponsorship.")]
    // A second round of wordings that try every way to an offer
    [InlineData("We are not, at this stage, in a position to offer visa sponsorship.")]
    [InlineData("Sponsorship of visas is not something we do.")]
    [InlineData("We do not, and cannot, sponsor visas.")]
    [InlineData("No, we do not sponsor visas.")]
    [InlineData("Not on offer\nVisa sponsorship")]
    [InlineData("What you won't get\n- Visa sponsorship")]
    [InlineData("We offer:\n- Visa sponsorship (unfortunately not for this role)")]
    [InlineData("Visa sponsorship offered? No")]
    [InlineData("Sponsorship: none")]
    [InlineData("Sponsorship - not provided")]
    [InlineData("Unfortunately, we are unable to consider applicants who require sponsorship.")]
    [InlineData("We are not currently offering visa sponsorship.")]
    [InlineData("Visa sponsorship isn't available.")]
    [InlineData("At this time, we're not sponsoring.")]
    [InlineData("Sponsorship is, unfortunately, not something we can offer.")]
    [InlineData("Visa sponsorship is, sadly, unavailable.")]
    [InlineData("Visa sponsorship, sadly, is not on the table.")]
    [InlineData("We stopped offering visa sponsorship in 2024.")]
    [InlineData("We do sponsor visas, just not for this role.")]
    [InlineData("We sponsor visas - just not for this one.")]
    [InlineData("We offer visa sponsorship for roles other than this one.")]
    [InlineData("Visa sponsorship is available for all roles except this one.")]
    [InlineData("We sponsor visas for every role but this one.")]
    [InlineData("Contrary to rumours, we do not offer visa sponsorship.")]
    [InlineData("We almost never sponsor visas.")]
    [InlineData("We no longer sponsor visas.")]
    [InlineData("We sponsor zero visas.")]
    [InlineData("We sponsor no visas.")]
    [InlineData("We will sponsor neither visas nor relocation.")]
    [InlineData("Benefits: we don't do visa sponsorship, but we do pay well.")]
    // A statement beside another
    [InlineData("You do not get relocation and visa sponsorship for this role is not available.")]
    // The sentence after a statement: what takes it back, what takes some of it back, and what says something else
    [InlineData("We offer visa sponsorship. This role cannot offer it, though.")]
    [InlineData("We offer visa sponsorship for some roles. This role is not one of those roles.")]
    [InlineData("We offer visa sponsorship for some roles. This role does not come with one.")]
    [InlineData("We offer visa sponsorship for some roles. Sadly, this role does not have any.")]
    [InlineData("Visa sponsorship is available for some roles. This is not one of them.")]
    [InlineData("We offer visa sponsorship. Not for this role, sadly.")]
    [InlineData("We offer visa sponsorship for some roles. This role is not eligible for it.")]
    // A long list of things
    [InlineData("We cannot offer relocation, remote work, a company car, private medical insurance, gym membership, stock options and visa sponsorship.")]
    // Headings: what a line begins with, whom it speaks to, and what it is about
    [InlineData("Exclusions:\n- Visa sponsorship\n- Relocation")]
    [InlineData("Not part of the package:\n- Visa sponsorship")]
    [InlineData("What we don't offer:\n- Benefits: visa sponsorship")]
    [InlineData("What we don't offer:\nBenefits • Visa sponsorship • Pension")]
    [InlineData("What we don't offer:\n- Sponsorship of work visas\n- A company car")]
    // Labels and values
    [InlineData("Will sponsor visas: No")]
    // Refusals, and what only looks like one
    [InlineData("Our payments team cannot offer sponsorship for this role.")]
    [InlineData("No visa support is provided for this role.")]
    [InlineData("This role comes without immigration assistance.")]
    [InlineData("Visa sponsorship has been discontinued.")]
    [InlineData("Sponsorship for this role was withdrawn.")]
    [InlineData("You will provide technical leadership to our growing platform team and sponsorship for this role is not available.")]
    [InlineData("We do not offer extras incl. Visa sponsorship.")]
    // Taken back for this role in the same sentence
    [InlineData("We offer visa sponsorship, but this role is excluded.")]
    [InlineData("We offer visa sponsorship, but this role is not included.")]
    [InlineData("Visa sponsorship is available, though sadly this particular role is not eligible.")]
    [InlineData("We offer visa sponsorship (unavailable for this role).")]
    [InlineData("We sponsor visas, but this contract role is not eligible.")]
    [InlineData("Visa sponsorship is available for most roles, but this one isn't eligible.")]
    // Taken back or restricted by the next sentence, line or cell
    [InlineData("We sponsor visas for many roles. This isn't one of them.")]
    [InlineData("We offer visa sponsorship. This role unfortunately does not qualify.")]
    [InlineData("We offer visa sponsorship. This particular role is not eligible.")]
    [InlineData("We offer visa sponsorship. That doesn't include this role.")]
    [InlineData("We offer visa sponsorship. This role is excluded.")]
    // A mark that is not a tick, text that is struck out, a picture in place of a value
    [InlineData("Benefits:\n✓ Pension\n✕ Visa sponsorship")]
    [InlineData("<h3>Benefits</h3><table><tr><td>Pension</td><td><img alt=\"yes\" src=\"t.png\"></td></tr><tr><td>Visa sponsorship</td><td><img alt=\"no\" src=\"c.png\"></td></tr></table>")]
    // A statement that the gate for other kinds of sponsorship used to hide
    [InlineData("We are unable to offer sponsorship for the Marketing Manager position.")]
    [InlineData("Work visas are not sponsored by the company.")]
    // Common wordings that were not read
    [InlineData("Q: Do you offer visa sponsorship?\nA: No.")]
    [InlineData("Please only apply if you have the right to work in the UK and do not require sponsorship.")]
    [InlineData("The University is a licensed sponsor; however, this role does not meet the minimum salary and skill requirements for Skilled Worker sponsorship.")]
    // A title
    [InlineData("EU citizens who do not need sponsorship are welcome to apply; we cannot sponsor anyone else.")]
    [InlineData("We do not offer visa sponsorship.\nJava/Kotlin/Spring/AWS/Docker/Kubernetes/Terraform/Kafka/PostgreSQL/Redis/Elasticsearch/Jenkins/Git/Jira/Scrum/Kanban/CI/CD, visa sponsorship, relocation (Berlin)")]
    // Review 3: each of these rests on one rule (they keep the mutation check honest)
    [InlineData("Relocation is covered. Visa sponsorship is not.")]
    // A value that says no, on the line after its label or beside it.
    [InlineData("Visa sponsorship\nNot available")]
    [InlineData("Visa sponsorship\nNot offered")]
    [InlineData("Visa sponsorship\nNot provided")]
    [InlineData("Visa sponsorship\nNot possible")]
    [InlineData("Visa sponsorship\nNot included")]
    [InlineData("Visa sponsorship | Not applicable")]
    [InlineData("Visa sponsorship: not yet")]
    [InlineData("Sponsorship available: not yet")]
    public void ARefusal_IsReadAsExplicitlyNotAvailable_AndNeverAsAnOffer(string description)
    {
        var evidence = Read(description);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.True(evidence.SaysNotAvailable());
        Assert.NotNull(evidence.Snippet);
    }

    [Theory]
    // What is said afterwards about something else does not take the offer back.
    [InlineData("Sponsorship is available for nationals of countries that do not need an ATAS certificate.")]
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
    // Issue 4: questions, conditions and "only"
    [InlineData("Visa sponsorship is only available to candidates who are already in the UK.")]
    [InlineData("We can only offer sponsorship to candidates already holding a Skilled Worker visa.")]
    [InlineData("Visa sponsorship is available for certain positions.")]
    // Issue 10: refusals that were read as less, and refusals that were none
    [InlineData("Visa sponsorship is not guaranteed.")]
    // Offered to some, or under a condition
    [InlineData("If the business case is approved, we offer visa sponsorship.")]
    [InlineData("We usually offer visa sponsorship.")]
    [InlineData("Visa sponsorship: Yes, for senior roles only")]
    [InlineData("Visa sponsorship is available, but only for senior roles.")]
    [InlineData("We sponsor visas for senior roles only.")]
    // Adversarial probes of every way to an offer. None of the UNKNOWN/POSSIBLE/REFUSAL lines may be read as an offer.
    [InlineData("Visa sponsorship is available in name only.")]
    [InlineData("Visa sponsorship is available elsewhere.")]
    [InlineData("Visa sponsorship is available for other roles.")]
    [InlineData("Visa sponsorship will be available once we obtain our licence.")]
    [InlineData("Visa sponsorship is available if you qualify.")]
    [InlineData("We sponsor visas after probation.")]
    [InlineData("We are able to sponsor visas from 2027.")]
    [InlineData("We sponsor your visa renewal if you pay the fees.")]
    [InlineData("Visa sponsorship: Available upon request")]
    [InlineData("What we offer:\n- Visa sponsorship (subject to eligibility)")]
    [InlineData("Subject to approval, we sponsor visas.")]
    [InlineData("Visa sponsorship is sometimes available.")]
    [InlineData("You may be eligible for visa sponsorship.")]
    [InlineData("All employees are eligible for visa sponsorship after two years.")]
    // The sentence after an offer
    [InlineData("We offer visa sponsorship. However, this does not apply to contract roles.")]
    [InlineData("We offer visa sponsorship. This excludes interns.")]
    [InlineData("We sponsor visas, except for contractors.")]
    // A job whose work is sponsorship, and lines that name duties
    [InlineData("Benefits:\n- Visa sponsorship for senior roles only")]
    // More that must not be read as a refusal or an offer
    [InlineData("We offer visa sponsorship only for senior roles.")]
    // Postings as sources give them: lists, tables, labels and questions in HTML
    [InlineData("<h3>Benefits</h3><ul><li>Pension</li></ul><h3>Visa sponsorship</h3><p>We are happy to support visa applications for the right candidate.</p>")]
    [InlineData("<h4>Do you offer visa sponsorship?</h4><p>Yes, we sponsor Skilled Worker visas for all engineering roles.</p>")]
    // Wordings of refusals and offers that postings in the US and the UK use
    [InlineData("My client is able to provide sponsorship for the right candidate.")]
    [InlineData("Sponsorship available for exceptional candidates")]
    // A second round of wordings that try every way to an offer
    [InlineData("Whether or not visa sponsorship is available depends on the role.")]
    [InlineData("We sponsor visas where the role qualifies.")]
    [InlineData("We sponsor visas in countries where we have an entity.")]
    [InlineData("We sponsor visas in some cases.")]
    [InlineData("We sponsor visas. Terms apply.")]
    [InlineData("We are happy to discuss visa sponsorship.")]
    [InlineData("We could sponsor visas if the law changed.")]
    [InlineData("Visa sponsorship is available (subject to status).")]
    [InlineData("We offer visa sponsorship in exceptional circumstances only.")]
    [InlineData("We are a sponsor-licensed employer.")]
    // A statement beside another
    [InlineData("Visa sponsorship for certain roles is available.")]
    // The sentence after a statement: what takes it back, what takes some of it back, and what says something else
    [InlineData("We offer visa sponsorship. This is only available to senior engineers.")]
    [InlineData("We offer visa sponsorship. This depends on the role.")]
    [InlineData("We offer visa sponsorship. This is not guaranteed.")]
    [InlineData("We offer visa sponsorship. This is subject to approval.")]
    [InlineData("We offer visa sponsorship. This applies to permanent roles only.")]
    [InlineData("We offer visa sponsorship. However, not all roles qualify.")]
    [InlineData("We offer visa sponsorship. Conditions apply.")]
    [InlineData("We offer visa sponsorship. It is not available in every office.")]
    [InlineData("We offer visa sponsorship. This may vary by location.")]
    [InlineData("We sponsor visas (terms apply).")]
    [InlineData("Visa sponsorship is available - conditions apply.")]
    [InlineData("Visa sponsorship available (T&Cs apply).")]
    [InlineData("We offer visa sponsorship; restrictions apply.")]
    [InlineData("We offer visa sponsorship. Eligibility criteria apply.")]
    [InlineData("We offer visa sponsorship. Some restrictions may apply.")]
    [InlineData("We offer visa sponsorship. This only applies to full-time roles.")]
    [InlineData("Visa sponsorship: Yes (conditions apply)")]
    [InlineData("Please ask about visa sponsorship. Sponsorship may be available for this role.")]
    // A statement and what restricts it or takes it back later in the sentence
    [InlineData("Visa sponsorship is available, limited to senior roles.")]
    [InlineData("We offer visa sponsorship, unfortunately only for senior roles.")]
    [InlineData("We sponsor visas and only hire in Germany.")]
    // Where a clause begins
    [InlineData("They say visa sponsorship is available, and we only sponsor visas for senior roles.")]
    // Headings: what a line begins with, whom it speaks to, and what it is about
    [InlineData("Benefits:\n- Visa sponsorship for engineers once they have passed probation")]
    // Labels and values
    [InlineData("Visa sponsorship (case-by-case)")]
    [InlineData("Visa sponsorship: Yes, subject to approval")]
    // Refusals, and what only looks like one
    [InlineData("We hold a sponsor licence and also sponsor local events.")]
    // More of the same kinds
    [InlineData("We sponsor visas for a few roles each year.")]
    // A condition, a restriction or a frequency before the statement
    [InlineData("For certain positions, visa sponsorship is available.")]
    [InlineData("For other roles, we offer visa sponsorship.")]
    [InlineData("Once our sponsor licence is approved, we will sponsor visas.")]
    [InlineData("After your probation period, we offer visa sponsorship.")]
    [InlineData("Senior hires only - visa sponsorship available.")]
    [InlineData("Occasionally, we sponsor visas.")]
    // Taken back or restricted by the next sentence, line or cell
    [InlineData("We offer visa sponsorship. Only for senior roles.")]
    [InlineData("<table><tr><th>Benefit</th><th>Available</th><th>Notes</th></tr><tr><td>Visa sponsorship</td><td>Yes</td><td>Senior roles only</td></tr></table>")]
    [InlineData("Visa sponsorship available*\n*Not for contract roles")]
    // A restriction, a condition or a doubt after the statement, in words that are on no list
    [InlineData("Visa sponsorship is available under certain conditions.")]
    [InlineData("Visa sponsorship is available for a limited number of positions.")]
    [InlineData("Visa sponsorship is available at the company's discretion.")]
    [InlineData("Visa sponsorship is available following a successful probation period.")]
    // A heading that hedges or restricts
    [InlineData("Benefits may include:\n- Pension\n- Visa sponsorship")]
    [InlineData("Benefits for senior hires only:\n- Visa sponsorship")]
    [InlineData("Benefits (depending on location):\n- Visa sponsorship")]
    [InlineData("Benefits (US only): visa sponsorship")]
    // A value that goes on, or asks
    [InlineData("Visa sponsorship: Yes (senior roles)")]
    [InlineData("Visa sponsorship: Available for candidates already in the UK")]
    // "Sponsorship ... not" that does not say whether it is offered
    [InlineData("Visa sponsorship cannot be guaranteed.")]
    [InlineData("Visa sponsorship is not off the table.")]
    // A refusal that is hedged, is for others, or has an exception
    [InlineData("Visa sponsorship: No (unless exceptional)")]
    // A negated verb that does not reach the sponsorship
    [InlineData("We do not offer remote work, and visa sponsorship may be available for the right candidate.")]
    // "Whether or not", and a negation that is itself negated
    [InlineData("We decide whether or not to sponsor on a case-by-case basis.")]
    // Review 3: each of these rests on one rule (they keep the mutation check honest)
    [InlineData("Benefits may include:\n- Visa sponsorship is available")]
    [InlineData("Benefits after probation:\n- Visa sponsorship")]
    [InlineData("Benefits may include\nVisa sponsorship\nPension")]
    [InlineData("We sponsor visas for candidates who meet the salary threshold.")]
    [InlineData("We sponsor visas for all roles, interns excluded.")]
    // A condition at the start of the sentence, with something else between it and the statement.
    [InlineData("If you join us from abroad, don't worry, we sponsor your visa.")]
    [InlineData("If you join us from abroad, good news: we sponsor your visa.")]
    // When it will be so, set before the statement.
    [InlineData("From 2027, we will sponsor visas.")]
    [InlineData("Next year, we will sponsor visas.")]
    [InlineData("In the future, we will offer visa sponsorship.")]
    [InlineData("In future, visa sponsorship will be available.")]
    [InlineData("Soon, we will sponsor visas.")]
    [InlineData("Eventually, we will sponsor visas.")]
    [InlineData("One day, we will sponsor visas.")]
    [InlineData("On request, we sponsor visas.")]
    [InlineData("Upon request, visa sponsorship is available.")]
    // For whom, set before the statement.
    [InlineData("For a few roles, we sponsor visas.")]
    [InlineData("In special cases, we sponsor visas.")]
    [InlineData("In individual cases, visa sponsorship is available.")]
    [InlineData("For limited positions, we offer visa sponsorship.")]
    [InlineData("With few exceptions, we sponsor visas.")]
    // The same in an item under a heading that says what is offered.
    [InlineData("Benefits\n- Visa sponsorship for a few roles")]
    [InlineData("Benefits\n- Visa sponsorship for individual roles")]
    [InlineData("Benefits\n- Visa sponsorship for rare skills")]
    [InlineData("Benefits\n- Visa sponsorship for special cases")]
    [InlineData("Benefits\n- Visa sponsorship for limited roles")]
    [InlineData("Benefits\n- Visa sponsorship for few roles")]
    // A yes that goes on with a condition is a yes for some: possible, where it was read as unclear before.
    [InlineData("Visa sponsorship: Yes, if eligible")]
    [InlineData("Visa sponsorship: Yes (depends on the role)")]
    [InlineData("Visa sponsorship: Yes, unless you are a contractor")]
    public void AHedgedOrRestrictedStatement_OrHelpWithAVisa_IsReadAsPossibleOrConsidered(string description)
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
    [InlineData("Don't worry about visa sponsorship during the interview.")]
    [InlineData("Visa sponsorship, relocation and bonuses are things we stopped offering, and nothing replaced them.")]
    // not an offer. Reading an offer as unclear costs little; reading a refusal as an offer does not.
    [InlineData("Visa sponsorship is unlikely to be available.")]
    [InlineData("We rarely sponsor visas.")]
    [InlineData("We sponsor visas for no one.")]
    [InlineData("Visa sponsorship is available, though not for contractors.")]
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
    [InlineData("We may consider sponsorship, though not for contractors.")]
    // A later clause that turns and negates sponsoring itself takes the statement back.
    [InlineData("We offer visa sponsorship, although we are not a licensed sponsor.")]
    [InlineData("Visa sponsorship is available, though we are not yet a licensed sponsor.")]
    // Issue 2: a bare item or label is not an offer by default
    [InlineData("Screening questions:\n- Right to work\n- Visa sponsorship")]
    [InlineData("We are hiring engineers.\n- Visa sponsorship\n- Pension")]
    [InlineData("Things to know\n- Visa sponsorship")]
    // Issue 3: a value after words that stand between "sponsorship" and the colon
    [InlineData("Sponsorship required: Yes")]
    [InlineData("Sponsorship required: No")]
    [InlineData("Requires sponsorship: No")]
    [InlineData("Information on visa sponsorship: Not available")]
    [InlineData("Currently holding a sponsored visa: No")]
    // Issue 4: questions, conditions and "only"
    [InlineData("Please ask your recruiter whether visa sponsorship is available for this role.")]
    [InlineData("Please contact us to find out if visa sponsorship is available for this position.")]
    [InlineData("If sponsorship is available, it will be confirmed at offer stage.")]
    [InlineData("We will let you know if we can sponsor your visa.")]
    [InlineData("Do you sponsor visas")]
    [InlineData("Does Contoso sponsor visas")]
    [InlineData("Is visa sponsorship available for this position")]
    [InlineData("Do you require visa sponsorship? Yes")]
    [InlineData("Will you now or in the future require sponsorship?\nYes\nNo")]
    [InlineData("Visa sponsorship\nYes\nNo")]
    // Issue 5: sentences about something else
    [InlineData("Work Authorization and Sponsorship")]
    [InlineData("Candidates with questions about visa sponsorship can contact HR.")]
    [InlineData("We ask all candidates about work authorization and sponsorship.")]
    [InlineData("More information about visa sponsorship is available at gov.uk.")]
    [InlineData("If you are currently on a sponsored visa, please let us know.")]
    [InlineData("Experience with visa sponsorship (Skilled Worker) and right to work checks.")]
    // Issue 10: refusals that were read as less, and refusals that were none
    [InlineData("Candidates must be eligible to work in the US with or without sponsorship.")]
    [InlineData("Our benefits include visa sponsorship (not available for contractors).")]
    // Words that look like an offer and are none
    [InlineData("Germany offers visa sponsorship for skilled workers.")]
    [InlineData("Whoever sponsors your visa must keep records.")]
    [InlineData("We don't believe, however, visa sponsorship is available.")]
    [InlineData("We cannot confirm that, for this role, visa sponsorship is available.")]
    [InlineData("We do not know whether, in your case, visa sponsorship is available.")]
    [InlineData("It is not true that we sponsor visas.")]
    [InlineData("I don't think we sponsor visas.")]
    [InlineData("Guidance on tax and visa sponsorship is provided by our partner.")]
    [InlineData("Visa sponsorship information is available on request.")]
    [InlineData("We offer visa sponsorship guidance.")]
    [InlineData("We offer advice on visa sponsorship.")]
    [InlineData("We offer an alternative to visa sponsorship.")]
    [InlineData("The role includes visa sponsorship and payroll administration.")]
    [InlineData("Responsibilities include:\n- Visa sponsorship\n- Payroll")]
    [InlineData("Requirements:\n- Visa sponsorship")]
    [InlineData("Although visa sponsorship is available, it is rarely granted.")]
    [InlineData("C#, Azure, visa sponsorship.")]
    [InlineData("We rarely, if ever, sponsor visas.")]
    [InlineData("Salary 60k. Sponsorship. Relocation.")]
    [InlineData("You will handle visa sponsorship applications for new hires.")]
    [InlineData("You must be eligible for visa sponsorship.")]
    [InlineData("We sponsor visas - not many companies do.")]
    [InlineData("Visa sponsorship is something we are looking into.")]
    [InlineData("We have no plans to sponsor visas.")]
    [InlineData("You will manage relocation and visa sponsorship provided by third parties.")]
    [InlineData("Our FAQ explains whether we sponsor visas.")]
    [InlineData("What we offer:\n- Help with visa sponsorship questions")]
    [InlineData("We cannot, for regulatory reasons that apply to this entity, offer visa sponsorship.")]
    // Adversarial probes of every way to an offer. None of the UNKNOWN/POSSIBLE/REFUSAL lines may be read as an offer.
    [InlineData("Nobody here would say that visa sponsorship is available.")]
    [InlineData("Visa sponsorship is available? No.")]
    [InlineData("Sadly visa sponsorship is available only in theory.")]
    [InlineData("Visa sponsorship is available at other companies, not here.")]
    [InlineData("Visa sponsorship was available last year.")]
    [InlineData("We offer visa sponsorship to no one.")]
    [InlineData("We offer visa sponsorship in theory but have never done it.")]
    [InlineData("We offer little visa sponsorship.")]
    [InlineData("We do offer, albeit rarely, visa sponsorship.")]
    [InlineData("Our team handles visa sponsorship for clients.")]
    [InlineData("We support visa sponsorship applications.")]
    [InlineData("We sponsor visas for nobody.")]
    [InlineData("We will not hesitate to sponsor visas.")]
    [InlineData("Visa sponsorship: Yes/No")]
    [InlineData("Visa sponsorship available: TBC")]
    [InlineData("Visa sponsorship offered: see below")]
    [InlineData("Benefits of working here include our culture.\nVisa sponsorship")]
    [InlineData("Our benefits are not negotiable:\n- Visa sponsorship")]
    [InlineData("Compensation questions:\n- Visa sponsorship")]
    [InlineData("What we don't offer:\nWe are a licensed sponsor and visa sponsorship is available for this role.")]
    [InlineData("Visa sponsorship is available to those who qualify, although most roles do not.")]
    [InlineData("Unfortunately we are no longer able to say that visa sponsorship is available.")]
    [InlineData("If you are lucky we offer visa sponsorship.")]
    [InlineData("Visa sponsorship is rarely available.")]
    [InlineData("Little visa sponsorship is available.")]
    [InlineData("Visa sponsorship is not only available but encouraged.")]
    [InlineData("We offered visa sponsorship last year.")]
    [InlineData("We have sponsored visas in the past.")]
    [InlineData("We will soon offer visa sponsorship.")]
    [InlineData("We are planning to offer visa sponsorship.")]
    [InlineData("We hope to sponsor visas next year.")]
    [InlineData("Your employer must offer visa sponsorship.")]
    [InlineData("Your current employer offers visa sponsorship.")]
    [InlineData("Many companies offer visa sponsorship.")]
    [InlineData("Another company offers visa sponsorship.")]
    [InlineData("No company offers visa sponsorship here.")]
    [InlineData("You will need visa sponsorship.")]
    [InlineData("You can get visa sponsorship elsewhere.")]
    [InlineData("You will receive visa sponsorship information.")]
    [InlineData("If you currently receive visa sponsorship, tell us.")]
    [InlineData("Find out if you are eligible for visa sponsorship.")]
    [InlineData("Sponsorship\nNot required")]
    [InlineData("We include visa sponsorship advice in our onboarding.")]
    [InlineData("It's unlikely that we can sponsor visas.")]
    [InlineData("We might not sponsor visas this year.")]
    [InlineData("Roles where visa sponsorship is available are marked below.")]
    [InlineData("Not every role comes with visa sponsorship.")]
    [InlineData("Few of our roles offer visa sponsorship.")]
    // A job whose work is sponsorship, and lines that name duties
    [InlineData("Benefits administration duties:\n- Visa sponsorship")]
    [InlineData("Knowledge of pension schemes, bonus plans, visa sponsorship and payroll.")]
    [InlineData("Pension, visa sponsorship, relocation.")]
    [InlineData("Topics: pension, bonus, visa sponsorship")]
    [InlineData("Things to know:\n- Competitive salary, pension, visa sponsorship")]
    // Sponsorship of another kind, where no visa is named
    [InlineData("We offer sponsorship for ACCA.")]
    [InlineData("Sponsorship is available for professional qualifications.")]
    // More that must not be read as a refusal or an offer
    [InlineData("There are no visa sponsorship fees for employees.")]
    [InlineData("We cannot sponsor every candidate.")]
    [InlineData("We may not be able to sponsor visas.")]
    // Postings as sources give them: lists, tables, labels and questions in HTML
    [InlineData("<h4>Do you offer visa sponsorship?</h4><p>We do for senior roles.</p>")]
    [InlineData("What we offer Competitive salary Visa sponsorship 25 days holiday")]
    [InlineData("Benefits: Competitive salary Visa sponsorship Pension")]
    // Wordings of refusals and offers that postings in the US and the UK use
    [InlineData("We work with agencies and sponsors of visas.")]
    [InlineData("We do not hire contractors and sponsor visas.")]
    [InlineData("We may relocate you and sponsor your visa.")]
    [InlineData("We do not discriminate on the basis of race, religion or immigration status.")]
    // A second round of wordings that try every way to an offer
    [InlineData("We can't currently, or in the near future, sponsor visas.")]
    [InlineData("Neither we nor our clients sponsor visas.")]
    [InlineData("Sorry, no:\n- Visa sponsorship")]
    [InlineData("Can you sponsor my visa? Unfortunately we can't.")]
    [InlineData("Will you sponsor my visa? Yes, we will.")]
    [InlineData("Wondering if we sponsor visas? We do.")]
    [InlineData("Our visa sponsorship policy is available on the intranet.")]
    [InlineData("We offer visa sponsorship workshops for HR teams.")]
    [InlineData("We provide support with visa sponsorship applications.")]
    [InlineData("Sponsorship is available for our annual hackathon.")]
    [InlineData("Sponsorship is available to help you study.")]
    [InlineData("Candidates who currently hold visa sponsorship from another employer are welcome to apply.")]
    [InlineData("Our client, a sponsor of the Skilled Worker route, is hiring.")]
    [InlineData("No sponsorship needed for EU citizens.")]
    [InlineData("We do not charge for visa sponsorship.")]
    [InlineData("Don't let visa sponsorship worries stop you from applying.")]
    [InlineData("We never say no to visa sponsorship.")]
    [InlineData("There is no limit on visa sponsorship.")]
    [InlineData("You do not need sponsorship to apply.")]
    [InlineData("Unfortunately visa sponsorship is available only to nobody.")]
    [InlineData("We sponsor visas?")]
    [InlineData("We wish we could offer visa sponsorship.")]
    [InlineData("We would love to offer visa sponsorship but cannot.")]
    [InlineData("If only we could sponsor visas.")]
    [InlineData("We offer visa sponsorship? Not anymore.")]
    [InlineData("Sponsorship is something we offer.")]
    [InlineData("Sponsorship is something we used to offer.")]
    [InlineData("The company that acquires us offers visa sponsorship.")]
    [InlineData("Our parent company offers visa sponsorship.")]
    [InlineData("Our competitors offer visa sponsorship; we focus on local talent.")]
    [InlineData("They say we offer visa sponsorship.")]
    [InlineData("It is a myth that we sponsor visas.")]
    [InlineData("We sponsor visas as rarely as possible.")]
    [InlineData("We hardly ever offer visa sponsorship.")]
    [InlineData("Visa sponsorship: we'll talk about it at interview.")]
    [InlineData("Visa sponsorship: ask us")]
    [InlineData("Visa sponsorship - TBD")]
    [InlineData("Benefits: none of the following: visa sponsorship, relocation.")]
    // Sponsorship "for" something, where no visa is named
    [InlineData("Sponsorship is available for staff training.")]
    [InlineData("We offer sponsorship for employee development.")]
    [InlineData("Sponsorship is available for candidate assessment days.")]
    // A question without its mark
    [InlineData("Is visa sponsorship possible")]
    [InlineData("Do you need visa support to work in Germany")]
    // Conditions and preferences beside "without sponsorship"
    [InlineData("Ideally you can work in the UK without sponsorship.")]
    [InlineData("Candidates who can work without sponsorship are preferred.")]
    // Items of a list
    [InlineData("What we offer:\n- Visa sponsorship for roles that cannot be filled locally")]
    [InlineData("What we offer:\n- Visa sponsorship and relocation (TBC)")]
    [InlineData("Engineering role in Berlin, visa sponsorship")]
    // Headings: a question that names what is offered, a line that has the reader choose, a sentence before a list
    [InlineData("Which of these benefits matter to you?\n- Visa sponsorship\n- Relocation")]
    [InlineData("What benefits are you looking for?\n- Visa sponsorship")]
    [InlineData("Tell us which benefits you need:\n- Visa sponsorship\n- Relocation")]
    [InlineData("Preferred benefits:\n- Visa sponsorship")]
    [InlineData("You will work on our benefits platform.\n- Visa sponsorship\n- Payroll")]
    [InlineData("What we don't offer:\n- Company car\nOur office is in Berlin and we work in a hybrid way.\n- Visa sponsorship\n- Pension")]
    // Help with a visa
    [InlineData("Please ask your recruiter whether visa support is offered.")]
    [InlineData("We provide visa support, but not for contractors.")]
    // A label whose value goes on
    [InlineData("Visa sponsorship: Available, but not for contractors")]
    // A statement beside another
    [InlineData("It is not true that we are growing and we sponsor visas.")]
    [InlineData("We are growing and people say we sponsor visas.")]
    [InlineData("We do not offer relocation and visa sponsorship is available.")]
    [InlineData("Great team and visa sponsorship available.")]
    [InlineData("Roles where relocation and visa sponsorship are available are marked below.")]
    [InlineData("Roles where relocation assistance and visa sponsorship are available are marked below.")]
    [InlineData("Visa sponsorship for nobody is available.")]
    [InlineData("We sponsor visas but not for interns.")]
    // The sentence after a statement: what takes it back, what takes some of it back, and what says something else
    [InlineData("Ask us about visa sponsorship. This does not apply to contract roles.")]
    // A statement and what restricts it or takes it back later in the sentence
    [InlineData("We sponsor visas (currently paused).")]
    [InlineData("We sponsor visas, although this is rare.")]
    [InlineData("We sponsor visas, although this is currently paused.")]
    [InlineData("Visa sponsorship is available in rare cases.")]
    [InlineData("We sponsor visas rarely.")]
    [InlineData("We offer visa sponsorship for engineers who join our platform team in Berlin or Munich or in one of our other European development centres and who bring the experience that we describe in the section about requirements further down in this posting, but not for contractors.")]
    [InlineData("Please ask your recruiter whether, for the role you are applying to and for the country that you would be working in once you have joined our growing platform engineering organisation here in Berlin or in Munich or in another of our offices, visa sponsorship is available.")]
    [InlineData("To be confirmed, but we sponsor visas.")]
    // Where a clause begins
    [InlineData("We cannot, for reasons that have to do with our size, consider visa sponsorship.")]
    [InlineData("We cannot say that, of course, visa sponsorship is available.")]
    // Headings: what a line begins with, whom it speaks to, and what it is about
    [InlineData("Send your CV and current compensation with the subject line: visa sponsorship")]
    [InlineData("Current package:\n- Visa sponsorship\n- Pension")]
    [InlineData("Compensation expectations:\n- Visa sponsorship\n- Relocation")]
    [InlineData("Our package for clients includes: visa sponsorship, payroll and relocation")]
    [InlineData("You will manage our benefits\n- Visa sponsorship\n- Payroll")]
    [InlineData("Let us know the benefits you want:\n- Visa sponsorship\n- Relocation")]
    [InlineData("Perks we should add?\n- Visa sponsorship\n- Pension")]
    [InlineData("What do we offer that others don't?\n- Visa sponsorship\n- Pension")]
    [InlineData("We do not offer remote work, but here is what you get:\n- Visa sponsorship\n- Pension")]
    [InlineData("Benefits (N/A for contractors):\n- Visa sponsorship\n- Pension")]
    [InlineData("- We offer great benefits.\n- Visa sponsorship")]
    [InlineData("We offer a great package. Visa sponsorship. Pension.")]
    [InlineData("- What we offer • Visa sponsorship • Pension")]
    [InlineData("Benefits\nPension\nOur office is in Berlin and we work in a hybrid way with two days at home.\nVisa sponsorship")]
    [InlineData("What we don't do:\n- Say no to visa sponsorship")]
    [InlineData("Things about sponsorship we cannot provide: legal advice")]
    [InlineData("Benefits:\n- You pay for relocation, visa sponsorship, and flights yourself")]
    [InlineData("Benefits:\n- Visa sponsorship for new hires ❌ Company car ✅")]
    [InlineData("Visa sponsorship for staff, a pension and a bonus are what our competitors promise.")]
    [InlineData("Visa sponsorship\nNo. 5 on our list of perks")]
    // Labels and values
    [InlineData("Visa sponsorship: Available (to be confirmed)")]
    [InlineData("Visa sponsorship: no problem.")]
    // Refusals, and what only looks like one
    [InlineData("You are not eligible for relocation but visa sponsorship is offered.")]
    [InlineData("Visa sponsorship fees are not covered by the company.")]
    [InlineData("You might need sponsorship for this role.")]
    [InlineData("We cover no visa costs.")]
    [InlineData("Need visa support? Talk to our people team.")]
    [InlineData("Our sponsor licence is currently suspended.")]
    // Words that have the shape of an offer
    [InlineData("We support employees seeking visa sponsorship.")]
    [InlineData("We offer software that visa sponsorship and immigration teams use every day.")]
    [InlineData("We offer a relocation bonus instead of visa sponsorship.")]
    [InlineData("We will sponsor the right person.")]
    [InlineData("We can sponsor up to two conference trips per year.")]
    [InlineData("Our main competitor pays more and offers visa sponsorship.")]
    [InlineData("Sponsorship for your driving licence is available.")]
    [InlineData("We offer relocation and, details tbc, visa sponsorship.")]
    [InlineData("Countries in which relocation and visa sponsorship are available are listed below.")]
    [InlineData("A summary of the salary and visa sponsorship is provided below.")]
    // More of the same kinds
    [InlineData("We rarely hire from abroad and sponsor visas.")]
    [InlineData("We have never, at any time, considered visa sponsorship.")]
    [InlineData("Visa sponsorship for employees (✅ after probation)")]
    // A comma after a word that cannot end a clause does not begin another one
    [InlineData("We do not think that, we offer visa sponsorship.")]
    [InlineData("It is not true that, we sponsor visas.")]
    [InlineData("We never said that, visa sponsorship is available.")]
    [InlineData("We cannot, we sponsor visas.")]
    // An item that ends in a colon introduces the items after it
    [InlineData("- Things to note:\n- Visa sponsorship")]
    // A line right before a list is the heading of that list, and ends the heading before it
    [InlineData("What we offer\nPension\nGym\nYour tasks\n- Visa sponsorship\n- Payroll")]
    [InlineData("Benefits\nPension\nYou will manage\n- Visa sponsorship\n- Payroll")]
    [InlineData("Benefits\nPension\nGym membership\nResponsibilities\n- Visa sponsorship for clients\n- Payroll")]
    // A list mark on a line of its own belongs to the line after it
    [InlineData("Your tasks\n•\nVisa sponsorship\n•\nPayroll")]
    // A heading that has the reader choose or answer says nothing about what is offered
    [InlineData("Benefits you would prefer:\n- Visa sponsorship\n- Pension")]
    [InlineData("Perks which apply:\n- Visa sponsorship")]
    [InlineData("Benefits you want:\n- Visa sponsorship\n- Pension")]
    [InlineData("Benefits you need:\n- Visa sponsorship\n- Pension")]
    [InlineData("Benefits you require:\n- Visa sponsorship")]
    [InlineData("Benefits you would like:\n- Visa sponsorship")]
    [InlineData("Compensation and benefits you expect:\n- Visa sponsorship")]
    [InlineData("Benefits (please indicate):\n- Visa sponsorship\n- Pension")]
    [InlineData("Benefits, please state:\n- Visa sponsorship")]
    [InlineData("Benefits, please list:\n- Visa sponsorship")]
    [InlineData("Benefits (please specify):\n- Visa sponsorship")]
    [InlineData("Benefits - tell us more:\n- Visa sponsorship")]
    [InlineData("Benefits (let us know):\n- Visa sponsorship")]
    // A condition, a restriction or a frequency before the statement
    [InlineData("In rare cases, we offer visa sponsorship.")]
    // Taken back for this role in the same sentence
    [InlineData("We sponsor visas (currently unavailable).")]
    // Taken back or restricted by the next sentence, line or cell
    [InlineData("We sponsor visas. Not anymore.")]
    [InlineData("They offer visa sponsorship. We don't.")]
    // A restriction, a condition or a doubt after the statement, in words that are on no list
    [InlineData("Visa sponsorship is available (TBC).")]
    [InlineData("We offer visa sponsorship, to be confirmed.")]
    // What the employer sells
    [InlineData("We provide visa sponsorship for our customers' new hires in over 150 countries.")]
    [InlineData("Our offering includes visa sponsorship, payroll and compliance in more than 150 countries.")]
    [InlineData("What we offer businesses:\n- Global payroll\n- Visa sponsorship\n- Compliance")]
    // What the person hired does
    [InlineData("What you'll get up to:\n- Managing the office\n- Visa sponsorship and right to work checks")]
    // Plans and the past
    [InlineData("We are planning to get a sponsor licence and offer visa sponsorship.")]
    [InlineData("We are applying for a sponsor licence so we can sponsor visas.")]
    [InlineData("We hope to grow and offer visa sponsorship.")]
    [InlineData("We did offer visa sponsorship in the past.")]
    // A value that goes on, or asks
    [InlineData("Visa sponsorship: Included? Ask us")]
    [InlineData("Visa sponsorship: Yes?")]
    // A mark that is not a tick, text that is struck out, a picture in place of a value
    [InlineData("Benefits:\n☑ Pension\n☐ Visa sponsorship")]
    [InlineData("Benefits:\n- Pension\n- <s>Visa sponsorship</s>")]
    [InlineData("<h3>Benefits</h3><table><tr><td>Pension</td><td><img src=\"t.png\"></td></tr><tr><td>Visa sponsorship</td><td><img src=\"c.png\"></td></tr></table>")]
    // Information about it, and what others offer
    [InlineData("Visa sponsorship and relocation information is available on our careers page.")]
    [InlineData("Sponsorship and visa details are available below.")]
    [InlineData("Our competitors offer a pension, bonuses and visa sponsorship.")]
    [InlineData("Unlike us, they sponsor visas.")]
    // A sentence or an item that ends in a negation is no heading for the next line
    [InlineData("<p>Please note that relocation costs are not covered.</p><ul><li>Competitive salary</li><li>Visa sponsorship</li><li>25 days holiday</li></ul>")]
    // "Sponsorship ... not" that does not say whether it is offered
    [InlineData("Visa sponsorship will not be a problem.")]
    [InlineData("Requiring visa sponsorship will not affect your application.")]
    [InlineData("Applicants who require sponsorship will not be disadvantaged in the selection process.")]
    [InlineData("Your sponsorship status will not be shared with the hiring team.")]
    [InlineData("Visa sponsorship is standard here, remote work is not.")]
    // People who need none, said as a fact
    [InlineData("EU citizens do not need sponsorship.")]
    [InlineData("This role does not require sponsorship.")]
    // A refusal that is hedged, is for others, or has an exception
    [InlineData("This role may not be eligible for visa sponsorship.")]
    [InlineData("Some roles are not eligible for sponsorship.")]
    [InlineData("We do not sponsor visas for internships, but we do for permanent roles like this one.")]
    // A negated verb that does not reach the sponsorship
    [InlineData("We don't consider visa sponsorship an obstacle.")]
    [InlineData("The salary does not include a bonus, and sponsorship costs are covered by us.")]
    // "Whether or not", and a negation that is itself negated
    [InlineData("There's no reason we can't sponsor the right person.")]
    [InlineData("Candidates who require visa sponsorship are not excluded from applying.")]
    // Other meanings of the word
    [InlineData("We have no visa sponsorship limitations.")]
    // Read as possible without saying so
    [InlineData("If possible, please tell us whether you require visa sponsorship.")]
    // Review 3: each of these rests on one rule (they keep the mutation check honest)
    [InlineData("Visa sponsorship may be available. Not anymore.")]
    [InlineData("Run payroll, pension, bonus, visa sponsorship and expenses")]
    [InlineData("Responsibilities:\n- Providing visa sponsorship and relocation support to new hires")]
    [InlineData("Responsibilities\nProviding visa sponsorship to new hires")]
    [InlineData("In this role you will:\n- Providing visa sponsorship to new hires")]
    [InlineData("What you'll get to work on:\n- Visa sponsorship and onboarding")]
    [InlineData("Visa sponsorship: Yes, apparently")]
    [InlineData("Candidate requires visa sponsorship: Yes")]
    [InlineData("We cannot offer sponsorship for some positions.")]
    [InlineData("We don't process visa applications ourselves, our partner does.")]
    // A line that begins with benefits and goes on with a duty is not a line of benefits.
    [InlineData("Pension, bonus, visa sponsorship, payroll administration")]
    [InlineData("Pension, annual leave, visa sponsorship, onboarding tasks")]
    [InlineData("Pension, bonus, visa sponsorship, managing suppliers")]
    // What is not available is something about the sponsorship, not the sponsorship.
    [InlineData("Visa sponsorship details are not available.")]
    [InlineData("Visa sponsorship questions are not available.")]
    [InlineData("Visa sponsorship requirements are not available.")]
    [InlineData("Visa sponsorship process is not available.")]
    [InlineData("Visa sponsorship policy is not available.")]
    [InlineData("Visa sponsorship information is not available.")]
    [InlineData("Visa sponsorship costs are not available.")]
    [InlineData("Visa sponsorship fees are not available.")]
    [InlineData("Visa sponsorship applications are not available.")]
    [InlineData("Visa sponsorship paperwork is not available.")]
    [InlineData("Visa sponsorship timelines are not available.")]
    [InlineData("Visa sponsorship options are not available.")]
    [InlineData("Visa sponsorship rules are not available.")]
    [InlineData("Visa sponsorship experience is not available.")]
    [InlineData("Visa sponsorship knowledge is not available.")]
    [InlineData("Visa sponsorship advice is not available.")]
    [InlineData("Visa sponsorship guidance is not available.")]
    [InlineData("Visa sponsorship documents are not available.")]
    [InlineData("Visa sponsorship details are not available yet.")]
    [InlineData("Visa sponsorship advice is not given by recruiters.")]
    // "and we", "and you", "or we" begin a statement of their own: what it refuses is not the sponsorship before it.
    [InlineData("Applicants needing sponsorship are welcome and we cannot accept agency CVs.")]
    [InlineData("Candidates requiring sponsorship can apply and we will not consider agency submissions.")]
    [InlineData("If you do not meet the criteria and you need sponsorship, contact us.")]
    [InlineData("Candidates with sponsorship needs are welcome or we would not consider posting here.")]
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
    // Issue 5: sentences about something else
    [InlineData("Experience with BIN sponsorship and card schemes such as Visa and Mastercard.")]
    [InlineData("You will join a Visa-sponsored accelerator programme for fintech startups.")]
    // Words that look like an offer and are none
    [InlineData("A Visa-sponsored hackathon takes place each year.")]
    // A second round of wordings that try every way to an offer
    [InlineData("Join our sponsorship team and work with visa partners.")]
    // What a sentence is about
    [InlineData("The Visa settlement sponsor is our partner bank.")]
    [InlineData("Your sponsor will be the CTO.")]
    [InlineData("Each new joiner gets a sponsor from the leadership team.")]
    // Refusals, and what only looks like one
    [InlineData("We are part of a Visa sponsored accelerator.")]
    [InlineData("This article is sponsored by our visa and immigration partner.")]
    // Sponsorship of a qualification, a certificate or a security clearance
    [InlineData("We will sponsor you through your ACCA qualification.")]
    [InlineData("We offer certification sponsorship and a generous training budget.")]
    [InlineData("We offer security clearance sponsorship.")]
    [InlineData("The company will sponsor the successful candidate for SC clearance.")]
    [InlineData("Benefits include education sponsorship, a pension and private healthcare.")]
    // Other meanings of the word
    [InlineData("Our research is not sponsored.")]
    [InlineData("You are not the sponsor, you are the delivery lead.")]
    [InlineData("We do not sponsor or endorse political candidates.")]
    public void APostingThatSaysNothingAboutSponsorship_IsNotMentioned_AndHasNoSentence(string description)
    {
        var evidence = Read(description);

        Assert.Equal(SponsorshipStatus.NOT_MENTIONED, evidence.Status);
        Assert.Null(evidence.Snippet);
        Assert.Null(evidence.MatchedPhrase);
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
    // Issue 5: sentences about something else
    [InlineData("HR Advisor - Visa Sponsorship", SponsorshipStatus.UNKNOWN)]
    [InlineData("Immigration Paralegal (Visa Sponsorship)", SponsorshipStatus.UNKNOWN)]
    [InlineData("Talent Acquisition Manager | Visa Sponsorship", SponsorshipStatus.UNKNOWN)]
    [InlineData("Software Engineer - Sponsorship Available", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Software Engineer (No Visa Sponsorship)", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("People Analytics Engineer (Visa Sponsorship)", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    // Adversarial probes of every way to an offer. None of the UNKNOWN/POSSIBLE/REFUSAL lines may be read as an offer.
    [InlineData("Engineer - No Visa Sponsorship", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Engineer (Visa Sponsorship Not Available)", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Engineer (Sponsorship Unavailable)", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Visa Sponsorship Lawyer", SponsorshipStatus.UNKNOWN)]
    [InlineData("Engineer, Visa Sponsorship Team", SponsorshipStatus.UNKNOWN)]
    [InlineData("Software Engineer - Visa Sponsorship Platform", SponsorshipStatus.UNKNOWN)]
    [InlineData("Backend Engineer – visa sponsorship", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Head of Visa Sponsorship", SponsorshipStatus.UNKNOWN)]
    [InlineData("Visa Sponsorship - Compliance Officer", SponsorshipStatus.UNKNOWN)]
    [InlineData("Visa Sponsorship | Data Engineer", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    // A second round of wordings that try every way to an offer
    [InlineData("Senior Engineer (Sponsorship Available)", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Senior Engineer - UK Visa Sponsorship Provided", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Engineer (no sponsorship)", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Graduate Engineer - Sponsorship Not Available", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Engineer (Visa Sponsorship Considered)", SponsorshipStatus.POSSIBLE_OR_CONSIDERED)]
    [InlineData("Visa Sponsorship Engineer", SponsorshipStatus.UNKNOWN)]
    // Items of a list
    [InlineData("No longer hiring - Backend Engineer (Visa Sponsorship)", SponsorshipStatus.UNKNOWN)]
    // Words that have the shape of an offer
    [InlineData("Software Engineer - Sponsored Work Visa", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    // A title
    [InlineData("Software Engineer (already sponsored visa holders only)", SponsorshipStatus.UNKNOWN)]
    [InlineData("Director, Visa Sponsorship# ---- Review 3: wordings that must stay as they were read", SponsorshipStatus.UNKNOWN)]
    [InlineData("Engineering Manager - Visa Sponsorship", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Head of Immigration - Visa Sponsorship", SponsorshipStatus.UNKNOWN)]
    // Review 3: each of these rests on one rule (they keep the mutation check honest)
    [InlineData("Visa Sponsorship - Senior Engineers only", SponsorshipStatus.POSSIBLE_OR_CONSIDERED)]
    public void TheTitleIsRead_AsALineOfItsOwn(string title, SponsorshipStatus expected)
    {
        var evidence = Read("C# and Azure.", title);

        Assert.Equal(expected, evidence.Status);
        if (expected != SponsorshipStatus.NOT_MENTIONED) Assert.Equal(title, evidence.Snippet);
    }

    [Theory]
    // Statements that offer, in the shapes the rules know
    [InlineData("Contoso", "Contoso offers visa sponsorship for this role.", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Contoso Ltd", "Contoso will sponsor your visa.", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Contoso Ltd", "Contoso Ltd is happy to sponsor Skilled Worker visas.", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    // Words that look like an offer and are none
    [InlineData("Contoso", "Fabrikam offers visa sponsorship.", SponsorshipStatus.UNKNOWN)]
    // Adversarial probes of every way to an offer. None of the UNKNOWN/POSSIBLE/REFUSAL lines may be read as an offer.
    [InlineData("Visa", "Visa offers sponsorship of fintech events.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Contoso", "Unlike Contoso, Fabrikam does not sponsor visas.", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Contoso", "Ask whether Contoso offers visa sponsorship.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Contoso", "Contoso no longer offers visa sponsorship.", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Contoso", "Contoso rarely offers visa sponsorship.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Contoso", "Contoso does not sponsor visas.", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    // Wordings of refusals and offers that postings in the US and the UK use
    [InlineData("Contoso", "Contoso is an E-Verify employer. Contoso will not sponsor applicants for work visas.", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    // A statement beside another
    [InlineData("Contoso", "Contoso offers sponsorship for local football clubs.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Contoso", "Contoso offers sponsorship for this role.", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("Corp", "Megacorp offers visa sponsorship.", SponsorshipStatus.UNKNOWN)]
    // Words that have the shape of an offer
    [InlineData("EY", "EY offers visa sponsorship for this role.", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    [InlineData("One Medical", "One offers visa sponsorship, the other does not.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Most Wanted Ltd", "Most will sponsor your visa.", SponsorshipStatus.UNKNOWN)]
    [InlineData(".", "Also offers visa sponsorship.", SponsorshipStatus.UNKNOWN)]
    // Read as possible without saying so
    [InlineData("Visa", "Visa is an equal opportunity employer.", SponsorshipStatus.NOT_MENTIONED)]
    // Review 3: each of these rests on one rule (they keep the mutation check honest)
    [InlineData("Visa", "Visa support is available for relocating employees.", SponsorshipStatus.POSSIBLE_OR_CONSIDERED)]
    public void AStatementWithANameAsItsSubject_IsTheEmployersOwn_OnlyWhenTheNameIsTheEmployers(string company, string description, SponsorshipStatus expected)
    {
        Assert.Equal(expected, Read(description, company: company).Status);
    }

    [Theory]
    // A job whose work is sponsorship, and lines that name duties
    [InlineData("HR Advisor", "Benefits:\n- Visa sponsorship", SponsorshipStatus.UNKNOWN)]
    [InlineData("HR Advisor", "We offer visa sponsorship for this role.", SponsorshipStatus.EXPLICITLY_AVAILABLE)]
    // What the employer sells
    [InlineData("Sponsorship Sales Executive", "We offer sponsorship, exhibition and advertising packages to leading brands.", SponsorshipStatus.NOT_MENTIONED)]
    // What the person hired does
    [InlineData("HR Advisor", "Responsibilities:\n- Providing visa sponsorship and relocation support to new hires", SponsorshipStatus.UNKNOWN)]
    [InlineData("HR Business Partner", "This role provides visa sponsorship and immigration support for the business.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Payroll Administrator", "Responsibilities\nRun payroll, pension, bonus, visa sponsorship and expenses", SponsorshipStatus.UNKNOWN)]
    // Read as possible without saying so
    [InlineData("HR Advisor", "Knowledge of visa sponsorship processes will be considered an advantage.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Customer Support Agent", "You will help customers with visa applications.", SponsorshipStatus.NOT_MENTIONED)]
    // A title
    [InlineData("Software Engineering Intern", "We do not sponsor visas for internships.", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    [InlineData("Backend Engineer", "We do not sponsor visas for internships.", SponsorshipStatus.UNKNOWN)]
    [InlineData("Backend Engineer (Contract)", "Sponsorship is not available for contractors.", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    public void ASentenceIsReadWithTheTitleOfTheJob_WhichSaysWhatTheWorkIsAndWhomARefusalIsFor(string title, string description, SponsorshipStatus expected)
    {
        Assert.Equal(expected, Read(description, title).Status);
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
        // Review 3: the refusal used to be "for interns", which is no refusal for a job that is not an internship.
        var evidence = Read("We sponsor visas for engineers. We cannot sponsor visas for this role.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("We cannot sponsor visas for this role.", evidence.Snippet);
        Assert.Equal("We sponsor visas for engineers.", evidence.ConflictingSnippet);
    }

    [Fact]
    public void AnOfferFollowedByARefusalOfSomethingElse_StaysAnOffer()
    {
        var evidence = Read("Visa sponsorship is available. We do not offer remote work.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
        Assert.Null(evidence.ConflictingSnippet);
    }

    [Fact]
    public void TheSentenceAfterAnOffer_ThatSaysThisRoleIsNotOne_MakesItARefusal_AndBothAreShown()
    {
        // Second review, issue 4: a reader that takes one sentence at a time saw only the first.
        var evidence = Read("Visa sponsorship is available for certain positions. Unfortunately, this position does not qualify.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Visa sponsorship is available for certain positions. Unfortunately, this position does not qualify.", evidence.Snippet);
        Assert.Equal("this position does not qualify", evidence.MatchedPhrase);
        Assert.Equal("Visa sponsorship is available for certain positions.", evidence.ConflictingSnippet);
    }

    [Fact]
    public void TheSentenceAfterAnOffer_ThatTakesSomeOfItBack_MakesItPossible_AndBothAreShown()
    {
        var evidence = Read("We offer visa sponsorship. However, this does not apply to contract roles.");

        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, evidence.Status);
        Assert.Equal("We offer visa sponsorship. However, this does not apply to contract roles.", evidence.Snippet);
    }

    [Fact]
    public void TwoPartsOfALineThatWereSetApartByASemicolon_AreShownWithOneBetweenThem()
    {
        var evidence = Read("We offer visa sponsorship; restrictions apply.");

        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, evidence.Status);
        Assert.Equal("We offer visa sponsorship; restrictions apply.", evidence.Snippet);
    }

    [Fact]
    public void WhatTakesAStatementBackOnTheNextLine_IsShownAfterASemicolon_AndTheWordsThatDecidedAreFoundInIt()
    {
        var evidence = Read("Visa sponsorship is available\nNot for this role, sadly.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Visa sponsorship is available; Not for this role, sadly.", evidence.Snippet);
        Assert.Equal("Not for this role", evidence.MatchedPhrase);
    }

    [Fact]
    public void TheBeginningOfALongRun_IsReadAsTheSentenceAfterTheOneBeforeIt()
    {
        // A run longer than a sentence may be is read around the words that could matter, and this one has none.
        // Where it begins, it still follows the sentence before it.
        var run = string.Concat(Enumerable.Repeat("platform, ", 150));

        var evidence = Read($"Visa sponsorship is available for this role. Unfortunately, this position does not qualify, {run}");
        var restricted = Read($"We offer visa sponsorship. However, this does not apply to contract roles, {run}");
        // The run speaks of something that could matter only far from where it begins.
        var withALaterWord = Read($"Visa sponsorship is available for this role. Unfortunately, this position does not qualify, {run}relocation is paid, {run}");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.StartsWith("Visa sponsorship is available for this role. Unfortunately, this position does not qualify, platform,", evidence.Snippet);
        Assert.EndsWith("…", evidence.Snippet);
        Assert.Equal("this position does not qualify", evidence.MatchedPhrase);
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, restricted.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, withALaterWord.Status);
    }

    [Fact]
    public void ALongRunThatSaysNothingOfTheMatter_StandsBetweenAStatementAndWhatFollowsTheRun()
    {
        // "This position does not qualify" refers to what was said right before it. Here that is a run about something
        // else, as it would be with a short sentence in its place.
        var run = string.Concat(Enumerable.Repeat("platform, ", 150));

        var afterARun = Read($"Visa sponsorship is available for this role. Our stack: {run}and more. Unfortunately, this position does not qualify.");
        var afterASentence = Read("Visa sponsorship is available for this role. Our stack is C# and Azure. Unfortunately, this position does not qualify.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, afterARun.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, afterASentence.Status);
    }

    [Fact]
    public void AStatementAtTheEndOfALongRun_IsTakenBackByTheSentenceAfterTheRun()
    {
        var run = string.Concat(Enumerable.Repeat("platform, ", 150));

        var refused = Read($"{run}visa sponsorship is available for this role. Unfortunately, this position does not qualify.");
        var restricted = Read($"{run}visa sponsorship is available for this role. However, this does not apply to contract roles.");
        var kept = Read($"{run}visa sponsorship is available for this role. Our stack is C# and Azure.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, refused.Status);
        Assert.Contains("visa sponsorship is available for this role", refused.ConflictingSnippet);
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, restricted.Status);
        // Review 3: a statement in a run that is longer than a sentence may be is read as possible at most, because
        // what qualifies it may stand further away than a rule looks. This used to expect an offer.
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, kept.Status);
    }

    [Fact]
    public void AStatementInTheMiddleOfALongRun_IsNotWhatTheSentenceAfterTheRunFollows()
    {
        // The run goes on for longer than a sentence after the statement, so the next sentence does not stand after it.
        var run = string.Concat(Enumerable.Repeat("platform, ", 150));

        var evidence = Read($"{run}visa sponsorship is available for this role, {run}and more. Unfortunately, this position does not qualify.");

        // Not a refusal. In a long run the statement is read as possible at most (review 3; this used to expect an offer).
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, evidence.Status);
    }

    [Fact]
    public void TheTitle_IsFollowedByTheFirstSentenceOfTheDescription()
    {
        var evidence = Read("Unfortunately, this position does not qualify. C# and Azure.", "Backend Engineer (Visa Sponsorship)");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Backend Engineer (Visa Sponsorship) Unfortunately, this position does not qualify.", evidence.Snippet);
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
        Assert.Equal("What we offer: Visa sponsorship", evidence.Snippet);
    }

    [Fact]
    public void AnItemOfAnHtmlList_IsReadWithTheHeadingAboveIt_WhateverTagTheHeadingIs()
    {
        // Second review, issue 2: "<li>" was not taken for a list item, so no heading without a colon was seen, and the
        // heading of an earlier list was kept for the next one.
        var refused = Read("<h3>What we don't offer</h3><ul><li>Visa sponsorship</li><li>Relocation</li></ul>");
        var offered = Read("<p>What we don't offer:</p><ul><li>Company car</li></ul><h3>Benefits</h3><ul><li>Visa sponsorship</li></ul>");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, refused.Status);
        Assert.Equal("What we don't offer: Visa sponsorship", refused.Snippet);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, offered.Status);
        Assert.Equal("Benefits: Visa sponsorship", offered.Snippet);
    }

    [Fact]
    public void WhatStandsBeforeAColonInTheSameLine_IsShownOnce()
    {
        var evidence = Read("Not included: relocation and visa sponsorship.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Not included: relocation and visa sponsorship.", evidence.Snippet);
    }

    [Fact]
    public void ABlankWithoutWidth_AndTheMarkSomeFilesBeginWith_AreReadAsBlanks()
    {
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Read("Visa sponsorship is\u200Bavailable.").Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Read("\uFEFFVisa sponsorship is\uFEFFavailable.").Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Read("Visa\u00A0sponsorship is\u00A0available.").Status);
    }

    [Fact]
    public void ALabelWithItsValueOnTheNextLine_IsShownAsOneSentence()
    {
        var evidence = Read("<table><tr><td>Location</td><td>Berlin</td></tr><tr><td>Visa sponsorship</td><td>No</td></tr></table>");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Visa sponsorship: No", evidence.Snippet);
    }

    [Fact]
    public void AQuestionWithItsAnswer_IsShownAsOneSentence()
    {
        var evidence = Read("Do you offer visa sponsorship? No. We hire in the UK only.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("Do you offer visa sponsorship: No.", evidence.Snippet);
    }

    [Theory]
    // A refusal is read wherever it stands.
    [InlineData(" ", "Please note that we cannot sponsor visas for this role", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    // Words that offer are read when it can be seen where their clause begins. In a run that is longer than a
    // sentence may be they are read as possible at most: what qualifies them may stand further away than a rule
    // looks (review 3; these two rows used to expect an offer).
    [InlineData(" - ", "Visa sponsorship is available for this role", SponsorshipStatus.POSSIBLE_OR_CONSIDERED)]
    [InlineData(", ", "visa sponsorship is available for this role", SponsorshipStatus.POSSIBLE_OR_CONSIDERED)]
    // After words that nothing is known of, they are shown and not claimed: "... ask the team whether visa sponsorship
    // is available" would read the same.
    [InlineData(" ", "Visa sponsorship is available for this role", SponsorshipStatus.UNKNOWN)]
    // "And" joins the words to whatever stands before it, and what stands before it here is a run that nothing is known of.
    [InlineData(" and ", "we sponsor visas for this role", SponsorshipStatus.UNKNOWN)]
    // A part of a long run is no line with a heading of its own, so a list of things refused is read by the words of the refusal.
    [InlineData(" ", "Please note that we do not provide the following: relocation, visa sponsorship", SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE)]
    public void AStatementAtTheEndOfALongRunWithoutFullStops_IsStillRead(string separator, string statement, SponsorshipStatus expected)
    {
        // Sources that strip the tags of a list leave one run of words. Step 2.1 cut such a run after 1,000 characters
        // and read nothing of the rest (first review, finding 6).
        var run = string.Join(' ', Enumerable.Repeat("you will build reliable payment services with our platform team", 30));
        Assert.True(run.Length > 1_800);

        var evidence = Read($"{run}{separator}{statement}");

        Assert.Equal(expected, evidence.Status);
        Assert.Contains(statement, evidence.Snippet);
    }

    [Fact]
    public void AStatementAnywhereInALongRunWithoutFullStops_IsReadWhole_WhereverTheRunIsCut()
    {
        // A run that is longer than a sentence may be is read in parts, one around each word that could matter. A
        // statement is read the same wherever in the run it stands: "... we do not offer | visa sponsorship for this
        // role ..." is not an offer, and the half of a refusal is not shown beside the refusal as a sentence that offers.
        const string refusal = "please note that we do not offer visa sponsorship for this role";
        const string offer = "visa sponsorship is available for this role";
        const string word = "platform, ";
        var tail = string.Concat(Enumerable.Repeat(word, 220));
        for (var words = 0; words <= 160; words++)
        {
            var lead = string.Concat(Enumerable.Repeat(word, words));
            var refused = Read($"{lead}{refusal}, {tail}");
            var offered = Read($"{lead}{offer}, {tail}");

            Assert.True(refused.Status == SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, $"With {lead.Length} characters before it, the refusal was read as {refused.Status}.");
            Assert.True(refused.ConflictingSnippet is null, $"With {lead.Length} characters before it, a part of the refusal was read as an offer: {refused.ConflictingSnippet}");
            // In a long run, words that offer are read as possible at most (review 3; this used to expect an offer).
            Assert.True(offered.Status == SponsorshipStatus.POSSIBLE_OR_CONSIDERED, $"With {lead.Length} characters before it, the offer was read as {offered.Status}.");
        }
    }

    [Fact]
    public void ARefusalWhoseNegationStandsFarFromItsVerb_IsNeverReadAsAnOffer_WhereverTheRunIsCut()
    {
        // Second review, issue 6: a part of the run that began after "we do not ..." kept "... offer visa sponsorship
        // for this role" as an offer. A part is now read with what stands around the word it was cut out for.
        const string statement = "we do not at this moment in time or at any point in the foreseeable future have the means to offer visa sponsorship for this role";
        Assert.Equal(SponsorshipStatus.UNKNOWN, Read(statement).Status);
        var tail = string.Concat(Enumerable.Repeat("platform ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x ", before))}{statement} {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.UNKNOWN, $"With {before * 2} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
        }
    }

    [Fact]
    public void WhatTakesAnOfferBack_IsNotLost_WhereverALongRunBegins()
    {
        // The words that restrict the offer stand further from it than a part of the run used to keep beyond its
        // edge: a part that ended between the two kept the offer, and an offer counts for more than "possible".
        const string statement = "we offer visa sponsorship for engineers who join our platform team in Berlin or Munich, but only after probation";
        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, Read(statement).Status);
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x, ", before))}{statement}, {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.POSSIBLE_OR_CONSIDERED, $"With {before * 3} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
        }
    }

    [Fact]
    public void ARefusalWhoseLastWordsStandFarFromTheFirst_IsNotLost_WhereverALongRunBegins()
    {
        // "Not for this role" stands further from "sponsorship" than the part of the run that is read as the
        // statement itself reaches. The refusal was found and then set aside for where its last words stood.
        const string statement = "sponsorship is available for engineers who join our platform team in Berlin or Munich or in one of our other European development centres, but not for this role";
        Assert.InRange(statement.IndexOf("not for this role", StringComparison.Ordinal), 125, 195);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, Read(statement).Status);
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x, ", before))}{statement}, {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, $"With {before * 3} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
            Assert.Equal("not for this role", evidence.MatchedPhrase);
        }
    }

    [Fact]
    public void AWordThatAsksBeforeAStatement_Counts_WhereverALongRunBegins()
    {
        // The word that asks stands further from the statement than the part of the run that is read as the statement
        // itself reaches, and within what is looked at around it.
        const string statement = "please ask your recruiter whether, for the role you are applying to and for the country that you would be working in once you have joined our growing platform engineering organisation here in Berlin or in Munich, visa sponsorship is available";
        Assert.InRange(statement.IndexOf("visa", StringComparison.Ordinal) - statement.IndexOf("whether", StringComparison.Ordinal), 165, 195);
        Assert.Equal(SponsorshipStatus.UNKNOWN, Read(statement).Status);
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x, ", before))}{statement}, {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.UNKNOWN, $"With {before * 3} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
        }
    }

    [Fact]
    public void InASentence_WhatTakesAnOfferBack_Counts_HoweverFarFromItItStands()
    {
        const string statement = "We offer visa sponsorship for engineers who join our platform team in Berlin or Munich or in one of our other European development centres and who bring the experience that we describe in the section about requirements further down in this posting, but not for contractors.";
        Assert.True(statement.IndexOf("but not", StringComparison.Ordinal) - "We offer visa sponsorship".Length > 205);

        Assert.Equal(SponsorshipStatus.UNKNOWN, Read(statement).Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Read(statement.Replace(", but not for contractors", "")).Status);
    }

    [Fact]
    public void InASentence_AWordThatDoubtsBeforeAStatement_Counts_HoweverFarFromItItStands()
    {
        const string statement = "To be confirmed by the hiring manager for each of the teams in Berlin, Munich, Hamburg, Cologne, Frankfurt, Stuttgart, Leipzig, Dresden, Bremen, Hanover, Nuremberg, Dortmund, Essen, Duisburg, Bonn and Kiel later this year, but we sponsor visas.";
        Assert.True(statement.IndexOf("we sponsor visas", StringComparison.Ordinal) > 215);

        Assert.Equal(SponsorshipStatus.UNKNOWN, Read(statement).Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Read(statement.Replace("To be confirmed", "As decided")).Status);
    }

    [Fact]
    public void InALongRun_ARuleLooksTheSameWayAroundAStatement_WhereverTheRunBegins()
    {
        // A run that is longer than a sentence has no sentence to look at as a whole. A rule looks a fixed way before
        // and after the statement, and what it finds is the same for every place the run could have been cut at.
        // What stands further away may belong to something else or may qualify the statement, so the statement is
        // read as possible and never as an offer (review 3; both assertions used to expect an offer).
        const string statement = "visa sponsorship is available for this role";
        var gap = string.Concat(Enumerable.Repeat("platform, ", 21));
        Assert.InRange(gap.Length, 205, 215);
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var lead = string.Concat(Enumerable.Repeat("x, ", before));
            var takenBackFarOn = Read($"{lead}{statement}, {gap}but not for contractors, {tail}");
            var askedFarBefore = Read($"{lead}ask the recruiter, {gap}{statement}, {tail}");

            Assert.True(takenBackFarOn.Status == SponsorshipStatus.POSSIBLE_OR_CONSIDERED, $"With {before * 3} characters before it, the statement was read as {takenBackFarOn.Status}: {takenBackFarOn.Snippet}");
            Assert.True(askedFarBefore.Status == SponsorshipStatus.POSSIBLE_OR_CONSIDERED, $"With {before * 3} characters before it, the statement after a far question was read as {askedFarBefore.Status}: {askedFarBefore.Snippet}");
        }
    }

    [Fact]
    public void WhatAPartOfALongRunHoldsBeyondTheWordsItWasCutOutFor_IsReadInItsOwnPart()
    {
        // The part that is read for "relocation" holds "without sponsorship" as well, and ends before the word that
        // makes a preference of it. Read there, the words would be a refusal.
        const string statement = "candidates who hold a visa and can work in the UK without sponsorship in any of the countries and for any of the legal entities that are listed in the section on locations further down in this posting are preferred";
        Assert.InRange(statement.IndexOf("preferred", StringComparison.Ordinal) - statement.IndexOf("without sponsorship", StringComparison.Ordinal), 150, 195);
        Assert.Equal(SponsorshipStatus.UNKNOWN, Read(statement).Status);
        var gap = string.Concat(Enumerable.Repeat("platform, ", 25));
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x, ", before))}relocation is paid, {gap}{statement}, {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.UNKNOWN, $"With {before * 3} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
        }
    }

    [Fact]
    public void WordsThatLookLikeAnOffer_AreJudgedInThePartOfALongRunThatWasCutOutForThem()
    {
        // The part that is read for the second "sponsorship" holds the statement as well, without the question that
        // stands before it. Judged there, the statement would be an offer.
        const string statement = "please ask your recruiter whether, for the role you are applying to and for the country that you would be working in once you have joined our growing platform engineering organisation here in Berlin or in Munich, visa sponsorship is available";
        var gap = string.Concat(Enumerable.Repeat("platform, ", 27));
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 300; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x, ", before))}{statement}, {gap}sponsorship questions go to our people team, {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.UNKNOWN, $"With {before * 3} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
        }
    }

    [Fact]
    public void InALongRun_AConditionIsNotTakenForTheBeginningOfASentence()
    {
        // "If you join us from abroad, we sponsor your visa" is possible where the sentence begins with the condition.
        // Of a long run only a stretch before the statement is looked at, and that it begins with "if" says nothing
        // about where a sentence begins: before it, somebody may be asking.
        var marks = string.Concat(Enumerable.Repeat("… ", 110));
        var tail = string.Concat(Enumerable.Repeat("platform, ", 150));

        for (var before = 0; before <= 100; before++)
        {
            var evidence = Read($"{string.Concat(Enumerable.Repeat("x, ", before))}people ask us {marks}if you join us from abroad, we sponsor your visa, {tail}");

            Assert.True(evidence.Status == SponsorshipStatus.UNKNOWN, $"With {before * 3} characters before it, the statement was read as {evidence.Status}: {evidence.Snippet}");
        }

        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, Read("If you join us from abroad, we sponsor your visa.").Status);
    }

    [Fact]
    public void AnOfferInALongRun_IsNotClaimed_WhenThePartItStandsInEndsBeforeAllThatCouldTakeItBack()
    {
        // The words of this statement are so long that it ends further from "visa" than a statement usually does, and
        // the part of the run that is read for it ends before everything within reach of it has been seen. What takes
        // the statement back stands just there.
        const string statement = "visa sponsorship for exceptionally-talented-and-experienced international-software-engineering-professionals joining-our-growing-platform-engineering-organisation across-all-of-our-european-development-centres starting-in-the-coming-financial-year is available";
        const string takenBack = "(not-for-interns-or-contractors-or-agency-staff-or-anyone-on-a-fixed-term-contract)";
        var around = string.Concat(Enumerable.Repeat("platform, ", 120));

        for (var gap = 150; gap <= 196; gap++)
        {
            var whole = $"{statement} {new string('x', gap - 2)} {takenBack}";
            var alone = Read(whole);
            var inARun = Read($"{around}{whole}, {around}");

            Assert.True(alone.Status == SponsorshipStatus.UNKNOWN, $"With {gap} characters between them, the statement alone was read as {alone.Status}.");
            Assert.True(inARun.Status == SponsorshipStatus.UNKNOWN, $"With {gap} characters between them, the statement in a long run was read as {inARun.Status}: {inARun.Snippet}");
        }
    }

    [Fact]
    public void TwoStatementsInOneLongRun_AreEachReadForThemselves()
    {
        // A part of a long run is read for the words it was cut out for. The refusal stands in the part that was cut
        // out for the offer as well; read there first, it would be set aside as not belonging to that part, and the
        // offer after it would never be read.
        var far = string.Concat(Enumerable.Repeat("platform, ", 70));
        var near = string.Concat(Enumerable.Repeat("platform, ", 25));

        // Review 3: the refusal used to be "for interns", which is no refusal for a job that is not an internship.
        var evidence = Read($"{far}we cannot sponsor visas for this role, {near}we offer visa sponsorship for engineers, {far}");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Contains("we cannot sponsor visas for this role", evidence.Snippet);
        Assert.Contains("we offer visa sponsorship for engineers", evidence.ConflictingSnippet);
    }

    [Fact]
    public void WhatALongRunSaysElsewhere_DoesNotDecideWhatAStatementIsAbout()
    {
        // "We sponsor the local meetup" is not about a visa. Three hundred characters on, "sponsorship is not
        // available for this role" is, and is not passed over because of it.
        var far = string.Concat(Enumerable.Repeat("platform, ", 70));
        var near = string.Concat(Enumerable.Repeat("platform, ", 30));

        var evidence = Read($"{far}we sponsor the local meetup, {near}sponsorship is not available for this role, {far}");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Contains("sponsorship is not available for this role", evidence.Snippet);
    }

    [Theory]
    [InlineData(60_000)]
    [InlineData(180_000)]
    public void ALongRunOfBlanks_DoesNotSlowTheReadingDown(int blanks)
    {
        // First review, finding 12: the time grew with the square of such a run.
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
    public void ATextThatSpeaksOfTheMatterInHundredsOfSentences_IsNotReadToItsEnd_AndWhatWasNotReadIsNotTakenForSilence()
    {
        // A page of links ("Visa sponsorship jobs in ...") is no posting. A refusal that was read stands; an offer
        // does not, because what was not read may refuse.
        var links = string.Join('\n', Enumerable.Range(0, 1_000).Select(number => $"Visa questions for office {number} are answered by HR."));

        var refused = Read($"We do not provide visa sponsorship.\n{links}");
        var offered = Read($"Visa sponsorship is available.\n{links}\nWe do not provide visa sponsorship for this role.");
        var nothingElse = Read($"C# and Azure.\n{links}");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, refused.Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, offered.Status);
        Assert.Equal("Visa sponsorship is available.", offered.Snippet);
        Assert.Equal(SponsorshipStatus.UNKNOWN, nothingElse.Status);
    }

    [Fact]
    public void ThreeHundredSentencesThatSpeakOfTheMatter_AreRead_AndTheOneAfterThemIsNot()
    {
        // The number of sentences that is read, to the sentence.
        static string Lines(int count) => string.Join('\n', Enumerable.Range(0, count).Select(number => $"Visa questions for office {number} are answered by HR."));

        var read = Read($"{Lines(299)}\nVisa sponsorship is available.");
        var notRead = Read($"{Lines(300)}\nVisa sponsorship is available.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, read.Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, notRead.Status);
    }

    [Fact]
    public void SentencesThatSpeakOfTheMatter_AreReadUpToThirtyThousandCharacters_AndWhatLiesBeyondIsNotTakenForSilence()
    {
        // Review 3: a run of words that names the matter hundreds of times is read around each of them, which took
        // seconds. No posting speaks of the matter at such length, so the length that is read of it is bounded, to
        // the character.
        const string statement = "Visa sponsorship is available.";
        static string Line(int number, int length)
        {
            var start = $"Visa questions for office {number:000} are answered by HR and by ";
            return start + new string('x', length - start.Length - 1) + ".";
        }

        // 49 sentences of 600 characters, and one that fills the length up to what the statement needs.
        static string Before(int last) => string.Join('\n', Enumerable.Range(0, 49).Select(number => Line(number, 600)).Append(Line(49, last)));
        var room = 30_000 - 49 * 600 - statement.Length;

        var justFits = Read($"{Before(room)}\n{statement}");
        var oneTooMany = Read($"{Before(room + 1)}\n{statement}");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, justFits.Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, oneTooMany.Status);
    }

    [Fact]
    public void ATextLongerThanIsRead_IsNotTakenForSilence_AndAnOfferInItIsNotClaimed()
    {
        // Only so much of a text is read. What lies beyond may refuse, so the part that was read is not the whole
        // answer: a refusal in it stands, an offer in it does not, and nothing in it is not "not mentioned".
        var beyond = new string('x', 250_000);

        var notReached = Read($"C# and Azure. {beyond}. Visa sponsorship is available.");
        var longTitle = SponsorshipClassifier.Classify($"{beyond} Engineer (Visa Sponsorship)", "C# and Azure.", "Berlin", "Fake", null, Now);
        var longPlace = SponsorshipClassifier.Classify("Engineer", "C# and Azure.", $"{beyond} Berlin (no visa sponsorship)", "Fake", null, Now);
        var rawNotReached = Read(new string(' ', 450_000) + "Visa sponsorship is available.");
        var refused = Read($"We do not provide visa sponsorship. {beyond}");
        var offered = Read($"Visa sponsorship is available. Then {beyond}");

        Assert.Equal(SponsorshipStatus.UNKNOWN, notReached.Status);
        Assert.Null(notReached.Snippet);
        Assert.Equal(SponsorshipStatus.UNKNOWN, rawNotReached.Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, longTitle.Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, longPlace.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, refused.Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, offered.Status);
        Assert.Equal("Visa sponsorship is available.", offered.Snippet);
    }

    [Fact]
    public void ATextOfExactlyTheLengthThatIsRead_WasReadToItsEnd()
    {
        // 200,000 characters are read, blanks between words counted once. Blanks after the last word are not text
        // that was left unread; one more letter is.
        // The statement is a sentence of its own: what follows it begins with a capital letter (review 3; in a run
        // without a sentence end, the statement would be read as possible).
        const string statement = "Visa sponsorship is available.";
        var justFits = $"{statement} X{new string('x', 200_000 - statement.Length - 2)}";

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, Read(justFits + new string(' ', 1_000)).Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, Read(justFits + "x").Status);
    }

    [Fact]
    public void ALongPostingThatSpeaksOfTheMatterOnce_IsReadToItsEnd()
    {
        // Only sentences that speak of the matter count towards what is read of it.
        var text = string.Join('\n', Enumerable.Range(0, 1_000).Select(number => $"Line {number} is about C# and Azure."));

        var evidence = Read($"{text}\nVisa sponsorship is available.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
    }

    [Theory]
    [InlineData("we offer relocation, a pension, a bonus, a gym, lunch, and ")]
    [InlineData("we cannot, unfortunately, at this time, in any case, ")]
    [InlineData("visa sponsorship for this and for that and ")]
    [InlineData("not only do we, as we say, ")]
    [InlineData("benefits include a, b, c, d and ")]
    public void TextMadeToKeepTheRulesBusy_IsReadInBoundedTime(string piece)
    {
        // Lists of words are what the rules walk through. A long run of them, with and without the word they look
        // for at its end, must not take longer than its length explains.
        var run = string.Concat(Enumerable.Repeat(piece, 4_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Read(run);
        Read(run + "visa sponsorship");

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
    }

    // Review 3. Two rules tried every way of reading a run of words that can be read in more than one way: a list
    // whose words hold the marks that also separate them ("aa/aa/aa)"), and openers that begin alike ("as well as
    // well"). Seventy characters of the first took 0.7 s and thirty such lines 22 s; from twenty repeats on, the
    // time allowed for a rule ran out, and with it went what had been read before.
    [Theory]
    [InlineData("Visa sponsorship/", "aa/", "aa)")]
    [InlineData("", "as well ", "x we sponsor visas.")]
    public void ARunOfWordsThatCanBeReadInManyWays_IsReadInBoundedTime_AndWhatWasReadBeforeItStands(string start, string piece, string end)
    {
        var line = start + string.Concat(Enumerable.Repeat(piece, 40)) + end;
        var lines = string.Join('\n', Enumerable.Repeat(line, 30));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var alone = Read(lines);
        var afterARefusal = Read($"We do not offer visa sponsorship.\n{lines}");

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
        Assert.Equal(SponsorshipStatus.UNKNOWN, alone.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, afterARefusal.Status);
        Assert.Equal("We do not offer visa sponsorship.", afterARefusal.Snippet);
    }

    [Fact]
    public void AVeryLongTitle_IsReadInBoundedTime_AndItsBeginningSaysWhatTheJobIs()
    {
        // Review 3: whether the job is one whose work is sponsorship was looked for in the whole title, in a way
        // that took four times as long for a title twice as long.
        var title = "HR Advisor " + string.Concat(Enumerable.Repeat("hr ", 20_000)) + "visa sponsorship";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var evidence = Read("Benefits:\n- Visa sponsorship", title);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Reading took {watch.Elapsed.TotalSeconds:0.0} s.");
        // In an HR job, the word in a list names a duty.
        Assert.NotEqual(SponsorshipStatus.EXPLICITLY_AVAILABLE, evidence.Status);
    }

    [Fact]
    public void AFootnoteOrACellAfterTheValueOfALabel_StillFollowsTheLabel()
    {
        // Review 3: after "Visa sponsorship" / "Yes", the line that says for whom was read as following nothing.
        var evidence = Read("Visa sponsorship\nYes\nSenior roles only");

        Assert.Equal(SponsorshipStatus.POSSIBLE_OR_CONSIDERED, evidence.Status);
        Assert.Equal("Visa sponsorship: Yes; Senior roles only", evidence.Snippet);
    }

    [Fact]
    public void APictureIsReadByTheWordsItCarries_AndWithoutThemItSaysNeitherYesNorNo()
    {
        // Review 3: pictures were taken out of the text, so a cross beside a benefit left the benefit standing alone.
        var ticked = Read("""<h3>Benefits</h3><table><tr><td>Visa sponsorship</td><td><img alt="Yes" src="tick.png"></td></tr></table>""");
        var crossed = Read("""<h3>Benefits</h3><table><tr><td>Visa sponsorship</td><td><img src="cross.png" alt='No'></td></tr></table>""");
        var unknown = Read("""<h3>Benefits</h3><table><tr><td>Visa sponsorship</td><td><img src="icon.png"></td></tr></table>""");
        // A picture before the words is the mark of the item, as a bullet is.
        var marked = Read("""<h3>Benefits</h3><ul><li><img src="icon.png"> Visa sponsorship</li><li><img src="icon.png"> Pension</li></ul>""");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, ticked.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, crossed.Status);
        Assert.Equal("Visa sponsorship: No", crossed.Snippet);
        Assert.Equal(SponsorshipStatus.UNKNOWN, unknown.Status);
        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, marked.Status);
    }

    [Fact]
    public void TheEvidence_SaysWhereAndWhenItWasRead_AndByWhichRules()
    {
        var evidence = Read("Visa sponsorship is available for this role.");

        Assert.Equal("Visa sponsorship is available for this role.", evidence.Snippet);
        Assert.Equal("Visa sponsorship is available", evidence.MatchedPhrase);
        Assert.Equal("Fake", evidence.Source);
        Assert.Equal("https://careers.example.com/jobs/1", evidence.SourceUrl);
        Assert.Equal(Now, evidence.CheckedAt);
        Assert.Equal(SponsorshipClassifier.Version, evidence.ClassifierVersion);
        Assert.Null(evidence.Correction);
        // An address is kept without the blanks around it, and blanks alone are no address.
        Assert.Equal("https://careers.example.com/jobs/1", SponsorshipClassifier.Classify("Engineer", "C# and Azure.", "Berlin", "Fake", "  https://careers.example.com/jobs/1 ", Now).SourceUrl);
        Assert.Null(SponsorshipClassifier.Classify("Engineer", "Visa sponsorship is available.", "Berlin", "Fake", "  ", Now).SourceUrl);
    }

    [Fact]
    public void TheLocationIsRead_AsALineOfItsOwn()
    {
        var evidence = SponsorshipClassifier.Classify("Backend Engineer", "C# and Azure.", "London, UK (no visa sponsorship)", "Fake", null, Now);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal("London, UK (no visa sponsorship)", evidence.Snippet);
    }

    [Fact]
    public void TheWordsThatDecided_AreKeptToALength()
    {
        var evidence = Read("We cannot offer relocation, remote work, a company car, private medical insurance, gym membership, stock options and visa sponsorship.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.StartsWith("cannot offer relocation, remote work", evidence.MatchedPhrase);
        Assert.Equal(100, evidence.MatchedPhrase!.Length);
    }

    [Fact]
    public void OfTwoSentencesShownTogether_ThePartAroundTheWordsThatDecidedIsShown()
    {
        var first = $"Visa sponsorship is available for {string.Join(", ", Enumerable.Repeat("platform engineers", 13))} and others.";
        Assert.InRange(first.Length, 280, 320);

        var evidence = Read($"{first} Unfortunately, this position does not qualify.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.True(evidence.Snippet!.Length <= SponsorshipEvidence.MaxSnippetLength);
        Assert.StartsWith("…", evidence.Snippet);
        Assert.EndsWith("Unfortunately, this position does not qualify.", evidence.Snippet);
    }

    [Fact]
    public void ALongSentence_IsCutAroundTheWordsThatDecided()
    {
        // A sentence, which is at most 1,000 characters long (review 3: a longer run is read in parts, and a statement
        // in it as possible; the filler used to be repeated twelve times, which made a run of 1,140 characters).
        var filler = string.Join(' ', Enumerable.Repeat("we build reliable payment services for banks", 10));
        var sentence = $"At Contoso {filler}, and visa sponsorship is available for this role because {filler}.";
        Assert.InRange(sentence.Length, 900, 1_000);
        var evidence = Read(sentence);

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
    public void AnOfferReadByTheRulesBeforeThese_IsReadAgain_AndIsNoLongerOne()
    {
        // What the second version of the rules stored as an offer is not trusted: the third reads the text itself.
        var job = Job.Create("Engineer", "Contoso", "Paris, France", "Fake", null, "We cannot offer relocation, remote work and visa sponsorship.") with
        {
            Sponsorship = new SponsorshipEvidence(SponsorshipStatus.EXPLICITLY_AVAILABLE, "and visa sponsorship", "Fake", Now.AddDays(-2), ClassifierVersion: 2)
        };

        var evidence = SponsorshipClassifier.For(job, Now);

        Assert.Equal(SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE, evidence.Status);
        Assert.Equal(3, SponsorshipClassifier.Version);
    }

    [Fact]
    public void AJobIsReadWithItsEmployersName()
    {
        var job = Job.Create("Engineer", "Contoso", "Paris, France", "Fake", null, "Contoso offers visa sponsorship for this role.");

        Assert.Equal(SponsorshipStatus.EXPLICITLY_AVAILABLE, SponsorshipClassifier.For(job, Now).Status);
        Assert.Equal(SponsorshipStatus.UNKNOWN, SponsorshipClassifier.For(job with { Company = "Fabrikam" }, Now).Status);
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
