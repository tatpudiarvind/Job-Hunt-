using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>How one sentence, list item or label is read.</summary>
public static partial class SponsorshipClassifier
{
    private static Finding? Read(Segment segment, string? company, bool isTheJob)
    {
        var text = segment.Text;

        // A label whose value follows it on the next line, in the next cell or as the next sentence:
        // "Visa sponsorship" / "No", "Do you offer visa sponsorship?" / "Yes".
        if (segment.Next is { } value && !segment.Cut)
        {
            var label = text.TrimEnd('?', ':', '.', ' ');
            if (ReadLabel(label, value.Trim(), $"{label}: {value.Trim()}", label.Length + 2) is { } decided) return decided;
        }

        return ReadSentence(segment, company, isTheJob);
    }

    private static Finding? ReadSentence(Segment segment, string? company, bool isTheJob)
    {
        var s = segment.Text;
        // A sentence is in view as a whole. Of a long run only a part is, and a rule looks a fixed way around what it found.
        var whole = !segment.Cut;
        var sponsor = segment.Find(SponsorWord());
        var visa = segment.Find(VisaContext());
        if (!sponsor.Success) return ReadVisaHelp(segment, visa);

        // "We sponsor the local meetup", "our sponsor bank", "BIN sponsorship" and "a Visa-sponsored accelerator" are
        // not about a visa for the person hired, with or without the word "visa" beside them. The noun on its own
        // ("sponsorship cannot be offered") is about one, unless the sentence shows another kind.
        var scope = segment.Scope;
        var near = VisaSponsorship().IsMatch(scope);
        var employment = EmploymentSponsorship().IsMatch(scope);
        if (OtherSponsorship().IsMatch(scope) && !near) return null;
        if (PaymentContext().IsMatch(scope) && !near && !employment) return null;
        if (!SponsorshipNoun().IsMatch(scope) && !visa.Success && !employment) return null;

        Finding Found(Reading reading, Match match) => new(reading, s, match.Index, Phrase(match));
        var mention = new Finding(Reading.Mention, s, sponsor.Index, Phrase(sponsor));

        // A label and its value in one line: "Visa sponsorship available for this role: No".
        if (!segment.Cut && ReadLabelLine(s) is { } labelled) return labelled;

        // A question asks; it does not state. "Do you sponsor visas" is one without its mark.
        if (scope.Contains('?') || !segment.CutBefore && Inversion().IsMatch(s)) return mention;

        if (First(segment, RefusalMarked(), RefusalNoSponsorship(), RefusalNeitherNor(), RefusalCannotSponsor(), RefusalSponsorNone(), RefusalDoNotOffer(), RefusalHaveNone(),
                RefusalNotEligible(), RefusalNotConsidered(), RefusalThreshold(), RefusalNotSomethingWeDo(), RefusalDoNotApply(), RefusalOutOfTheQuestion()) is { } no)
            return Found(Reading.Refusal, no);

        // A value right after the words, inside a longer line: "Remote: yes, visa sponsorship: no". "Requires
        // sponsorship: No" speaks of the applicant, and "information on visa sponsorship: not available" of something else.
        if (segment.Find(RefusalLabel()) is { Success: true } valued && !NotALabel().IsMatch(s[ClauseStart(s, valued.Index)..valued.Index]))
            return Found(Reading.Refusal, valued);

        // "Sponsorship is available, but not for this role."
        if (segment.Find(RefusalNotThisRole()) is { Success: true } notHere)
            return new Finding(Reading.Refusal, s, notHere.Groups["no"].Index, Phrase(notHere.Groups["no"].Value));

        // "Without sponsorship" says that the role is for people who need none. As a condition, a preference or a
        // question of either case ("with or without sponsorship") it does not.
        if (segment.Find(RefusalWithoutSponsorship()) is { Success: true } without)
            return Softened().IsMatch(Near(s, without, whole)) ? mention : Found(Reading.Refusal, without);

        // "Sponsorship ... is not available". When a verb that offers governs the sponsorship and other words stand
        // before the negation ("we offer sponsorship and relocation is not included"), the negation may belong to
        // those words, so the sentence is left to the rules below.
        if (segment.Find(RefusalSponsorshipNot()) is { Success: true } after && (SaidOfSponsorship().IsMatch(after.Value) || !OfferedBefore(s, after.Index)))
            return Found(Reading.Refusal, after);

        // "Candidates who do not require sponsorship": the role is for people who need none.
        if (segment.Find(NoNeed()) is { Success: true } noNeed)
            return Softened().IsMatch(Near(s, noNeed, whole)) ? mention : Found(Reading.Refusal, noNeed);

        // What stands before a colon may say what the rest is a list of: "Not included: relocation and visa sponsorship."
        // A part of a long run is neither a list item nor a line with a heading of its own.
        var heading = segment.Cut ? null : segment.Heading;
        var from = 0;
        // Under a heading that says what is not offered, the words before a colon belong to the item ("Benefits: visa
        // sponsorship" under "What we don't offer"), and do not make of it something that is offered.
        if (!segment.Cut && heading is not { Kind: HeadingKind.Refusing } && LeadIn(s) is { } lead && SponsorWord().IsMatch(s[lead.From..])) (heading, from) = lead;
        var body = s[from..];

        // "What we don't offer:" / "Visa sponsorship". The two are shown together, as the posting means them.
        if (heading is { Kind: HeadingKind.Refusing } && !Negation().IsMatch(body) && (IsItem(body) || WordCount(body) <= MaxItemWords))
            return UnderHeading(Reading.Refusal, heading, from, s, sponsor);

        // The words that hedge may themselves negate ("cannot guarantee"), so only what stands around them is looked at.
        if (segment.Find(Hedge()) is { Success: true } maybe)
            return new Finding(NegatedBefore(s, maybe.Index) || NegatedAfter(After(s, maybe.Index + maybe.Length, whole)) ? Reading.Mention : Reading.Possible, s, sponsor.Index, Phrase(maybe));

        // A statement that offers: one of the shapes on the list, standing unqualified.
        if (Offered(segment, body, from > 0 || !segment.CutBefore, company) is { } offered)
        {
            var reading = offered.Reading == Reading.Offer && heading is { Kind: HeadingKind.Refusing } ? Reading.Mention : offered.Reading;
            return new Finding(reading, s, from + offered.Shape.Index, Phrase(body.Substring(offered.Shape.Index, offered.Shape.Length)));
        }

        // The words as an item: under a heading that says what is offered, beside a tick, or among other benefits
        // ("competitive salary, visa sponsorship, relocation package"). Anywhere else they do not say that it is offered.
        if (!isTheJob && !segment.Cut && IsItem(body) && !Negation().IsMatch(body) && !Doubt().IsMatch(body))
        {
            // "Visa sponsorship for senior roles only" is offered to some.
            var reading = Restricted().IsMatch(body) || ConditionAfter().IsMatch(body) ? Reading.Possible : Reading.Offer;
            if (heading is { Kind: HeadingKind.Offering }) return UnderHeading(reading, heading, from, s, sponsor);
            // With no heading at all, a line of benefits says so by its words; a single one could be anything.
            if (TickFirst().IsMatch(body) || heading is null && PureList().IsMatch(body) && Benefit().Matches(body).Count >= 2 && !Duty().IsMatch(body))
                return new Finding(reading, s, sponsor.Index, Phrase(sponsor));
        }

        // In a title the words are set apart on purpose ("Engineer (Visa Sponsorship)"). A job that is about
        // sponsorship ("HR Advisor - Visa Sponsorship") does not thereby offer it.
        if (segment.IsTitle && !segment.Cut && !HrTitle().IsMatch(s) && !Negation().IsMatch(s) && First(segment, TitleTag(), TitleSponsored()) is { } tag)
            return Found(Reading.Offer, tag);

        // A company that holds a sponsor licence can sponsor; whether it does so for this role is not said. One that
        // holds none cannot.
        if (segment.Find(LicensedSponsor()) is { Success: true } licensed)
        {
            if (NegatedBefore(s, licensed.Index)) return Found(Reading.Refusal, licensed);
            return Found(Negation().IsMatch(Near(s, licensed, whole)) ? Reading.Mention : Reading.Possible, licensed);
        }

        return mention;
    }

