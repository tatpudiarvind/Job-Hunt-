using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>How one sentence, list item or label is read.</summary>
public static partial class SponsorshipClassifier
{
    private static Finding? Read(Segment segment, string? company, bool isTheJob, string jobTitle)
    {
        var text = segment.Text;

        // A label whose value follows it on the next line, in the next cell or as the next sentence:
        // "Visa sponsorship" / "No", "Do you offer visa sponsorship?" / "Yes".
        if (segment.Next is { } value && !segment.Cut)
        {
            // "Q: Do you offer visa sponsorship?" / "A: No." The marks are not part of the question or of the answer.
            var label = QuestionMark().Replace(text.TrimEnd('?', ':', '.', ' '), "");
            var answer = AnswerMark().Replace(value.Trim(), "");
            if (ReadLabel(label, answer, $"{label}: {answer}", label.Length + 2) is { } decided) return decided with { FromNext = true };
        }

        return ReadSentence(segment, company, isTheJob, jobTitle);
    }

    private static Finding? ReadSentence(Segment segment, string? company, bool isTheJob, string jobTitle)
    {
        var s = segment.Text;
        // A sentence is in view as a whole. Of a long run only a part is, and a rule looks a fixed way around what it found.
        var whole = !segment.Cut;
        var sponsor = segment.Find(SponsorWord());
        var visa = segment.Find(VisaContext());
        if (!sponsor.Success) return ReadVisaHelp(segment, visa, company);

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

        // A negation that is itself denied ("there's no reason we can't sponsor") refuses nothing. A refusal for some
        // ("we do not sponsor visas for internships", "some roles are not eligible") is one for this posting only
        // when the job is one of them, which its title says or nothing does.
        if (First(segment, RefusalMarked(), RefusalNoSponsorship(), RefusalNeitherNor(), RefusalCannotSponsor(), RefusalSponsorNone(), RefusalDoNotOffer(), RefusalHaveNone(),
                RefusalNotEligible(), RefusalNotConsidered(), RefusalThreshold(), RefusalNotSomethingWeDo(), RefusalDoNotApply(), RefusalOnlyApplyIf(), RefusalOutOfTheQuestion()) is { } no
            && !Denied().IsMatch(Before(s, no.Index, whole)))
            return Found(IsForOthers(s, no, whole, jobTitle) ? Reading.Mention : Reading.Refusal, no);

        // A value right after the words, inside a longer line: "Remote: yes, visa sponsorship: no". "Requires
        // sponsorship: No" speaks of the applicant, and "information on visa sponsorship: not available" of something else.
        if (segment.Find(RefusalLabel()) is { Success: true } valued && !NotALabel().IsMatch(s[ClauseStart(s, valued.Index)..valued.Index]))
            return Found(Reading.Refusal, valued);

        // The same with a value that says yes, where the words are one of several labels in the line: "Relocation: No
        // Visa sponsorship: Yes", "Remote: yes, visa sponsorship: yes".
        if (!segment.Cut && segment.Find(OfferLabel()) is { Success: true } said && AfterAValue().IsMatch(s[..said.Index]))
            return Found(Reading.Offer, said);

        // "Sponsorship is available, but not for this role."
        if (segment.Find(RefusalNotThisRole()) is { Success: true } notHere)
            return new Finding(Reading.Refusal, s, notHere.Groups["no"].Index, Phrase(notHere.Groups["no"].Value));

        // "Without sponsorship" says that the role is for people who need none, where it is asked of the applicant
        // ("must be able to work in the UK without sponsorship"). As a condition, a preference or a question of
        // either case ("with or without sponsorship") it does not, and neither does it as a fact about someone
        // ("EU nationals can work in Ireland without sponsorship", "how hard it is to move without sponsorship").
        if (segment.Find(RefusalWithoutSponsorship()) is { Success: true } without)
            return Softened().IsMatch(Near(s, without, whole)) || !AskedOfTheApplicant().IsMatch(Near(s, without, whole)) ? mention : Found(Reading.Refusal, without);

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

        // A box that is not ticked, or words that are struck out, say neither that it is offered nor that it is not.
        if (!segment.Cut && Unticked().IsMatch(body)) return mention;

        // "What we don't offer:" / "Visa sponsorship". The two are shown together, as the posting means them.
        if (heading is { Kind: HeadingKind.Refusing } && !Negation().IsMatch(body) && (IsItem(body) || WordCount(body) <= MaxItemWords))
            return UnderHeading(Reading.Refusal, heading, from, s, sponsor);

        // The words that hedge may themselves negate ("cannot guarantee"), so only what stands around them is looked at.
        // A sentence that asks the applicant something ("please tell us whether ...") or names what the person hired
        // should know ("knowledge of visa sponsorship is considered an advantage") says nothing of what is offered.
        if (segment.Find(Hedge()) is { Success: true } maybe)
        {
            var open = NegatedBefore(s, maybe.Index) || NegatedAfter(After(s, maybe.Index + maybe.Length, whole)) || AsksTheApplicant().IsMatch(scope) || KnowledgeOfIt().IsMatch(scope);
            return new Finding(open ? Reading.Mention : Reading.Possible, s, sponsor.Index, Phrase(maybe));
        }

        // A statement that offers: one of the shapes on the list, standing unqualified. Under a heading that hedges
        // or restricts ("Benefits may include:"), it is offered to some, or perhaps.
        if (Offered(segment, body, from > 0 || !segment.CutBefore, company, isTheJob || heading is { Kind: HeadingKind.Duties }) is { } offered)
        {
            var reading = offered.Reading != Reading.Offer ? offered.Reading
                : heading is { Kind: HeadingKind.Refusing } ? Reading.Mention
                : heading is { Kind: HeadingKind.Qualified } ? Reading.Possible : Reading.Offer;
            return new Finding(reading, s, from + offered.Shape.Index, Phrase(body.Substring(offered.Shape.Index, offered.Shape.Length)));
        }

        // The words as an item: under a heading that says what is offered, beside a tick, or among other benefits
        // ("competitive salary, visa sponsorship, relocation package"). Anywhere else they do not say that it is offered.
        if (!isTheJob && !segment.Cut && IsItem(body) && !Negation().IsMatch(body) && !Doubt().IsMatch(body))
        {
            // "Visa sponsorship for senior roles only" is offered to some.
            var reading = Restricted().IsMatch(body) || ConditionAfter().IsMatch(body) ? Reading.Possible : Reading.Offer;
            if (heading is { Kind: HeadingKind.Offering }) return UnderHeading(reading, heading, from, s, sponsor);
            if (heading is { Kind: HeadingKind.Qualified }) return UnderHeading(Reading.Possible, heading, from, s, sponsor);
            // With no heading at all, a line of benefits says so by its words, and it begins with one: "Our
            // competitors offer a pension, bonuses and visa sponsorship" begins with someone else, and "Run payroll,
            // pension, bonus, visa sponsorship" with a duty. A single benefit could be anything.
            if (TickFirst().IsMatch(body) || heading is null && IsPureList(body) && Benefit().Matches(body).Count >= 2 && !Duty().IsMatch(body) && BenefitFirst().IsMatch(body))
                return new Finding(reading, s, sponsor.Index, Phrase(sponsor));
        }

        // In a title the words are set apart on purpose ("Engineer (Visa Sponsorship)"). A job that is about
        // sponsorship ("HR Advisor - Visa Sponsorship") does not thereby offer it.
        if (segment.IsTitle && !segment.Cut && !HrTitle().IsMatch(s) && !Negation().IsMatch(s) && First(segment, TitleTag(), TitleSponsored()) is { } tag)
            return Found(Restricted().IsMatch(s) ? Reading.Possible : Reading.Offer, tag);

        // A company that holds a sponsor licence can sponsor; whether it does so for this role is not said. One that
        // holds none cannot.
        if (segment.Find(LicensedSponsor()) is { Success: true } licensed)
        {
            if (NegatedBefore(s, licensed.Index)) return Found(Reading.Refusal, licensed);
            // A licence that is planned, applied for or awaited is not held.
            var held = !Negation().IsMatch(Near(s, licensed, whole)) && !NotYetHeld().IsMatch(Before(s, licensed.Index, whole));
            return Found(held ? Reading.Possible : Reading.Mention, licensed);
        }

        return mention;
    }

