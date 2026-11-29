using System.Net;
using System.Text.RegularExpressions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Reads what a posting says about visa sponsorship with fixed rules, one sentence at a time, and keeps the sentence
/// the status rests on. A sentence that refuses sponsorship outweighs one that offers it. Help with relocation is not
/// sponsorship and is recorded separately. The rules read English only, and a status is a reading of the text: it
/// says nothing about whether the reader would be granted a visa.
/// </summary>
public static partial class SponsorshipClassifier
{
    /// <summary>Raised whenever a rule changes, so that statuses read by earlier rules are read again.</summary>
    public const int Version = 1;

    private const int MaxTextLength = 200_000;
    private const int MaxSentenceLength = 1_000;
    private const int MaxPhraseLength = 100;

    private const string Sp = @"sponsor(?:s|ed|ing|ship|ships)?";
    private const string VisaTerm = @"(?:visas?|work[- ]permits?|work authori[sz]ation|employment authori[sz]ation|blue card|skilled worker|tier 2|h-?1b|residence permits?|immigration)";

    // A word inside one statement. A word that turns the sentence ("but", "however") or opens a condition ends it.
    private const string Word = @"(?!(?:but|however|although|though|while|whereas|if|unless|until|when|whether)\b)[\w'/&+-]+";

    private const string Gap1 = "(?:" + Word + "[ ,]+){0,1}?";
    private const string Gap2 = "(?:" + Word + "[ ,]+){0,2}?";
    private const string Gap3 = "(?:" + Word + "[ ,]+){0,3}?";
    private const string Gap4 = "(?:" + Word + "[ ,]+){0,4}?";
    private const string Gap6 = "(?:" + Word + "[ ,]+){0,6}?";

    private const string Neg = @"(?:cannot|can't|can not|unable to|not able to|not in a position to|won't|will not|would not|wouldn't|do not|don't|does not|doesn't|are not|aren't|is not|isn't|not currently|no longer|never|not)(?!\s+(?:only|just|merely)\b)";
    private const string Giving = @"(?:offer|offering|provide|providing|give|giving|support|supporting|consider|considering|accept|accepting|assist|assisting|help|helping|handle|cover|facilitate|arrange|process|entertain)";

    // Words that may stand between "sponsorship" and what is said of it: "sponsorship for this role is unfortunately not ...".
    // Anything else, such as "if", "who" or "candidates", starts a statement about something other than the sponsorship.
    private const string Filler = @"(?:is|are|was|will|would|can|could|be|being|unfortunately|sadly|regrettably|currently|presently|generally|typically|usually|normally|therefore|also|at|this|that|time|point|stage|moment|for|the|role|position|job|vacancy|opportunity|post|and|or|relocation|assistance|support|packages?|a|an|option|something|we|of|any|kind)";

    // What may stand between "no" and "sponsorship": "no relocation or visa sponsorship", but not "no fee and visa sponsorship".
    private const string Kind = @"(?:visas?|work|permits?|work-permits?|employer|company|immigration|relocation|or|and|h-?1b|tier|2|skilled|worker|blue|card|current|future|further|additional|uk|us|eu)";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private enum Reading { Mention, Possible, Offer, Refusal }

    private sealed record Finding(Reading Reading, string Sentence, int Index, string Phrase);