    /// <summary>An item with the heading it stands under. A heading from an earlier line is shown with it.</summary>
    private static Finding UnderHeading(Reading reading, Heading heading, int from, string sentence, Match sponsor)
    {
        if (from > 0) return new Finding(reading, sentence, sponsor.Index, Phrase(sponsor));
        var both = $"{heading.Text.TrimEnd(':', '.', '?', '!', ' ')}: {sentence}";
        return new Finding(reading, both, both.Length - sentence.Length + sponsor.Index, Phrase(sponsor));
    }

    /// <summary>No word of sponsoring: help with a visa, or a right to work that is asked for. Never more than possible.</summary>
    private static Finding? ReadVisaHelp(Segment segment, Match visa)
    {
        var s = segment.Text;
        var scope = segment.Scope;
        // "Visa" is also a card scheme.
        if (!visa.Success || PaymentContext().IsMatch(scope)) return null;
        var mention = new Finding(Reading.Mention, s, visa.Index, Phrase(visa));
        if (scope.Contains('?') || !segment.CutBefore && Inversion().IsMatch(s)) return mention;
        if (First(segment, RefusalNoVisaHelp(), RefusalNoVisaSupport(), RefusalNoOneWhoNeeds()) is { } refused)
            return new Finding(Reading.Refusal, s, refused.Index, Phrase(refused));
        // What the applicant must have or do says nothing about what the employer offers.
        if (ApplicantDuty().IsMatch(scope)) return mention;
        if (segment.Find(VisaSupport()) is not { Success: true } help) return mention;
        var clear = !Negation().IsMatch(help.Value) && !NegatedBefore(s, help.Index) && !Doubt().IsMatch(Before(s, help.Index, !segment.Cut)) && !NegatedAfter(After(s, help.Index + help.Length, !segment.Cut));
        return new Finding(clear ? Reading.Possible : Reading.Mention, s, help.Index, Phrase(help));
    }

