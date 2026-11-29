using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Reads what a posting says about visa sponsorship with fixed rules, and keeps the sentence the status rests on.
/// <para>
/// An offer is the hardest status to reach. A sentence counts as one only when nothing in its own clause, and no
/// clause that follows to take it back, negates it; otherwise it is read as unclear. A refusal outweighs an offer
/// elsewhere in the posting. Reading an offer as unclear costs the user little. Reading a refusal as an offer does not.
/// </para>
/// <para>
/// A list item is read with the heading it stands under ("What we don't offer:"), a label with the value on the next
/// line or in the next table cell ("Visa sponsorship" / "No"), and a sentence broken over two lines as one sentence.
/// Help with relocation is not sponsorship and is recorded separately. The rules read English only, and a status is
/// a reading of the text: it says nothing about whether the reader would be granted a visa.
/// </para>
/// </summary>
public static partial class SponsorshipClassifier
{
    /// <summary>Raised whenever a rule changes, so that statuses read by earlier rules are read again.</summary>
    public const int Version = 2;

    private const int MaxRawLength = 400_000;
    private const int MaxTextLength = 200_000;
    private const int MaxSentenceLength = 1_000;
    // A run longer than a sentence may be is read in parts that overlap, so that a statement cut at the end of one
    // part is whole in the next. Words near a cut may be half a statement ("... we do not offer" | "sponsorship for
    // this role ..."), so what is found within CutMargin characters of a cut is not used: with this overlap, a
    // statement of up to 160 characters stands whole, and further than that from both cuts, in one of the parts.
    private const int WindowOverlap = 400;
    private const int WindowEdge = 60;
    private const int CutMargin = 60;
    private const int MaxPhraseLength = 100;
    private const int MaxHeadingWords = 12;
    private const int MaxItemWords = 8;
    // No rule needs more than a fraction of this. It is a bound for a text that no rule was written for.
    private const int TimeoutMs = 2_000;

    private const string Sp = @"sponsor(?:s|ed|ing|ship|ships)?";
    private const string VisaTerm = @"(?:visas?|work[- ]permits?|work authori[sz]ation|employment authori[sz]ation|blue card|skilled worker|tier 2|h-?1b|residence permits?|immigration)";

    // A word inside one statement. A word that turns the sentence ("but", "however") or opens a condition ends it.
    // The full stop is for abbreviations inside a sentence ("U.S.").
    private const string Word = @"(?!(?:but|however|although|though|while|whereas|if|unless|until|when|whether)\b)[\w'/&+.-]+";

    // Gaps are words and blanks only. A comma, a colon or a bracket starts something else.
    private const string Gap2 = "(?:" + Word + @"\s+){0,2}?";
    private const string Gap3 = "(?:" + Word + @"\s+){0,3}?";
    private const string Gap4 = "(?:" + Word + @"\s+){0,4}?";
    private const string Gap6 = "(?:" + Word + @"\s+){0,6}?";

    private const string Neg = @"(?:cannot|can't|can not|unable to|not able to|not in a position to|won't|will not|would not|wouldn't|do not|don't|does not|doesn't|did not|didn't|are not|aren't|is not|isn't|not currently|no longer|never|not)(?!\s+(?:only|just|merely)\b)";

    // What may stand between a negation and the verb it negates: "do not currently offer", "not able to sponsor",
    // "cannot at present offer". "Don't worry, we offer" and "don't have to handle" have other words there, and are
    // not refusals.
    private const string Aux = @"(?:currently|presently|generally|typically|usually|normally|yet|now|able|to|be|being|in|a|position|actively|ever|going|planning|willing|prepared|at|present|this|the|time|moment|stage|unfortunately|sadly)";
    private const string Giving = @"(?:offer|offering|provide|providing|give|giving|support|supporting|consider|considering|accept|accepting|assist|assisting|help|helping|handle|cover|facilitate|arrange|process|entertain)";

    // What may stand between "no" and "sponsorship": "no relocation or visa sponsorship", but not "no fee and visa sponsorship".
    private const string Kind = @"(?:visas?|work|permits?|work-permits?|employer|company|immigration|relocation|or|and|h-?1b|tier|2|skilled|worker|blue|card|current|future|further|additional|uk|us|eu)";

    // Between "sponsorship" and the word that negates it, anything may stand except a word that already says it is
    // offered, or one that starts another statement: "sponsorship is available for candidates who do not ..." is an
    // offer, and in "we offer sponsorship and do not accept agency CVs" the negation belongs to another verb.
    private const string Between = @"(?!(?:available|offered|provided|included|possible|considered|guaranteed|may|might|who|whom|whose|which|that|if|when|unless|until|because|but|however|although|though|while|whereas|so|we|you|they|it|i|do|does|did)\b)[\w'/&+.-]+";

    private const string People = @"(?:candidates?|applicants?|applications?|those|anyone|individuals?|people|persons?)";
    private const string Cross = @"(?:❌|✗|✘|✖|🚫|⛔)";
    private const string Tick = @"(?:✅|✓|✔|☑)";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private enum Reading { Mention, Possible, Offer, Refusal }

    private sealed record Finding(Reading Reading, string Sentence, int Index, string Phrase);

    /// <summary>
    /// One piece of the text to read: a sentence, a list item or a line. <c>Heading</c> is the line that introduces
    /// the list it stands in, and <c>Next</c> the short line that follows it, which may be its value.
    /// </summary>
    private sealed record Segment(string Text, bool IsTitle = false, bool ListItem = false, string? Heading = null, string? Next = null, bool CutBefore = false, bool CutAfter = false)
    {
        /// <summary>Whether words at this place can be used: not when they stand close to where a long run was cut.</summary>
        public bool Trusts(int index, int length) =>
            (!CutBefore || index >= CutMargin) && (!CutAfter || index + length <= Text.Length - CutMargin);
    }

    /// <summary>A part of a long run, and whether the run goes on before and after it.</summary>
    private readonly record struct Part(string Text, bool CutBefore, bool CutAfter);