    /// <summary>What the text says. <paramref name="now"/> is recorded as the time the text was read.</summary>
    public static SponsorshipEvidence Classify(string? title, string? description, string? location, string source, string? url, DateTimeOffset now)
    {
        Finding? refusal = null, offer = null, possible = null, mention = null;
        string? relocation = null;

        foreach (var sentence in Sentences(title, description, location))
        {
            if (relocation is null && Relocation().Match(sentence) is { Success: true } moved) relocation = Excerpt(sentence, moved.Index);
            switch (Read(sentence))
            {
                case { Reading: Reading.Refusal } found: refusal ??= found; break;
                case { Reading: Reading.Offer } found: offer ??= found; break;
                case { Reading: Reading.Possible } found: possible ??= found; break;
                case { } found: mention ??= found; break;
            }
        }

        var decisive = refusal ?? offer ?? possible ?? mention;
        var status = decisive?.Reading switch
        {
            Reading.Refusal => SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE,
            Reading.Offer => SponsorshipStatus.EXPLICITLY_AVAILABLE,
            Reading.Possible => SponsorshipStatus.POSSIBLE_OR_CONSIDERED,
            Reading.Mention => SponsorshipStatus.UNKNOWN,
            _ => SponsorshipStatus.NOT_MENTIONED
        };
        // A posting that both refuses and offers is read as a refusal, and the other sentence is kept so that the user sees both.
        var other = refusal is null ? null : offer ?? possible;

        return new SponsorshipEvidence(
            status,
            decisive?.Phrase,
            source,
            now,
            decisive is null ? null : Excerpt(decisive.Sentence, decisive.Index),
            string.IsNullOrWhiteSpace(url) ? null : url.Trim(),
            Version,
            relocation,
            other is null ? null : Excerpt(other.Sentence, other.Index));
    }

    /// <summary>
    /// The evidence to use for a job now. What the current rules read, or what the user chose, is used as it stands;
    /// evidence from earlier rules is read again from the stored text. The user's status survives a new reading.
    /// </summary>
    public static SponsorshipEvidence For(Job job, DateTimeOffset now) =>
        job.Sponsorship is { ClassifierVersion: Version } current
            ? current
            : Reread(job.Sponsorship, job.Title, job.Description, job.Location, job.Source, job.Url, now);

    /// <summary>Reads a posting whose text may have changed, and keeps a status that the user chose.</summary>
    public static SponsorshipEvidence Reread(SponsorshipEvidence? earlier, string? title, string? description, string? location, string source, string? url, DateTimeOffset now)
    {
        var read = Classify(title, description, location, source, url, now);
        return earlier?.Correction is { } correction
            ? read with { Status = earlier.Status, Correction = correction with { ReadFromPosting = read.Status } }
            : read;
    }

