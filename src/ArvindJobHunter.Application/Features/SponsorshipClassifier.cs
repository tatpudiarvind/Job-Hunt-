using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Reads what a posting says about visa sponsorship with fixed rules, and keeps the sentence the status rests on.
/// <para>
/// An offer is the hardest status to reach. It is read only from wordings on a fixed list: a statement with its own
/// subject and verb ("we sponsor visas", "this role offers visa sponsorship", "visa sponsorship is available"), a
/// label with a value that says yes, an item under a heading that says what is offered, or the words set apart in a
/// title. The statement must open its clause, or follow words that are known to leave it as it is ("please note
/// that"), and what follows it in its own clause must be known in the same way ("for this role", "for international
/// candidates"); a question, a condition, a negation or a restriction around it makes it something less, and so do
/// words there that are on no list. In a run of words that is longer than a sentence may be, a rule sees only a
/// fixed way around a statement, which is then read as possible at most. Whatever else speaks of sponsorship is
/// read as unclear, as possible or as a refusal, and a refusal outweighs an offer elsewhere in the posting. Reading
/// an offer as unclear costs the user little. Reading a refusal as an offer does not.
/// </para>
/// <para>
/// A refusal is read from the words that refuse sponsorship itself. What is said of something else ("relocation is
/// not provided"), of other people ("EU citizens do not need sponsorship"), of some roles ("we do not sponsor
/// visas for internships", unless the title says this is one) or with a negation that is itself denied ("there is
/// no reason we can't") is not one.
/// </para>
/// <para>
/// A list item is read with the heading it stands under ("What we don't offer"), a label with the value on the next
/// line or in the next table cell ("Visa sponsorship" / "No"), and a sentence broken over two lines as one sentence.
/// Help with relocation is not sponsorship and is recorded separately. The rules read English only, and a status is
/// a reading of the text: it says nothing about whether the reader would be granted a visa.
/// </para>
/// </summary>
public static partial class SponsorshipClassifier
{
    /// <summary>Raised whenever a rule changes, so that statuses read by earlier rules are read again.</summary>
    public const int Version = 3;

    private const int MaxPhraseLength = 100;
    private const int MaxItemWords = 8;
    private const int MaxListWords = 41;
    // A title is a line. Of one that is longer, the beginning says what the job is.
    private const int MaxTitleLength = 300;
    // A posting speaks of the matter in a few sentences. A text that does so in hundreds, or at a length that no
    // posting has, was not written as one, and is not read to its end. The length bounds the time a text can cost:
    // a run of words that names the matter hundreds of times is read around each of them.
    private const int MaxSentencesRead = 300;
    private const int MaxCharactersRead = 30_000;

    private enum Reading { Mention, Possible, Offer, Refusal }

    /// <summary>
    /// What a heading says of the lines under it: nothing, that they are offered, that they are offered to some or
    /// perhaps ("Benefits may include"), that they are not offered, or that they are what the person hired does.
    /// </summary>
    private enum HeadingKind { Neutral, Offering, Qualified, Refusing, Duties }

    private sealed record Finding(Reading Reading, string Sentence, int Index, string Phrase)
    {
        /// <summary>Read from a label and the value on the line after it.</summary>
        public bool FromNext { get; init; }
    }

    /// <summary>The line that introduces a list, and whether it says that what follows is offered or is not.</summary>
    private sealed record Heading(string Text, HeadingKind Kind);

    /// <summary>
    /// One piece of the text to read: a sentence, a list item or a line. <c>Heading</c> is the line that introduces
    /// the list it stands in, and <c>Next</c> what follows it when that is a bare value ("No").
    /// </summary>
    private sealed record Segment(string Text, bool IsTitle = false, Heading? Heading = null, string? Next = null, bool CutBefore = false, bool CutAfter = false, int CoreStart = 0, int CoreEnd = int.MaxValue)
    {
        public bool Cut => CutBefore || CutAfter;

        /// <summary>
        /// The first words a rule finds that this piece is read for. In a part of a long run those are the words
        /// around the word it was cut out for; what the rule would find elsewhere in the part belongs to another part.
        /// The rule still sees what stands before them.
        /// </summary>
        public Match Find(Regex rule)
        {
            if (!Cut) return rule.Match(Text);
            var found = rule.Match(Text, Math.Min(CoreStart, Text.Length));
            return found.Success && found.Index <= CoreEnd ? found : Match.Empty;
        }