    /// <summary>A line of the text: whether it began with a list mark, holds list marks inside, and is short and without a full stop.</summary>
    private sealed record Line(string Text, bool Bullet, bool Inline, bool Short);

    /// <summary>What the text says. <paramref name="now"/> is recorded as the time the text was read.</summary>
    public static SponsorshipEvidence Classify(string? title, string? description, string? location, string source, string? url, DateTimeOffset now)
    {
        var address = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        try
        {
            Finding? refusal = null, offer = null, possible = null, mention = null;
            string? relocation = null;

            foreach (var segment in Segments(title, description, location))
            {
                if (relocation is null && Relocation().Match(segment.Text) is { Success: true } moved) relocation = Excerpt(segment.Text, moved.Index);
                var read = Read(segment);
                if (read is not null && !segment.Trusts(read.Index, read.Phrase.Length)) continue;
                switch (read)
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
                address,
                Version,
                relocation,
                other is null ? null : Excerpt(other.Sentence, other.Index));
        }
        catch (RegexMatchTimeoutException)
        {
            // The text could not be read in the time allowed. Neither an offer nor a refusal nor silence is claimed for it.
            return new SponsorshipEvidence(SponsorshipStatus.UNKNOWN, null, source, now, null, address, Version);
        }
    }

    /// <summary>
    /// The evidence to use for a job now. What the current rules read, or what the user chose, is used as it stands;
    /// evidence from earlier rules is read again from the stored text. The user's status survives a new reading.
    /// </summary>
    public static SponsorshipEvidence For(Job job, DateTimeOffset now)
    {
        if (job.Sponsorship is { ClassifierVersion: Version } current) return current;
        // Every job saved by an earlier version is read again each time it is listed, until it is next saved. Reading
        // takes about two milliseconds for a posting, which for a few hundred of them is a second on every page.
        if (ReadAgain.TryGetValue(job, out var read)) return read;
        return ReadAgain.GetValue(job, stored => Reread(stored.Sponsorship, stored.Title, stored.Description, stored.Location, stored.Source, stored.Url, now));
    }

    /// <summary>
    /// What was read again from a job saved by earlier rules, kept for as long as that job is in memory. A job never
    /// changes (a change makes another job), so what was read from it stays true of it, and the entry goes when the
    /// job does. Its time is the time of the reading, not of each use.
    /// </summary>
    private static readonly ConditionalWeakTable<Job, SponsorshipEvidence> ReadAgain = [];

    /// <summary>Reads a posting whose text may have changed, and keeps a status that the user chose.</summary>
    public static SponsorshipEvidence Reread(SponsorshipEvidence? earlier, string? title, string? description, string? location, string source, string? url, DateTimeOffset now)
    {
        var read = Classify(title, description, location, source, url, now);
        return earlier?.Correction is { } correction
            ? read with { Status = earlier.Status, Correction = correction with { ReadFromPosting = read.Status } }
            : read;
    }

    private static Finding? Read(Segment segment)
    {
        var sentence = segment.Text;
        if (!TopicHint().IsMatch(sentence)) return null;
        var sponsor = SponsorWord().Match(sentence);
        var visa = VisaContext().Match(sentence);

        if (!sponsor.Success)
        {
            // No word of sponsoring: help with a visa, or a right to work that is asked for. "Visa" is also a card scheme.
            if (!visa.Success || PaymentContext().IsMatch(sentence)) return null;
            if (sentence.Contains('?')) return new Finding(Reading.Mention, sentence, visa.Index, Phrase(visa));
            if (First(sentence, RefusalNoVisaHelp(), RefusalNoVisaSupport(), RefusalNoOneWhoNeeds()) is { } refused)
                return new Finding(Reading.Refusal, sentence, refused.Index, Phrase(refused));
            // What the applicant must have or do says nothing about what the employer offers.
            if (ApplicantDuty().IsMatch(sentence)) return new Finding(Reading.Mention, sentence, visa.Index, Phrase(visa));
            if (VisaSupport().Match(sentence) is { Success: true } help)
                return new Finding(Unqualified(sentence, help) ? Reading.Possible : Reading.Mention, sentence, help.Index, Phrase(help));
            return new Finding(Reading.Mention, sentence, visa.Index, Phrase(visa));
        }

        // "We sponsor the local meetup", "our sponsor bank" and "event sponsorship" are not about a visa, with or without
        // the word "visa" beside them. The word alone with a value after it ("Sponsorship" / "No") is a posting's own label.
        var labelled = segment.Next is { } answer && BareLabel().IsMatch(sentence)
            && (NegativeValue().IsMatch(answer) || PositiveValue().IsMatch(answer) || PossibleValue().IsMatch(answer));
        var employment = labelled || EmploymentSponsorship().IsMatch(sentence);
        var otherKind = OtherSponsorship().IsMatch(sentence);
        if (!visa.Success && (!employment || otherKind)) return null;
        if (visa.Success && otherKind && !employment) return null;

        // A question asks; it does not state.
        if (sentence.Contains('?')) return new Finding(Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));

        // A label whose value stands on the next line or in the next cell: "Visa sponsorship" / "No".
        if (labelled)
        {
            var value = segment.Next!;
            var both = $"{sentence.TrimEnd(':', '.', ' ')}: {value}";
            var reading = NegativeValue().IsMatch(value) ? Reading.Refusal : PositiveValue().IsMatch(value) ? Reading.Offer : Reading.Possible;
            return new Finding(reading, both, 0, value);
        }

        if (First(sentence, RefusalMarked(), RefusalLabel(), RefusalNoSponsorship(), RefusalWithoutSponsorship(), RefusalCannotSponsor(), RefusalDoNotOffer(),
                RefusalNotEligible(), RefusalNotConsidered(), RefusalThreshold(), RefusalNotSomethingWeDo(), RefusalDoNotApply()) is { } no)
            return new Finding(Reading.Refusal, sentence, no.Index, Phrase(no));