    private static Finding? Read(string sentence)
    {
        if (!TopicHint().IsMatch(sentence)) return null;
        var sponsor = SponsorWord().Match(sentence);
        var visa = VisaContext().Match(sentence);

        if (sponsor.Success)
        {
            // "We sponsor the local meetup" and "our sponsor bank" are not about a visa.
            if (!visa.Success && (!EmploymentSponsorship().IsMatch(sentence) || OtherSponsorship().IsMatch(sentence))) return null;

            if (First(sentence, RefusalNoSponsorship(), RefusalWithoutSponsorship(), RefusalCannotSponsor(), RefusalDoNotOffer(),
                    RefusalSponsorshipNot(), RefusalNotEligible(), RefusalNotConsidered(), RefusalThreshold(), RefusalLabel()) is { } no)
                return new Finding(Reading.Refusal, sentence, no.Index, Phrase(no));
            // A question asks; it does not offer.
            if (sentence.Contains('?'))
                return new Finding(Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));
            // A negation earlier in the same clause that no rule above recognised leaves the sentence unclear:
            // "we have not decided whether sponsorship will be offered" is neither an offer nor a refusal.
            if (Hedge().Match(sentence) is { Success: true } maybe)
                return new Finding(NegatedBefore(sentence, maybe.Index) ? Reading.Mention : Reading.Possible, sentence, sponsor.Index, Phrase(maybe));
            if (First(sentence, OfferAvailable(), OfferWeSponsor(), OfferWeOffer(), OfferSponsored(), OfferLabel()) is { } yes)
                return new Finding(NegatedBefore(sentence, yes.Index) ? Reading.Mention : Reading.Offer, sentence, yes.Index, Phrase(yes));
            // The start of a line, or one of several things in a list: "Visa sponsorship for you and your family",
            // "pension, visa sponsorship, relocation". A list can be of things that are not offered, so a negation
            // anywhere in the sentence leaves it unclear.
            if (First(sentence, OfferLeading(), OfferListItem()) is not null)
                return new Finding(Negation().IsMatch(sentence) ? Reading.Mention : Reading.Offer, sentence, sponsor.Index, Phrase(sponsor));
            // A company that holds a sponsor licence can sponsor. Whether it does so for this role is not said.
            if (LicensedSponsor().Match(sentence) is { Success: true } licensed)
                return new Finding(Reading.Possible, sentence, licensed.Index, Phrase(licensed));
            // A statement about what the applicant needs says nothing about what the employer offers.
            if (Need().IsMatch(sentence))
                return new Finding(Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));
            // A line of its own, as in a list of benefits or a title: "Visa sponsorship", "Engineer (visa sponsorship)".
            return new Finding(visa.Success && WordCount(sentence) <= 6 ? Reading.Offer : Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));
        }

        // No word of sponsoring: help with a visa, a Blue Card, or a right to work that is asked for.
        if (!visa.Success || PaymentContext().IsMatch(sentence)) return null;
        if (First(sentence, RefusalDoNotOffer(), RefusalNoVisaSupport()) is { } refused)
            return new Finding(Reading.Refusal, sentence, refused.Index, Phrase(refused));
        if (VisaSupport().Match(sentence) is { Success: true } help)
            return new Finding(NegatedBefore(sentence, help.Index) ? Reading.Mention : Reading.Possible, sentence, help.Index, Phrase(help));
        return new Finding(Reading.Mention, sentence, visa.Index, Phrase(visa));
    }

    /// <summary>Whether a negation stands between the start of the clause and the words at <paramref name="index"/>.</summary>
    private static bool NegatedBefore(string sentence, int index)
    {
        var before = sentence[..index];
        var breaks = ClauseStart().Matches(before);
        var clause = breaks.Count == 0 ? before : before[(breaks[^1].Index + breaks[^1].Length)..];
        return Negation().IsMatch(clause);
    }

    private static Match? First(string sentence, params Regex[] rules)
    {
        foreach (var rule in rules)
        {
            var match = rule.Match(sentence);
            if (match.Success) return match;
        }

        return null;
    }

    private static string Phrase(Match match)
    {
        var value = match.Value.Trim();
        return value.Length <= MaxPhraseLength ? value : value[..MaxPhraseLength];
    }

    private static int WordCount(string sentence) => WordToken().Matches(sentence).Count;

    /// <summary>The sentence, or the part of a long one around the words that decided.</summary>
    private static string Excerpt(string sentence, int index)
    {
        const int max = SponsorshipEvidence.MaxSnippetLength;
        if (sentence.Length <= max) return sentence;
        var start = Math.Clamp(index - max / 3, 0, sentence.Length - (max - 2));
        var part = sentence.Substring(start, max - 2).Trim();
        return (start > 0 ? "…" : "") + part + (start + max - 2 < sentence.Length ? "…" : "");
    }

    private static IEnumerable<string> Sentences(string? title, string? description, string? location)
    {
        if (Clean(title) is { Length: > 0 } heading) yield return Limit(heading);
        var text = Clean(description);
        if (text.Length > MaxTextLength) text = text[..MaxTextLength];
        foreach (var part in SentenceEnd().Split(text))
        {
            var sentence = Spaces().Replace(part, " ").Trim().TrimStart('-', '–', '—', '*', '•', ' ');
            if (sentence.Length > 0) yield return Limit(sentence);
        }

        if (Clean(location) is { Length: > 0 } place) yield return Limit(place);
    }

    private static string Limit(string sentence) => sentence.Length <= MaxSentenceLength ? sentence : sentence[..MaxSentenceLength];

    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        // A tag that ends a block ends a sentence; any other tag stands inside one.
        var plain = WebUtility.HtmlDecode(Tag().Replace(BlockTag().Replace(text, "\n"), " "));
        return plain.Replace('\u2019', '\'').Replace('\u2018', '\'').Replace('\u00A0', ' ').Trim();
    }

    [GeneratedRegex(@"</?(?:p|br|li|ul|ol|div|h[1-6]|tr|td|th|table|section|article|header|footer|blockquote)\b[^>]{0,200}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"</?[a-zA-Z][^>]{0,200}>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}.'#+/&-]*")]
    private static partial Regex WordToken();

    // A full stop, question mark or exclamation mark before a new sentence, a line break, a bullet, a dash that
    // starts a list item, or a semicolon. "e.g. visa" stays one sentence, because no capital letter follows.
    [GeneratedRegex(@"(?<=[.!?])\s+(?=[\p{Lu}\p{N}""'(\[])|\s*[\r\n]+\s*|\s*[•·●▪■◦]\s*|\s+[-–—*]\s+(?=\p{Lu})|;\s+")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"sponsor|visa|work[- ]permit|blue card|right to work|authori[sz]|immigration|relocat|h-?1b|tier 2|skilled worker|residence permit", Options)]
    private static partial Regex TopicHint();

    [GeneratedRegex(@"\b" + Sp + @"\b", Options)]
    private static partial Regex SponsorWord();

    [GeneratedRegex(@"\b(?:visas?|work[- ]permits?|work authori[sz]ation|employment authori[sz]ation|authori[sz]ed to work|right to work|eligib\w+ to work|permission to work|blue card|skilled worker|tier 2|h-?1b|residence permits?|immigration)\b", Options)]
    private static partial Regex VisaContext();

    // "Visa" is also a card scheme.
    [GeneratedRegex(@"\b(?:mastercard|maestro|amex|american express|card schemes?|card networks?|payments?|visa inc|visa direct|visa europe|acquir\w+|issuer|issuing|interchange|pci)\b|visa\s*/\s*mastercard", Options)]
    private static partial Regex PaymentContext();

    // Sponsoring said of an employer and an employee, where the sentence names no visa.
    [GeneratedRegex(
        @"\bsponsorship\s+(?:is|are|will|would|can|cannot|can't|may|might|could|not|isn't|available|offered|provided|required|needed|considered|possible|unavailable|now|for\s+(?:this|the)\s+(?:role|position|job)|for\s+(?:employment|candidates|applicants))\b"
        + @"|\b(?:require|requires|required|requiring|need|needs|needing|needed|offer|offers|offering|provide|provides|providing|consider|considering|eligible for|qualify for|qualifies for|without|no|employer|employment|company)\s+(?:[\w'-]+\s+){0,2}?sponsorship\b"
        + @"|\bsponsor(?:s|ing)?\s+(?:you|your|candidates|applicants|employees|talent|international|foreign|overseas|non-\w+|work|employment)\b"
        + @"|\b(?:will|can|cannot|can't|can not|unable to|able to|happy to|glad to|willing to|ready to|prepared to|position to|do not|don't|does not|doesn't|won't|will not|not)\s+(?:[\w'-]+\s+){0,2}?sponsor\b"
        + @"|\b(?:licen[cs]ed|registered|recogni[sz]ed|approved)\s+sponsor\b|\bsponsor(?:ship)?\s+licen[cs]e\b|\bsponsorship\s*[:–—-]", Options)]
    private static partial Regex EmploymentSponsorship();

    // Sponsoring of events, brands, projects, training and the like.
    [GeneratedRegex(
        @"\bsponsor(?:s|ed|ing|ship|ships)?\s+(?:(?:of|for|our|the|a|an|your|local|tech|industry|community|further|professional|relevant|aws|azure|microsoft|google)\s+){0,3}(?:events?|conferences?|meetups?|hackathons?|communit(?:y|ies)|charit(?:y|ies)|open[- ]source|podcasts?|newsletters?|brands?|partners?|deals?|sales|revenue|banks?|teams?|clubs?|awards?|scholarships?|program(?:me)?s?|experience|packages?\s+(?:to|for)\s+brands?|certifications?|certificates?|trainings?|courses?|education|stud(?:y|ies)|degrees?|mba|learning|development|talks?|memberships?|exams?|qualifications?|tuition|lunch(?:es)?|dinners?)\b"
        + @"|\b(?:executive|project|program|programme|business|clinical|trial|study|financial|event|title|headline|gold|platinum|corporate)\s+sponsors?\b"
        + @"|\bsponsored\s+(?:content|posts?|ads?|links?|products?)\b", Options)]
    private static partial Regex OtherSponsorship();

    [GeneratedRegex(@"\b(?:no|not any|zero)\s+(?:" + Kind + @"[ ,]+){0,4}" + Sp + @"\b", Options)]
    private static partial Regex RefusalNoSponsorship();

    [GeneratedRegex(@"\bwithout\s+(?:the\s+)?(?:need\s+(?:for|of)\s+|requiring\s+|needing\s+|any\s+)?(?:(?:current|future|present|employer|company|visa|work[- ]permit|immigration|or|and|now|additional|further)\s+){0,5}" + Sp + @"\b", Options)]
    private static partial Regex RefusalWithoutSponsorship();

    [GeneratedRegex(@"\b" + Neg + @"\s+" + Gap2 + @"sponsor(?:s|ing)?\b", Options)]
    private static partial Regex RefusalCannotSponsor();

    [GeneratedRegex(@"\b" + Neg + @"\s+" + Gap2 + Giving + @"\s+" + Gap4 + "(?:" + Sp + "|" + VisaTerm + @")\b", Options)]
    private static partial Regex RefusalDoNotOffer();

    [GeneratedRegex(@"\bsponsorship,?\s+(?:" + Filler + @"[ ,]+){0,7}?(?:not|never|unavailable|cannot|can't|unable|isn't|aren't|won't|wouldn't)\b", Options)]
    private static partial Regex RefusalSponsorshipNot();

    [GeneratedRegex(@"(?:(?:\bnot|n't)\s+(?:be\s+)?(?:eligible|qualify|qualified|open|available)|\bineligible)\s+(?:for|to)\s+" + Gap3 + Sp + @"\b", Options)]
    private static partial Regex RefusalNotEligible();

    [GeneratedRegex(@"\b" + Sp + @"\s+(?:[\w'-]+\s+){0,6}?(?:not|cannot|can't|unable|won't)\s+(?:[\w'-]+\s+){0,2}?(?:consider|considered|accept|accepted|progress|progressed|proceed|process|processed|shortlist|shortlisted)\b", Options)]
    private static partial Regex RefusalNotConsidered();

    [GeneratedRegex(@"(?:\bnot|n't)\s+meet\s+" + Gap6 + Sp + @"\b", Options)]
    private static partial Regex RefusalThreshold();

    [GeneratedRegex(@"\b" + Sp + @"\s*[:–—-]\s*(?:no|none|not|n/a|unavailable)\b", Options)]
    private static partial Regex RefusalLabel();

    [GeneratedRegex(@"\b(?:no|without)\s+" + Gap2 + @"(?:visa|immigration|work[- ]permit)\s+(?:support|assistance|help)\b", Options)]
    private static partial Regex RefusalNoVisaSupport();

    [GeneratedRegex(
        @"\b(?:may\s+(?:be|also|offer|provide|sponsor|consider)|might|could\s+(?:be|offer|provide|sponsor|consider)|possibly|possible|potentially|consider|considers|considered|considering|consideration|case[- ]by[- ]case|subject to|depending on|depends on|in (?:some|certain) cases|exceptional (?:candidates?|cases?|circumstances)|for the right candidate|open to|(?:can|to) be discussed|negotiable"
        + @"|(?:welcomes?|encourages?)\s+(?:applications|applicants|candidates|people|talent|those)|no guarantee|(?:cannot|can't|can not|unable to|not)\s+(?:be\s+)?(?:guarantee|guaranteed|promise|promised))\b", Options)]
    private static partial Regex Hedge();

    [GeneratedRegex(@"\b(?:licen[cs]ed|registered|recogni[sz]ed|approved|certified)\s+(?:(?:visa|skilled worker|uk|home office)\s+){0,2}sponsor\b|\bsponsor(?:ship)?\s+licen[cs]e\b|\b(?:skilled worker|tier 2)\s+(?:visa\s+)?sponsor\b", Options)]
    private static partial Regex LicensedSponsor();

    [GeneratedRegex(@"\b" + Sp + @"\s+" + Gap6 + @"(?:(?:is|are|will be|can be)\s+)?(?:available|offered|provided|included|guaranteed|on offer)\b", Options)]
    private static partial Regex OfferAvailable();

    // "We can sponsor" says what is sponsored only by what follows: a visa, the people hired, or nothing more.
    // "We can sponsor your certification" is not about a visa.
    [GeneratedRegex(
        @"\b(?:will|can|do|does|able to|happy to|glad to|ready to|pleased to|gladly|actively|also|proudly|we|company|employer|firm)\s+" + Gap1 + @"sponsor(?:s|ing)?"
        + @"(?:\s*(?:[.!)]|$)|\s+(?:for|in)\s+(?:this|the)\s+(?:role|position|job)\b|\s+" + Gap4 + "(?:" + VisaTerm + @"|candidates?|applicants?|employees|hires|talent|engineers|developers|professionals|you(?!r))\b)", Options)]
    private static partial Regex OfferWeSponsor();

    [GeneratedRegex(@"(?:\b(?:offer|offers|offering|offered|provide|provides|providing|provided|include|includes|including|with|plus|and|get|receive|receives|benefit from|supported by|comes with|eligible for|qualif(?:y|ies) for)|[+&])\s+" + Gap3 + "(?:" + VisaTerm + @"\s+)?sponsorship\b", Options)]
    private static partial Regex OfferWeOffer();

    [GeneratedRegex(@"\bvisa[- ]sponsor(?:ed|ing)\b|\bsponsored\s+(?:work\s+)?visa\b|\b(?:visa|work[- ]permit|blue card)\s+sponsorship\s+(?:jobs?|roles?|positions?|opportunit(?:y|ies)|package)\b", Options)]
    private static partial Regex OfferSponsored();

    [GeneratedRegex(@"\b" + Sp + @"\s*[:–—-]\s*(?:yes|available|provided|offered|included)\b", Options)]
    private static partial Regex OfferLabel();

    // A line that begins with it, as lists of benefits do: "Visa sponsorship for you and your family".
    [GeneratedRegex(@"^(?:(?:full|free|complete|company|employer)\s+)?" + VisaTerm + @"\s+sponsorship\s+(?:for|and|plus|including|incl\.?|with)\b", Options)]
    private static partial Regex OfferLeading();

    // One item of a list: after the start, a comma, a colon or "and", and before a comma, "and" or the end.
    [GeneratedRegex(@"(?:^|[,;:(/|]\s*|\b(?:and|plus)\s+)(?:(?:full|free|complete)\s+)?" + VisaTerm + @"\s+sponsorship\s*(?:$|[,;.)/|+&]|(?:and|plus)\b)", Options)]
    private static partial Regex OfferListItem();

    [GeneratedRegex(@"\b(?:require|requires|required|requiring|need|needs|needed|needing)\s+" + Gap3 + Sp + @"\b|\b" + Sp + @"\s+(?:(?:is|are)\s+)?(?:required|needed)\b|\b(?:whether|if you|do you|will you|are you|would you)\b", Options)]
    private static partial Regex Need();

    [GeneratedRegex(
        @"\b(?:visa|immigration|work[- ]permit|blue card)\s+(?:support|assistance|help|guidance|services?)\b"
        + @"|\b(?:support|supports|supporting|assist|assists|assisting|assistance|help|helps|helping|guidance)\s+" + Gap3 + @"(?:with|for|on|in)\s+" + Gap3 + @"(?:visas?|work[- ]permits?|immigration|blue card)\b"
        + @"|\b(?:support|supports|handle|handles|arrange|arranges|take care of|takes care of|cover|covers|pay for|pays for)\s+" + Gap2 + @"(?:visas?|work[- ]permits?|immigration)\b"
        + @"|\b(?:eu\s+)?blue card\b", Options)]
    private static partial Regex VisaSupport();

    [GeneratedRegex(@"\brelocat(?:e|es|ed|ing|ion)\b", Options)]
    private static partial Regex Relocation();

    [GeneratedRegex(@"[,:;]\s+|\s+[-–—]\s+|\b(?:but|however|although|though|while|whereas)\b", Options)]
    private static partial Regex ClauseStart();

    // Words that take back what a sentence seems to offer. "Stopped" and "nothing" are not negations in grammar, and count here.
    [GeneratedRegex(@"\b(?:not|never|no|cannot|unable|without|neither|nor|nothing|none|stopped|ceased|discontinued)\b(?!\s+(?:only|just|merely)\b)|n't\b(?!\s+(?:only|just|merely)\b)", Options)]
    private static partial Regex Negation();
}