        /// <summary>
        /// The words by which it is judged what the piece is about: in a part of a long run, those around the word it
        /// was cut out for, and not what the run says a few hundred characters away.
        /// </summary>
        public string Scope => Cut ? Text[Math.Min(CoreStart, Text.Length)..(int)Math.Min(Text.Length, (long)CoreEnd + StatementTail)] : Text;
    }

    /// <summary>Words that look like an offer: where they stand, and what kind of statement they are.</summary>
    private readonly record struct Shape(int Index, int Length, bool OwnSubject, bool OwnVerb, bool Soft, bool Bare = false);

    /// <summary>
    /// What the text says. <paramref name="now"/> is recorded as the time the text was read. <paramref name="company"/>
    /// is the employer's name, so that "Contoso offers visa sponsorship" can be read as the employer's own statement.
    /// </summary>
    public static SponsorshipEvidence Classify(string? title, string? description, string? location, string source, string? url, DateTimeOffset now, string? company = null)
    {
        var address = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        Finding? refusal = null, offer = null, possible = null, mention = null, previous = null;
        string? relocation = null;
        var readToTheEnd = true;
        try
        {
            // Most postings say nothing of the matter, and are not taken apart to find that out. Of a text that is
            // longer than is read, the rest may say something: what was read of it is then not the whole answer.
            var (heading, body, place) = (Clean(title, out var titleCut), Clean(description, out var bodyCut), Clean(location, out var placeCut));
            readToTheEnd = !(titleCut || bodyCut || placeCut);
            if (!Topical(heading) && !Topical(body) && !Topical(place))
                return new SponsorshipEvidence(readToTheEnd ? SponsorshipStatus.NOT_MENTIONED : SponsorshipStatus.UNKNOWN, null, source, now, null, address, Version);

            // In a job whose work is sponsorship ("HR Advisor", "Immigration Paralegal"), the word in a list names a duty.
            var jobTitle = heading.Length <= MaxTitleLength ? heading : heading[..MaxTitleLength];
            var isTheJob = HrTitle().IsMatch(jobTitle);

            var sentencesRead = 0;
            var charactersRead = 0;
            // The line that holds the value of the label before it ("Visa sponsorship" / "Yes") was read with that label.
            string? valueRead = null;
            foreach (var segment in Segments(heading, body, place))
            {
                Finding? read = null;
                if (Topical(segment.Text))
                {
                    charactersRead += segment.Text.Length;
                    if (++sentencesRead > MaxSentencesRead || charactersRead > MaxCharactersRead)
                    {
                        readToTheEnd = false;
                        break;
                    }

                    if (relocation is null && segment.Find(Relocation()) is { Success: true } moved) relocation = Excerpt(segment.Text, moved.Index);
                    read = Read(segment, company, isTheJob, jobTitle);
                }
                else if (valueRead is not null && segment.Text == valueRead)
                {
                    // What follows the value still follows the label: "Visa sponsorship" / "Yes" / "Senior roles only".
                    valueRead = null;
                    continue;
                }

                valueRead = read is { FromNext: true } ? segment.Next : null;

                // A sentence that says nothing of the matter itself may say something of the one before it. A long run
                // is such a sentence where it begins.
                var followsOn = read is null && previous is not null && !segment.CutBefore;
                if (followsOn && NotThisRoleNext().Match(segment.Text) is { Success: true } back)
                {
                    // "Sponsorship is available for some roles. Unfortunately, this role does not qualify." The second
                    // sentence takes the first one back for this posting, and the two are shown together.
                    var both = Both(previous!.Sentence, segment);
                    read = new Finding(Reading.Refusal, both.Text, both.SecondAt + back.Groups["no"].Index, Phrase(back.Groups["no"].Value));
                    previous = null;
                }
                else if (followsOn && previous!.Reading is Reading.Offer or Reading.Possible && NoLonger().IsMatch(segment.Text))
                {
                    // "We sponsor visas. Not anymore.", "They offer visa sponsorship. We don't." What was said is taken
                    // back, and by whom and for whom is not said: the two are shown together, and nothing is claimed.
                    if (ReferenceEquals(offer, previous)) offer = null;
                    if (ReferenceEquals(possible, previous)) possible = null;
                    read = previous with { Reading = Reading.Mention, Sentence = Both(previous.Sentence, segment).Text };
                    previous = null;
                }
                else if (followsOn && previous!.Reading == Reading.Offer && RefersBack().IsMatch(segment.Text))
                {
                    // "We offer visa sponsorship. However, this does not apply to contract roles." What was offered is
                    // offered to some, and the two sentences are shown together.
                    if (ReferenceEquals(offer, previous)) offer = null;
                    read = previous with { Reading = Reading.Possible, Sentence = Both(previous.Sentence, segment).Text };
                    previous = null;
                }
                else
                {
                    // Of a long run, the part that reaches its end is what the next sentence follows.
                    previous = segment.CutAfter ? null : read;
                }

                switch (read)
                {
                    case { Reading: Reading.Refusal } found: refusal ??= found; break;
                    case { Reading: Reading.Offer } found: offer ??= found; break;
                    case { Reading: Reading.Possible } found: possible ??= found; break;
                    case { } found: mention ??= found; break;
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // A piece of the text could not be read in the time allowed. What was read before it stands as far as it
            // can: a refusal stays a refusal, and anything else is unclear, as with a text that was not read to its end.
            readToTheEnd = false;
        }

        var decisive = refusal ?? offer ?? possible ?? mention;
        var status = decisive?.Reading switch
        {
            Reading.Refusal => SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE,
            // What was not read may refuse. A refusal that was read stands whatever follows; anything else is
            // unclear, and the sentence that was read is still shown.
            _ when !readToTheEnd => SponsorshipStatus.UNKNOWN,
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

    /// <summary>
    /// The evidence to use for a job now. What the current rules read, or what the user chose, is used as it stands;
    /// evidence from earlier rules is read again from the stored text. The user's status survives a new reading.
    /// </summary>
    public static SponsorshipEvidence For(Job job, DateTimeOffset now)
    {
        if (job.Sponsorship is { ClassifierVersion: Version } current) return current;
        // Every job saved by an earlier version is read again each time it is listed, until it is next saved. Reading
        // a posting that speaks of the matter takes about a millisecond, which for a few hundred of them would be
        // felt on every page.
        if (ReadAgain.TryGetValue(job, out var read)) return read;
        return ReadAgain.GetValue(job, stored => Reread(stored.Sponsorship, stored.Title, stored.Description, stored.Location, stored.Source, stored.Url, now, stored.Company));
    }

    /// <summary>
    /// What was read again from a job saved by earlier rules, kept for as long as that job is in memory. A job never
    /// changes (a change makes another job), so what was read from it stays true of it, and the entry goes when the
    /// job does. Its time is the time of the reading, not of each use.
    /// </summary>
    private static readonly ConditionalWeakTable<Job, SponsorshipEvidence> ReadAgain = [];

    /// <summary>Reads a posting whose text may have changed, and keeps a status that the user chose.</summary>
    public static SponsorshipEvidence Reread(SponsorshipEvidence? earlier, string? title, string? description, string? location, string source, string? url, DateTimeOffset now, string? company = null)
    {
        var read = Classify(title, description, location, source, url, now, company);
        return earlier?.Correction is { } correction
            ? read with { Status = earlier.Status, Correction = correction with { ReadFromPosting = read.Status } }
            : read;
    }

    /// <summary>
    /// A sentence and the one after it, shown together. Where the first was cut off at a semicolon or a line break,
    /// a semicolon stands between them, so that the two are not read as one; a long run is shown as far as it was read.
    /// </summary>
    private static (string Text, int SecondAt) Both(string first, Segment second)
    {
        var lead = first.Length > 0 && char.IsLetterOrDigit(first[^1]) ? $"{first}; " : $"{first} ";
        return (lead + (second.CutAfter ? $"{second.Text}…" : second.Text), lead.Length);
    }

    private static Match? First(Segment segment, params Regex[] rules)
    {
        foreach (var rule in rules)
        {
            var match = segment.Find(rule);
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

    private static int WordCount(string text) => WordToken().Count(text);

    /// <summary>The sentence, or the part of a long one around the words that decided.</summary>
    private static string Excerpt(string sentence, int index)
    {
        const int max = SponsorshipEvidence.MaxSnippetLength;
        if (sentence.Length <= max) return sentence;
        var start = Math.Clamp(index - max / 3, 0, sentence.Length - (max - 2));
        var part = sentence.Substring(start, max - 2).Trim();
        return (start > 0 ? "…" : "") + part + (start + max - 2 < sentence.Length ? "…" : "");
    }
}