        // "Sponsorship ... is not available". When the clause first offers something ("we offer sponsorship and
        // relocation is not included"), the negation may belong to what follows, so the sentence is left to the rules below.
        if (RefusalSponsorshipNot().Match(sentence) is { Success: true } after && !OfferedBefore(sentence, after.Index))
            return new Finding(Reading.Refusal, sentence, after.Index, Phrase(after));

        // "Candidates who do not require sponsorship": the role is for people who need none. As a condition ("if you do
        // not require ...") or a preference it is not a refusal.
        if (NoNeed().Match(sentence) is { Success: true } noNeed)
            return new Finding(Softened().IsMatch(sentence) ? Reading.Mention : Reading.Refusal, sentence, noNeed.Index, Phrase(noNeed));

        // The words that hedge may themselves negate ("cannot guarantee"), so only what stands around them is looked at.
        if (Hedge().Match(sentence) is { Success: true } maybe)
            return new Finding(NegatedBefore(sentence, maybe.Index) || NegatedAfter(sentence, maybe.Index + maybe.Length) ? Reading.Mention : Reading.Possible, sentence, sponsor.Index, Phrase(maybe));

        // Several rules can find words that look like an offer. The sentence is one when any of them stands unqualified;
        // when every one of them is negated or taken back, it is unclear.
        var offered = false;
        foreach (var rule in (Regex[])[OfferAvailable(), OfferWeSponsor(), OfferWeOffer(), OfferSponsored(), OfferLabel()])
        {
            var yes = rule.Match(sentence);
            if (!yes.Success) continue;
            if (Unqualified(sentence, yes)) return new Finding(Reading.Offer, sentence, yes.Index, Phrase(yes));
            offered = true;
        }

