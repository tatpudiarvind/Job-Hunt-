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
/// that"); a question, a condition, a negation or a restriction around it makes it something less. Whatever else
/// speaks of sponsorship is read as unclear, as possible or as a refusal, and a refusal outweighs an offer elsewhere
/// in the posting. Reading an offer as unclear costs the user little. Reading a refusal as an offer does not.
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
    private const int MaxHeadingWords = 25;
    private const int MaxShortHeadingWords = 6;
    private const int MaxItemWords = 8;
    private const int MaxLabelWords = 14;
    private const int MaxValueLength = 60;

    private enum Reading { Mention, Possible, Offer, Refusal }

    private enum HeadingKind { Neutral, Offering, Refusing }

    private sealed record Finding(Reading Reading, string Sentence, int Index, string Phrase);

    /// <summary>The line that introduces a list, and whether it says that what follows is offered or is not.</summary>
    private sealed record Heading(string Text, HeadingKind Kind);

    /// <summary>
    /// One piece of the text to read: a sentence, a list item or a line. <c>Heading</c> is the line that introduces
    /// the list it stands in, and <c>Next</c> what follows it when that is a bare value ("No").
    /// </summary>
    private sealed record Segment(string Text, bool IsTitle = false, Heading? Heading = null, string? Next = null, bool CutBefore = false, bool CutAfter = false)
    {
        public bool Cut => CutBefore || CutAfter;

        /// <summary>Whether words at this place can be used: not when they stand close to where a long run was cut.</summary>
        public bool Trusts(int index, int length) =>
            (!CutBefore || index >= CutMargin) && (!CutAfter || index + length <= Text.Length - CutMargin);
    }

    /// <summary>Words that look like an offer: where they stand, and what kind of statement they are.</summary>
    private readonly record struct Shape(int Index, int Length, bool OwnSubject, bool OwnVerb, bool Soft);

    /// <summary>
    /// What the text says. <paramref name="now"/> is recorded as the time the text was read. <paramref name="company"/>
    /// is the employer's name, so that "Contoso offers visa sponsorship" can be read as the employer's own statement.
    /// </summary>
    public static SponsorshipEvidence Classify(string? title, string? description, string? location, string source, string? url, DateTimeOffset now, string? company = null)
    {
        var address = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        try
        {
            // Most postings say nothing of the matter, and are not taken apart to find that out.
            var (heading, body, place) = (Clean(title), Clean(description), Clean(location));
            if (!Topical(heading) && !Topical(body) && !Topical(place))
                return new SponsorshipEvidence(SponsorshipStatus.NOT_MENTIONED, null, source, now, null, address, Version);

            Finding? refusal = null, offer = null, possible = null, mention = null, previous = null;
            string? relocation = null;
            // In a job whose work is sponsorship ("HR Advisor", "Immigration Paralegal"), the word in a list names a duty.
            var isTheJob = title is not null && HrTitle().IsMatch(title);

            foreach (var segment in Segments(heading, body, place))
            {
                if (relocation is null && Relocation().Match(segment.Text) is { Success: true } moved) relocation = Excerpt(segment.Text, moved.Index);
                var read = Read(segment, company, isTheJob);
                if (read is null && previous is { Reading: not Reading.Refusal } && !segment.Cut && NotThisRoleNext().Match(segment.Text) is { Success: true } back)
                {
                    // "Sponsorship is available for some roles. Unfortunately, this role does not qualify." The second
                    // sentence takes the first one back for this posting, and the two are shown together.
                    read = new Finding(Reading.Refusal, $"{previous.Sentence} {segment.Text}", previous.Sentence.Length + 1 + back.Groups["no"].Index, Phrase(back.Groups["no"].Value));
                    previous = null;
                }
                else if (read is null && previous is { Reading: Reading.Offer } && !segment.Cut && RefersBack().IsMatch(segment.Text))
                {
                    // "We offer visa sponsorship. However, this does not apply to contract roles." What was offered is
                    // offered to some, and the two sentences are shown together.
                    if (ReferenceEquals(offer, previous)) offer = null;
                    read = previous with { Reading = Reading.Possible, Sentence = $"{previous.Sentence} {segment.Text}" };
                    previous = null;
                }
                else
                {
                    previous = segment.IsTitle || segment.Cut ? null : read;
                }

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