    /// <summary>"Label: value", "Label - value", "Label (value)" in one line.</summary>
    private static Finding? ReadLabelLine(string s)
    {
        var line = LabelLine().Match(s);
        if (!line.Success) line = LabelInBrackets().Match(s);
        if (!line.Success) return null;
        var value = line.Groups["value"];
        return ReadLabel(line.Groups["label"].Value.Trim().TrimEnd('?', ' '), value.Value.Trim(), s, value.Index);
    }

    /// <summary>
    /// A label and its value. The label must be one of the forms a posting uses to say whether sponsorship is offered
    /// ("Visa sponsorship", "Is visa sponsorship available for this role", "Employer will sponsor"); "Sponsorship
    /// required: No" speaks of the applicant, and is not one. The value decides.
    /// </summary>
    private static Finding? ReadLabel(string label, string value, string sentence, int valueIndex)
    {
        if (!LabelForm().IsMatch(label)) return null;
        Reading reading;
        if (NegativeValue().IsMatch(value)) reading = Reading.Refusal;
        else if (PositiveValue().IsMatch(value)) reading = Reading.Offer;
        else if (PossibleValue().IsMatch(value)) reading = Reading.Possible;
        else if (PositiveStart().Match(value) is { Success: true } yes)
        {
            // "Yes, for senior roles only", "available, but not for contractors": the value goes on, and what follows counts.
            var tail = value[yes.Length..];
            reading = Negation().IsMatch(tail) || Doubt().IsMatch(tail) ? Reading.Mention
                : Restricted().IsMatch(tail) || Hedge().IsMatch(tail) || ConditionAfter().IsMatch(tail) ? Reading.Possible : Reading.Offer;
        }
        else return null;

        return new Finding(reading, sentence, valueIndex, Phrase(value));
    }

    /// <summary>What stands before a colon, when it says that the rest is offered or is not: "Benefits: ...", "Not included: ...".</summary>
    private static (Heading Heading, int From)? LeadIn(string s)
    {
        var colon = s.IndexOf(':');
        if (colon <= 0 || colon >= s.Length - 1) return null;
        var before = s[..colon];
        var kind = KindOf(before);
        if (kind == HeadingKind.Neutral) return null;
        var from = colon + 1;
        while (from < s.Length && s[from] == ' ') from++;
        return (new Heading(before, kind), from);
    }

    /// <summary>Whether a line says that what follows it is offered, is not offered, or neither.</summary>
    private static HeadingKind KindOf(string heading)
    {
        var text = heading.Trim().TrimEnd(':', '.', ' ');
        // Most lines have none of the words that either kind of heading is made of.
        if (!HeadingHint().IsMatch(text)) return HeadingKind.Neutral;
        if (RefusingHeading().IsMatch(text)) return HeadingKind.Refusing;
        // "What's in it for you?" names what is offered. Any other question asks, and so does a line that has the
        // reader choose or answer ("Which benefits matter to you:", "Current compensation:"). A line about duties, or
        // about what the employer sells ("Our package for clients includes:"), names something else.
        if (OfferingQuestion().IsMatch(text)) return HeadingKind.Offering;
        if (text.Contains('?') || Negation().IsMatch(text) || Doubt().IsMatch(text) || Duty().IsMatch(text) || AsksTheReader().IsMatch(text) || AboutSomethingElse().IsMatch(text)) return HeadingKind.Neutral;
        return OfferingHeading().IsMatch(text) ? HeadingKind.Offering : HeadingKind.Neutral;
    }

    /// <summary>The words on their own, at the start of a line, or as one of several things named together, without a verb.</summary>
    private static bool IsItem(string body) =>
        BareItem().IsMatch(body) || LeadingItem().IsMatch(body) || ListMember().IsMatch(body) && PureList().IsMatch(body);
}