    /// <summary>
    /// Whether a refusal names others than the people this posting is for: a kind of role right after it ("... for
    /// internships") that the title of the job does not name, or some roles as its subject ("some roles are not ...").
    /// </summary>
    private static bool IsForOthers(string s, Match refusal, bool whole, string jobTitle)
    {
        if (SomeRoles().IsMatch(s[ClauseStart(s, refusal.Index)..refusal.Index])) return true;
        var named = ForOthers().Match(SameClause(After(s, refusal.Index + refusal.Length, whole)));
        if (!named.Success) return false;
        // "Intern" for "internships", "contr" for "contractors": the beginning of the word is what a title shares with it.
        var kind = named.Groups["kind"].Value;
        return kind.Length == 0 || !jobTitle.Contains(kind[..Math.Min(kind.Length, 5)], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>An item with the heading it stands under. A heading from an earlier line is shown with it.</summary>
    private static Finding UnderHeading(Reading reading, Heading heading, int from, string sentence, Match sponsor)
    {
        if (from > 0) return new Finding(reading, sentence, sponsor.Index, Phrase(sponsor));
        var both = $"{heading.Text.TrimEnd(':', '.', '?', '!', ' ')}: {sentence}";
        return new Finding(reading, both, both.Length - sentence.Length + sponsor.Index, Phrase(sponsor));
    }

    /// <summary>No word of sponsoring: help with a visa, or a right to work that is asked for. Never more than possible.</summary>
    private static Finding? ReadVisaHelp(Segment segment, Match visa, string? company)
    {
        var s = segment.Text;
        var scope = segment.Scope;
        // "Visa" is also a card scheme.
        if (!visa.Success || PaymentContext().IsMatch(scope)) return null;
        // It is also the name of an employer: "Visa is an equal opportunity employer."
        if (company is not null && company.TrimStart().StartsWith("Visa", StringComparison.Ordinal) && visa.Value == "Visa" && !VisaMatter().IsMatch(s[visa.Index..])) return null;
        // "You will help customers with visa applications" is the work of the person hired.
        if (HelpsOthers().IsMatch(scope)) return null;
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
        // A value that asks, or a mark that says neither yes nor no, leaves it open.
        if (value.Contains('?') || UnknownValue().IsMatch(value)) reading = Reading.Mention;
        // "No (unless exceptional)" leaves a door open.
        else if (NegativeValue().IsMatch(value)) reading = ValueException().IsMatch(value) ? Reading.Possible : Reading.Refusal;
        else if (PositiveValue().IsMatch(value)) reading = Reading.Offer;
        else if (PossibleValue().IsMatch(value)) reading = Reading.Possible;
        else if (PositiveStart().Match(value) is { Success: true } yes)
        {
            // "Yes, for senior roles only", "available, but not for contractors", "Yes (senior roles)": the value
            // goes on, and what follows counts. Only words that are known to leave a statement as it is leave this one.
            var tail = value[yes.Length..];
            var plain = SafeTail().IsMatch(tail.Trim(' ', ',', ';', ':', '(', ')', '-', '–', '—'));
            // A condition or a doubt after the yes ("Yes, if eligible", "Yes (depends on the role)") is on no such list.
            reading = Negation().IsMatch(tail) || Unconfirmed().IsMatch(tail) ? Reading.Mention : plain ? Reading.Offer : Reading.Possible;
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
        // "Responsibilities", "What you'll do": what stands under it is the work of the person hired.
        if (DutyHeading().IsMatch(text)) return HeadingKind.Duties;
        // Most lines have none of the words that either kind of heading is made of.
        if (!HeadingHint().IsMatch(text)) return HeadingKind.Neutral;
        if (RefusingHeading().IsMatch(text)) return HeadingKind.Refusing;
        // "What's in it for you?" names what is offered. Any other question asks, and so does a line that has the
        // reader choose or answer ("Which benefits matter to you:", "Current compensation:"). A line about duties, or
        // about what the employer sells ("Our package for clients includes:"), names something else.
        if (OfferingQuestion().IsMatch(text)) return HeadingKind.Offering;
        if (text.Contains('?') || Negation().IsMatch(text) || Doubt().IsMatch(text) || Duty().IsMatch(text) || AsksTheReader().IsMatch(text) || AboutSomethingElse().IsMatch(text)) return HeadingKind.Neutral;
        if (!OfferingHeading().IsMatch(text)) return HeadingKind.Neutral;
        // "Benefits may include", "Benefits for senior hires only", "Benefits (depending on location)".
        return QualifiedHeading().IsMatch(text) || Restricted().IsMatch(text) || ConditionAfter().IsMatch(text) ? HeadingKind.Qualified : HeadingKind.Offering;
    }

    /// <summary>The words on their own, at the start of a line, or as one of several things named together, without a verb.</summary>
    private static bool IsItem(string body) =>
        BareItem().IsMatch(body) || LeadingItem().IsMatch(body) || ListMember().IsMatch(body) && IsPureList(body);

    /// <summary>
    /// Things named one after the other, and no word that makes a statement of them: words that may stand in a list
    /// (see <c>Plain</c>), with blanks, commas and bars between them. Read word by word, so that the time it takes
    /// grows with the length of the line and with nothing else.
    /// </summary>
    private static bool IsPureList(string body)
    {
        var start = 0;
        while (start < body.Length && !char.IsLetterOrDigit(body[start])) start++;
        var end = body.Length;
        if (end > start && body[end - 1] is '.' or '!') end--;
        if (end <= start) return false;
        var words = 0;
        foreach (var piece in body[start..end].Split(',', '|'))
        {
            var named = false;
            foreach (var word in piece.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (++words > MaxListWords || !PlainWord().IsMatch(word)) return false;
                named = true;
            }

            if (!named) return false;
        }

        return true;
    }
}