        if (offered) return new Finding(Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));

        // The start of a line, or one of several things in a list: "Visa sponsorship for you and your family",
        // "pension, visa sponsorship, relocation". A list can be of things that are not offered, so the heading it
        // stands under decides, and a negation anywhere in the sentence leaves it unclear.
        if (First(sentence, OfferLeading(), OfferListItem()) is not null)
            return Listed(segment, sponsor);

        // A company that holds a sponsor licence can sponsor; whether it does so for this role is not said. One that
        // holds none cannot.
        if (LicensedSponsor().Match(sentence) is { Success: true } licensed)
        {
            if (NegatedBefore(sentence, licensed.Index)) return new Finding(Reading.Refusal, sentence, licensed.Index, Phrase(licensed));
            return new Finding(Negation().IsMatch(sentence) ? Reading.Mention : Reading.Possible, sentence, licensed.Index, Phrase(licensed));
        }

        // A statement about what the applicant needs says nothing about what the employer offers.
        if (Need().IsMatch(sentence)) return new Finding(Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));

        // The words alone. In a title they are set apart on purpose ("Engineer (Visa Sponsorship)"); in a list they are an
        // item of it. Anywhere else they do not say that sponsorship is offered.
        if (visa.Success && (segment.IsTitle ? TitleTag().IsMatch(sentence) : segment.ListItem && BareLabel().IsMatch(sentence)))
            return Listed(segment, sponsor);

        return new Finding(Reading.Mention, sentence, sponsor.Index, Phrase(sponsor));
    }

    /// <summary>An item of a list, or the words set apart in a title: an offer unless the heading or the item itself says otherwise.</summary>
    private static Finding Listed(Segment segment, Match sponsor)
    {
        var sentence = segment.Text;
        if (segment.Heading is { } heading && Negation().IsMatch(heading))
        {
            // "What we don't offer:" / "Visa sponsorship". The two are shown together, as the posting means them.
            var both = $"{heading.TrimEnd(':', ' ')}: {sentence}";
            return new Finding(Reading.Refusal, both, both.Length - sentence.Length + sponsor.Index, Phrase(sponsor));
        }

        return new Finding(Negation().IsMatch(sentence) ? Reading.Mention : Reading.Offer, sentence, sponsor.Index, Phrase(sponsor));
    }

    /// <summary>
    /// Whether the words that were matched stand as they are: no negation inside them, none before them in their
    /// clause, none after them in their clause, and no later clause that takes them back.
    /// </summary>
    private static bool Unqualified(string sentence, Match match) =>
        !Negation().IsMatch(match.Value) && !NegatedBefore(sentence, match.Index) && !NegatedAfter(sentence, match.Index + match.Length);

    /// <summary>Whether a negation stands between the start of the clause and the words at <paramref name="index"/>.</summary>
    private static bool NegatedBefore(string sentence, int index) => Negation().IsMatch(ClauseBefore(sentence, index));

    /// <summary>Whether the clause has already offered something before the words at <paramref name="index"/>.</summary>
    private static bool OfferedBefore(string sentence, int index) => OfferVerb().IsMatch(ClauseBefore(sentence, index));

    private static string ClauseBefore(string sentence, int index)
    {
        var before = sentence[..index];
        var breaks = ClauseStart().Matches(before);
        return breaks.Count == 0 ? before : before[(breaks[^1].Index + breaks[^1].Length)..];
    }

    /// <summary>
    /// Whether what follows the words at <paramref name="end"/> negates them: in the rest of their own clause
    /// ("we sponsor visas for no one"), or in a later clause that takes them back ("..., though not for contractors",
    /// "... but not for this role"). A later clause about something else ("... and do not accept agency CVs",
    /// "..., so don't hesitate to apply") does not.
    /// </summary>
    private static bool NegatedAfter(string sentence, int end)
    {
        var rest = sentence[end..];
        var next = ClauseEnd().Match(rest);
        var sameClause = next.Success ? rest[..next.Index] : rest;
        return Negation().IsMatch(sameClause) || TakenBack().IsMatch(rest);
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

    private static string Phrase(Match match) => Phrase(match.Value);

    private static string Phrase(string value)
    {
        value = value.Trim();
        return value.Length <= MaxPhraseLength ? value : value[..MaxPhraseLength];
    }

    private static int WordCount(string text) => WordToken().Matches(text).Count;

    /// <summary>The sentence, or the part of a long one around the words that decided.</summary>
    private static string Excerpt(string sentence, int index)
    {
        const int max = SponsorshipEvidence.MaxSnippetLength;
        if (sentence.Length <= max) return sentence;
        var start = Math.Clamp(index - max / 3, 0, sentence.Length - (max - 2));
        var part = sentence.Substring(start, max - 2).Trim();
        return (start > 0 ? "…" : "") + part + (start + max - 2 < sentence.Length ? "…" : "");
    }

    /// <summary>
    /// The title, then the description line by line and sentence by sentence, then the location. A line is given the
    /// heading of the list it stands in and the short line that follows it, which the rules need to read it.
    /// </summary>
    private static IEnumerable<Segment> Segments(string? title, string? description, string? location)
    {
        foreach (var heading in Clean(title).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            foreach (var part in Windows(heading)) yield return new Segment(part.Text, IsTitle: true, CutBefore: part.CutBefore, CutAfter: part.CutAfter);

        var lines = Lines(Clean(description));
        string? current = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var next = i + 1 < lines.Count ? lines[i + 1] : null;
            var previous = i > 0 ? lines[i - 1] : null;
            // A line that is neither a list item nor short ends the list that a heading introduced.
            if (!line.Bullet && !line.Short) current = null;
            var listItem = line.Bullet || line.Short && (current is not null || previous is { Short: true } || next is { Short: true } || next is { Bullet: true });
            var value = next is { Short: true } ? next.Text : null;

            var parts = SentenceEnd().Split(line.Text).Select(part => part.Trim().TrimStart('-', '–', '—', '*', '•', ' ')).Where(part => part.Length > 0).ToList();
            for (var p = 0; p < parts.Count; p++)
            {
                var last = p == parts.Count - 1;
                foreach (var window in Windows(parts[p]))
                    yield return new Segment(window.Text, ListItem: listItem && parts.Count == 1 || line.Inline, Heading: current, Next: last ? value : null,
                        CutBefore: window.CutBefore, CutAfter: window.CutAfter);
            }

            // A line that ends in a colon, or a short line right before a list, introduces what follows.
            if (parts.Count > 0 && (line.Text.EndsWith(':') || line.Short && !line.Bullet && next is { Bullet: true }) && WordCount(parts[^1]) <= MaxHeadingWords)
                current = parts[^1];
        }

        foreach (var place in Clean(location).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            foreach (var part in Windows(place)) yield return new Segment(part.Text, CutBefore: part.CutBefore, CutAfter: part.CutAfter);
    }

    private static List<Line> Lines(string text)
    {
        var raw = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<Line>(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var mark = ListMark().Match(raw[i]);
            var body = mark.Success ? raw[i][mark.Length..] : raw[i];
            // A sentence broken over two lines is one sentence: the first part does not end, and the second begins in lower case.
            while (i + 1 < raw.Length && body.Length <= MaxSentenceLength && Unfinished().IsMatch(body) && Continuation().IsMatch(raw[i + 1]))
                body += " " + raw[++i];
            if (body.Length == 0) continue;
            var words = WordCount(body);
            var closed = body[^1] is '.' or '!' or '?';
            lines.Add(new Line(body, mark.Success, InlineMark().IsMatch(body), words > 0 && words <= MaxItemWords && !closed));
        }

        return lines;
    }

    /// <summary>
    /// The text as it is when it is short enough; otherwise parts of it that overlap, each cut at a blank where one is
    /// near. The parts start at fixed steps, so their number is bounded by the length of the text.
    /// </summary>
    private static IEnumerable<Part> Windows(string text)
    {
        if (text.Length <= MaxSentenceLength)
        {
            if (text.Length > 0) yield return new Part(text, false, false);
            yield break;
        }

        for (var start = 0; start < text.Length; start += MaxSentenceLength - WindowOverlap)
        {
            var end = Math.Min(text.Length, start + MaxSentenceLength);
            var from = start;
            if (start > 0 && text.IndexOf(' ', start, Math.Min(WindowEdge, end - start)) is >= 0 and var first) from = first + 1;
            var to = end;
            if (end < text.Length && text.LastIndexOf(' ', end - 1, Math.Min(WindowEdge, end - from)) is var last && last > from) to = last;
            if (to > from) yield return new Part(text[from..to], start > 0, end < text.Length);
            if (end >= text.Length) yield break;
        }
    }

    /// <summary>
    /// The text without tags, with every run of blanks as one blank and every line break as one line break. Done in
    /// one pass, so that the time does not grow faster than the text.
    /// </summary>
    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        if (text.Length > MaxRawLength) text = text[..MaxRawLength];
        // A tag that ends a block ends a line; any other tag stands inside one.
        var plain = WebUtility.HtmlDecode(Tag().Replace(BlockTag().Replace(text, "\n"), " "));
        var builder = new StringBuilder(Math.Min(plain.Length, MaxTextLength));
        bool blank = false, lineBreak = false;
        foreach (var raw in plain)
        {
            var ch = raw switch { '\u2019' or '\u2018' => '\'', '\u00A0' or '\u200B' or '\uFEFF' => ' ', _ => raw };
            if (ch is '\n' or '\r' or '\u2028' or '\u2029' or '\f' or '\v') { lineBreak = true; continue; }
            if (char.IsWhiteSpace(ch)) { blank = true; continue; }
            if (builder.Length > 0) builder.Append(lineBreak ? "\n" : blank ? " " : "");
            blank = lineBreak = false;
            builder.Append(ch);
            if (builder.Length >= MaxTextLength) break;
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"</?(?:p|br|li|ul|ol|div|h[1-6]|tr|td|th|table|section|article|header|footer|blockquote|dt|dd|dl)\b[^>]{0,200}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"</?[a-zA-Z][^>]{0,200}>", RegexOptions.None, TimeoutMs)]
    private static partial Regex Tag();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}.'#+/&-]*", RegexOptions.None, TimeoutMs)]
    private static partial Regex WordToken();

    // The mark that begins a list item. A tick or a cross is not one: it says something, and stays in the text.
    [GeneratedRegex(@"^(?:[-–—*•·●▪■◦‣▸►○]+|\d{1,2}[.)])\s+", RegexOptions.None, TimeoutMs)]
    private static partial Regex ListMark();

    [GeneratedRegex(@"[•·●▪■◦‣▸►]", RegexOptions.None, TimeoutMs)]
    private static partial Regex InlineMark();

    // A line of some length that does not end where a sentence or a heading ends.
    [GeneratedRegex(@"^(?=.{20})(?=(?:\S+\s+){3}).*[^.!?:;)\]]$", RegexOptions.None, TimeoutMs)]
    private static partial Regex Unfinished();

    [GeneratedRegex(@"^\p{Ll}", RegexOptions.None, TimeoutMs)]
    private static partial Regex Continuation();

    // Inside a line: a full stop, question mark or exclamation mark before a new sentence, a list mark, a dash that
    // starts a list item, or a semicolon. No sentence ends after an abbreviation ("U.S. visa", "e.g. visas").
    [GeneratedRegex(@"(?<=[.!?])(?<!\b\p{L}\.)(?<!\b(?i:e\.g|i\.e|etc|incl|approx|inc|ltd|co|corp|mr|ms|mrs|dr|st|vs|no)\.)\s+(?=[\p{Lu}\p{N}""'(\[])|\s*[•·●▪■◦‣▸►]\s*|\s+[-–—*]\s+(?=\p{Lu})|;\s+", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"sponsor|visa|work[- ]permit|blue card|right to work|authori[sz]|eligib\w* to work|permission to work|immigration|relocat|h-?1b|tier 2|skilled worker|residence permit", Options, TimeoutMs)]
    private static partial Regex TopicHint();

    [GeneratedRegex(@"\b" + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex SponsorWord();

    [GeneratedRegex(@"\b(?:visas?|work[- ]permits?|work authori[sz]ation|employment authori[sz]ation|authori[sz]ed to work|right to work|eligib\w+ to work|permission to work|blue card|skilled worker|tier 2|h-?1b|residence permits?|immigration|certificates? of sponsorship)\b", Options, TimeoutMs)]
    private static partial Regex VisaContext();

    // "Visa" is also a card scheme.
    [GeneratedRegex(@"\b(?:mastercard|maestro|amex|american express|card schemes?|card networks?|payments?|visa inc|visa direct|visa europe|acquir\w+|issuer|issuing|interchange|pci|merchants?|cardholders?|transactions?|settlement|chargebacks?|debit|credit cards?|checkout)\b|visa\s*/\s*mastercard", Options, TimeoutMs)]
    private static partial Regex PaymentContext();

    // Sponsoring said of an employer and an employee, where the sentence names no visa.
    [GeneratedRegex(
        @"\bsponsorship\s+(?:is|are|will|would|can|cannot|can't|may|might|could|not|isn't|won't|available|offered|provided|required|needed|considered|possible|unavailable|now|n/a|for\s+(?:this|the)\s+(?:role|position|job|contract|vacancy|opportunity|post|opening)|for\s+(?:employment|candidates|applicants))\b"
        + @"|\b(?:require|requires|required|requiring|need|needs|needing|needed|offer|offers|offering|provide|provides|providing|consider|considering|eligible for|qualify for|qualifies for|without|no|employer|employment|company)\s+(?:[\w'-]+\s+){0,2}?sponsorship\b"
        + @"|\bsponsor(?:s|ing)?\s+(?:you|your|candidates|applicants|employees|talent|international|foreign|overseas|non-\w+|work|employment)\b"
        + @"|\b(?:will|can|cannot|can't|can not|unable to|able to|happy to|glad to|willing to|ready to|prepared to|position to|do not|don't|does not|doesn't|won't|will not|not)\s+(?:[\w'-]+\s+){0,2}?sponsor\b"
        // "We are not sponsoring at this time", "this role cannot be sponsored": nothing follows that could be an event or a course.
        + @"|\b(?:not|no longer|never|unable to|cannot|can't|won't|don't|doesn't|stopped|ceased)\s+(?:be\s+|currently\s+|presently\s+)?sponsor(?:ing|ed)\b(?=\s*(?:[.!,;)]|$|at\s+(?:this|the)\s+(?:time|moment)|right\s+now|currently|for\s+this|this\s+(?:role|position|year)))"
        + @"|\b(?:licen[cs]ed|registered|recogni[sz]ed|approved)\s+sponsor\b|\bsponsor(?:ship)?\s+licen[cs]e\b|\bsponsorship\s*[:–—-]", Options, TimeoutMs)]
    private static partial Regex EmploymentSponsorship();

    // Sponsoring of events, brands, projects, training and the like.
    [GeneratedRegex(
        @"\bsponsor(?:s|ed|ing|ship|ships)?\s+(?:(?:of|for|our|the|a|an|your|local|tech|industry|community|further|professional|relevant|aws|azure|microsoft|google)\s+){0,3}(?:events?|conferences?|meetups?|hackathons?|communit(?:y|ies)|charit(?:y|ies)|open[- ]source|podcasts?|newsletters?|brands?|partners?|deals?|sales|revenue|banks?|teams?|clubs?|awards?|scholarships?|program(?:me)?s?|experience|packages?\s+(?:to|for)\s+brands?|certifications?|certificates?|trainings?|courses?|education|stud(?:y|ies)|degrees?|mba|learning|development|talks?|memberships?|exams?|qualifications?|tuition|lunch(?:es)?|dinners?)\b"
        + @"|\b(?:executive|project|program|programme|business|clinical|trial|study|financial|event|title|headline|gold|platinum|corporate|brand|sports?|media)\s+sponsor(?:s|ship|ships)?\b"
        + @"|\bsponsored\s+(?:content|posts?|ads?|links?|products?)\b", Options, TimeoutMs)]
    private static partial Regex OtherSponsorship();

    // A cross beside the words, as lists of benefits use it.
    [GeneratedRegex(Cross + @"\s*(?:[\w'-]+\s+){0,3}?" + Sp + @"\b|\b" + Sp + @"(?:\s+[\w'-]+){0,2}?\s*" + Cross, Options, TimeoutMs)]
    private static partial Regex RefusalMarked();

    // A label and its value in one line: "Visa sponsorship: No", "Visa sponsorship available: No", "Visa sponsorship
    // (not available)", "Sponsorship N/A". The value ends there: "sponsorship (no relocation)" is not one.
    [GeneratedRegex(@"\b" + Sp + @"(?:\s+(?:available|offered|provided|possible|supported|support))?\s*(?:[:=]\s*|\s[–—-]\s*|\(\s*)(?:(?:unfortunately|sadly|currently)\s+)?(?:(?:no|none|false|unavailable|n/a)(?=\s*(?:[).,;!]|$))|not\s+(?:available|offered|provided|possible|supported|applicable|included)\b|not\s*[).]?\s*$)|\b" + Sp + @"\s+(?:n/a|not applicable|unavailable|none)(?![\w/])", Options, TimeoutMs)]
    private static partial Regex RefusalLabel();

    // "No sponsorship is required" speaks of what the applicant needs, not of what is offered.
    [GeneratedRegex(@"\b(?:no|not any|zero)\s+(?:" + Kind + @"\s+){0,4}" + Sp + @"\b(?!\s+(?:(?:is|are)\s+)?(?:required|needed|necessary)\b)", Options, TimeoutMs)]
    private static partial Regex RefusalNoSponsorship();

    [GeneratedRegex(@"\bwithout\s+(?:the\s+)?(?:need\s+(?:for|of)\s+|requiring\s+|needing\s+|any\s+)?(?:(?:current|future|present|employer|company|visa|work[- ]permit|immigration|or|and|now|additional|further)\s+){0,5}" + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalWithoutSponsorship();

    // The negation governs the verb itself: only an adverb or an auxiliary may stand between them.
    [GeneratedRegex(@"\b(?:" + Neg + @"|stopped|ceased|discontinued|paused|suspended)\s+(?:" + Aux + @"\s+){0,3}sponsor(?:s|ed|ing)?\b", Options, TimeoutMs)]
    private static partial Regex RefusalCannotSponsor();

    [GeneratedRegex(@"\b" + Neg + @"\s+(?:" + Aux + @"\s+){0,3}" + Giving + @"\s+" + Gap4 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalDoNotOffer();

    [GeneratedRegex(@"\bsponsorship,?\s+(?:" + Between + @",?\s+){0,7}?(?:not|never|unavailable|cannot|can't|unable|isn't|aren't|won't|wouldn't|no longer|no more|stopped|ceased|discontinued|withdrawn)\b(?!\s+(?:only|just|merely|limited|restricted|required|needed|necessary|an?\s+(?:problem|issue|concern|obstacle|barrier))\b)", Options, TimeoutMs)]
    private static partial Regex RefusalSponsorshipNot();

    [GeneratedRegex(@"(?:(?:\bnot|n't)\s+(?:be\s+)?(?:eligible|qualify|qualified|open|available)|\bineligible)\s+(?:for|to)\s+" + Gap3 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNotEligible();

    // People who need sponsorship are not considered. The sponsorship must be what those people need: a sentence that
    // offers it and refuses something else ("we offer sponsorship and do not accept agency CVs") is not one of these.
    [GeneratedRegex(@"\b" + People + @"\s+" + Gap3 + @"(?:requir\w+|need\w*|seek\w*|with)\s+" + Gap3 + Sp + @"\s+" + Gap6 + @"(?:not|cannot|can't|unable|won't)\s+" + Gap3 + @"(?:consider(?:ed)?|accept(?:ed)?|progress(?:ed)?|proceed|process(?:ed)?|shortlist(?:ed)?|taken|supported|eligible)\b", Options, TimeoutMs)]
    private static partial Regex RefusalNotConsidered();

    [GeneratedRegex(@"(?:\bnot|n't)\s+meet\s+" + Gap6 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalThreshold();

    // "Sponsorship is something we do not offer."
    [GeneratedRegex(@"\b" + Sp + @"\s+(?:is\s+|isn't\s+)?(?:not\s+)?(?:something|a\s+thing|an\s+option)\s+(?:that\s+)?(?:we|they|the\s+company|the\s+employer)\s+(?:(?:currently|presently)\s+)?" + Neg + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNotSomethingWeDo();

    // "Please do not apply if you require sponsorship."
    [GeneratedRegex(@"\b(?:do not|don't|should not|shouldn't|need not)\s+apply\s+if\s+you\s+(?:(?:will|would|currently|now)\s+)?(?:require|need)\s+" + Gap3 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalDoNotApply();

    // Without a word of sponsoring: no help with a visa.
    [GeneratedRegex(@"\b" + Neg + @"\s+(?:" + Aux + @"\s+){0,3}" + Giving + @"\s+" + Gap3 + @"(?:visas?|work[- ]permits?|immigration)\s+(?:support|assistance|help|sponsorship|applications?|processing|costs?|fees?)\b", Options, TimeoutMs)]
    private static partial Regex RefusalNoVisaHelp();

    [GeneratedRegex(@"\b(?:no|without)\s+" + Gap2 + @"(?:visa|immigration|work[- ]permit)\s+(?:support|assistance|help)\b", Options, TimeoutMs)]
    private static partial Regex RefusalNoVisaSupport();

    // "We cannot support candidates who require a visa."
    [GeneratedRegex(@"\b" + Neg + @"\s+(?:" + Aux + @"\s+){0,3}" + Giving + @"\s+" + People + @"\s+(?:(?:who|that)\s+)?(?:requir\w+|need\w*)\s+" + Gap2 + VisaTerm + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNoOneWhoNeeds();

    // "Candidates who do not require sponsorship", "must not need visa sponsorship".
    [GeneratedRegex(@"\b(?:who|that|must|should|can|could|will|would|do|does|to)\s*(?:not|n't)\s+(?:(?:currently|now|ever|already)\s+)?(?:require|need)\s+" + Gap3 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex NoNeed();

    // A condition or a preference, which makes a sentence about people who need no sponsorship something less than a refusal.
    [GeneratedRegex(@"\b(?:if|whether|unless|in case|prefer\w*|ideally|advantage\w*|desirable|a plus|bonus)\b", Options, TimeoutMs)]
    private static partial Regex Softened();

    [GeneratedRegex(
        @"\b(?:may\s+(?:be|also|offer|provide|sponsor|consider)|might|could\s+(?:be|offer|provide|sponsor|consider)|possibly|possible|potentially|consider|considers|considered|considering|consideration|case[- ]by[- ]case|subject to|depending on|depends on|in (?:some|certain) cases|exceptional (?:candidates?|cases?|circumstances)|for the right candidate|open to|(?:can|to) be discussed|negotiable"
        + @"|(?:welcomes?|encourages?)\s+(?:applications|applicants|candidates|people|talent|those)|no guarantee|(?:cannot|can't|can not|unable to|not)\s+(?:be\s+)?(?:guarantee|guaranteed|promise|promised))\b", Options, TimeoutMs)]
    private static partial Regex Hedge();

    [GeneratedRegex(@"\b(?:licen[cs]ed|registered|recogni[sz]ed|approved|certified)\s+(?:(?:visa|skilled worker|uk|home office)\s+){0,2}sponsor\b|\bsponsor(?:ship)?\s+licen[cs]e\b|\b(?:skilled worker|tier 2)\s+(?:visa\s+)?sponsor\b", Options, TimeoutMs)]
    private static partial Regex LicensedSponsor();

    [GeneratedRegex(@"\b" + Sp + @"\s+" + Gap6 + @"(?:(?:is|are|will be|can be)\s+)?(?:available|offered|provided|included|guaranteed|on offer)\b", Options, TimeoutMs)]
    private static partial Regex OfferAvailable();

    // "We can sponsor" says what is sponsored only by what follows: a visa, the people hired, or nothing more.
    // "We can sponsor your certification" is not about a visa.
    [GeneratedRegex(
        @"\b(?:will|can|do|does|able to|happy to|glad to|ready to|pleased to|gladly|actively|also|proudly|we|company|employer|firm)\s+(?:" + Word + @"\s+){0,1}?sponsor(?:s|ing)?"
        + @"(?:\s*(?:[.!)]|$)|\s+(?:for|in)\s+(?:this|the)\s+(?:role|position|job)\b|\s+" + Gap4 + "(?:" + VisaTerm + @"|candidates?|applicants?|employees|hires|talent|engineers|developers|professionals|you(?!r))\b)", Options, TimeoutMs)]
    private static partial Regex OfferWeSponsor();

    // "With sponsorship requirements" and "with sponsorship needs" speak of the applicant, not of an offer.
    [GeneratedRegex(@"(?:\b(?:offer|offers|offering|offered|provide|provides|providing|provided|include|includes|including|with|plus|and|get|receive|receives|benefit from|supported by|comes with|eligible for|qualif(?:y|ies) for)|[+&])\s+" + Gap3 + "(?:" + VisaTerm + @"\s+)?sponsorship\b(?!\s+(?:requirements?|needs?|status|issues?|questions?|restrictions?|limitations?)\b)", Options, TimeoutMs)]
    private static partial Regex OfferWeOffer();

    [GeneratedRegex(@"\bvisa[- ]sponsor(?:ed|ing)\b|\bsponsored\s+(?:work\s+)?visa\b|\b(?:visa|work[- ]permit|blue card)\s+sponsorship\s+(?:jobs?|roles?|positions?|opportunit(?:y|ies)|package)\b", Options, TimeoutMs)]
    private static partial Regex OfferSponsored();

    [GeneratedRegex(@"\b" + Sp + @"(?:\s+(?:available|offered|provided|possible|supported))?\s*[:(–—=-]\s*(?:yes\b|available\b|provided\b|offered\b|included\b|true\b|" + Tick + ")", Options, TimeoutMs)]
    private static partial Regex OfferLabel();

    // A line that begins with it, as lists of benefits do: "Visa sponsorship for you and your family".
    [GeneratedRegex(@"^(?:" + Tick + @"\s*)?(?:(?:full|free|complete|company|employer)\s+)?" + VisaTerm + @"\s+sponsorship\s+(?:for|and|plus|including|incl\.?|with)\b", Options, TimeoutMs)]
    private static partial Regex OfferLeading();

    // One item of a list inside a sentence: after a comma, a colon or "and", and before a comma, "and" or the end.
    [GeneratedRegex(@"(?:[,;:(/|]\s*|\b(?:and|plus)\s+)(?:(?:full|free|complete)\s+)?" + VisaTerm + @"\s+sponsorship\s*(?:$|[,;.)/|+&]|(?:and|plus)\b)|^(?:(?:full|free|complete)\s+)?" + VisaTerm + @"\s+sponsorship\s*(?:[,;/|+&]|(?:and|plus)\b)", Options, TimeoutMs)]
    private static partial Regex OfferListItem();

    // The words and nothing else: a label, a list item, a table cell.
    [GeneratedRegex(@"^(?:" + Tick + @"\s*)?(?:(?:full|free|complete|company|employer|uk|us|eu)\s+)?(?:" + VisaTerm + @"\s+)?" + Sp + @"(?:\s+(?:available|offered|provided|possible|supported|support|package|assistance))?\s*[:.]?$", Options, TimeoutMs)]
    private static partial Regex BareLabel();

    // In a title, the words set apart from the name of the job: "Engineer (Visa Sponsorship)", "Engineer - Visa Sponsorship", "Engineer | Visa Sponsorship".
    [GeneratedRegex(@"(?:[(\[|–—/]|\s-\s|,)\s*(?:with\s+)?(?:(?:full|uk|us|eu)\s+)?" + VisaTerm + @"\s+" + Sp + @"\s*[)\]]?\s*$|^" + VisaTerm + @"\s+" + Sp + @"\s*(?:[|–—/:]|\s-\s)", Options, TimeoutMs)]
    private static partial Regex TitleTag();

    [GeneratedRegex(@"^[^\p{L}\p{N}❌✗✘✖]*(?:no|none|nope|not\s+(?:available|offered|provided|possible|supported|applicable|included)|n/a|unavailable|false|" + Cross + @")[^\p{L}\p{N}]*$", Options, TimeoutMs)]
    private static partial Regex NegativeValue();

    [GeneratedRegex(@"^[^\p{L}\p{N}✅✓✔☑]*(?:yes|available|offered|provided|included|supported|true|" + Tick + @")[^\p{L}\p{N}]*$", Options, TimeoutMs)]
    private static partial Regex PositiveValue();

    [GeneratedRegex(@"^\W*(?:possible|possibly|maybe|case[- ]by[- ]case|on request|considered|negotiable|to be discussed)\W*$", Options, TimeoutMs)]
    private static partial Regex PossibleValue();

    [GeneratedRegex(@"\b(?:require|requires|required|requiring|need|needs|needed|needing)\s+" + Gap3 + Sp + @"\b|\b" + Sp + @"\s+(?:(?:is|are)\s+)?(?:required|needed)\b|\b(?:whether|if you|do you|will you|are you|would you)\b", Options, TimeoutMs)]
    private static partial Regex Need();

    // What the applicant must have, hold or arrange.
    [GeneratedRegex(@"\b(?:candidates?|applicants?|you|they)\s+(?:must|should|need\s+to|have\s+to|will\s+need\s+to|(?:are|is)\s+(?:required|expected|responsible))\b|\b(?:their|your)\s+own\b|\b(?:must|should)\s+(?:already\s+)?(?:have|hold|possess|obtain|arrange|secure)\b", Options, TimeoutMs)]
    private static partial Regex ApplicantDuty();

    [GeneratedRegex(
        @"\b(?:visa|immigration|work[- ]permit|blue card)\s+(?:(?:and|or|&|/)\s+relocation\s+)?(?:support|assistance|help|guidance|services?)\b"
        + @"|\b(?:support|supports|supporting|assist|assists|assisting|assistance|help|helps|helping|guidance)\s+" + Gap3 + @"(?:with|for|on|in)\s+" + Gap3 + @"(?:visas?|work[- ]permits?|immigration|blue card)\b"
        + @"|\b(?:support|supports|handle|handles|arrange|arranges|take care of|takes care of|cover|covers|pay for|pays for)\s+" + Gap2 + @"(?:visas?|work[- ]permits?|immigration)\b", Options, TimeoutMs)]
    private static partial Regex VisaSupport();

    [GeneratedRegex(@"\brelocat(?:e|es|ed|ing|ion)\b", Options, TimeoutMs)]
    private static partial Regex Relocation();

    // Where the clause of a statement begins, looking back from it.
    [GeneratedRegex(@"[,:;]\s+|\s+[-–—]\s+|\b(?:but|however|although|though|while|whereas)\b", Options, TimeoutMs)]
    private static partial Regex ClauseStart();

    // A verb that offers. After one, a negation later in the clause may belong to something else that is named there.
    [GeneratedRegex(@"\b(?:offer|offers|offering|provide|provides|providing|include|includes|including|get|receive|receives|sponsor|sponsors)\b", Options, TimeoutMs)]
    private static partial Regex OfferVerb();

    // Where the clause of a statement ends, looking on from it. What follows "and", "so" or "who" is about something
    // else; what follows "but" or "though" is looked at separately, for whether it takes the statement back.
    [GeneratedRegex(@"[,;:()]|\s[-–—]\s|\b(?:and|so|because|since|which|that|who|whom|whose|where|when|if|as|but|however|though|although|yet|except|unless)\b", Options, TimeoutMs)]
    private static partial Regex ClauseEnd();

    // A later clause that takes back what was said: "but not for this role", "though not for contractors" (the turn and
    // the negation side by side); "but we do not offer it to contractors", "although we are not a licensed sponsor" (the
    // negation refers back, or is about sponsoring itself); ", not for interns" (a clause that begins with the negation).
    // "However, we do not cover relocation" and "but we do not cover visa fees" are about something else.
    [GeneratedRegex(
        @"\b(?:but|however|though|although|except|unless|yet),?\s+(?:[\w'-]+\s+){0,1}?(?:not|never|no|none|nobody)\b(?!\s+(?:only|just|merely)\b)"
        + @"|\b(?:but|however|though|although|yet)\b[^,;.]{0,40}?(?:\b(?:not|cannot|never)\b|n't\b)[^,;.]{0,25}?\b(?:it|this|that|sponsor\w*|licen[cs]\w*)\b"
        + @"|(?:[,;:(]\s*|\s[-–—]\s+)(?:not|never)\b(?!\s+(?:only|just|merely)\b)", Options, TimeoutMs)]
    private static partial Regex TakenBack();

    // Words that take back what a sentence seems to offer, or put it in doubt. "Stopped", "unlikely", "rarely" and
    // "used to" are not negations in grammar, and count here.
    [GeneratedRegex(@"\b(?:not|never|no|cannot|unable|without|neither|nor|nothing|none|nobody|stopped|ceased|discontinued|paused|suspended|unlikely|rarely|seldom|hardly|unfortunately|sadly|regrettably|used\s+to|formerly)\b(?!\s+(?:only|just|merely)\b)|n't\b(?!\s+(?:only|just|merely)\b)|\bn/a(?![\w/])|" + Cross, Options, TimeoutMs)]
    private static partial Regex Negation();
}
