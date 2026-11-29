using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>When words that look like an offer are one: the clause they stand in, what leads up to it and what follows.</summary>
public static partial class SponsorshipClassifier
{
    /// <summary>
    /// The best reading of the words in a sentence that have the shape of an offer: an offer when any of them stands
    /// unqualified, otherwise possible when one is restricted, otherwise unclear. Null when nothing has such a shape.
    /// </summary>
    private static (Reading Reading, Shape Shape)? Offered(Segment segment, string body, bool fromStart, string? company, bool duties)
    {
        (Reading Reading, Shape Shape)? best = null;
        foreach (var shape in Shapes(body, company))
        {
            // In a part of a long run, only what lies around the word the part was cut out for is read here.
            if (segment.Cut && !(shape.Index >= segment.CoreStart && shape.Index <= segment.CoreEnd)) continue;
            // Words that name no employer ("Providing visa sponsorship", "this role provides visa sponsorship") say
            // what the person hired does, where the job is such work or the line stands among the duties.
            var reading = duties && shape.Bare ? Reading.Mention : Judge(body, fromStart, !segment.CutAfter, !segment.Cut, shape);
            if (reading == Reading.Offer) return (reading, shape);
            if (best is null || reading == Reading.Possible && best.Value.Reading == Reading.Mention) best = (reading, shape);
        }

        return best;
    }

    private static IEnumerable<Shape> Shapes(string body, string? company)
    {
        // "Visa sponsorship is available": the sponsorship is the subject. Without "is", the words still state it
        // ("visa sponsorship available"), but no verb shows that a clause of their own begins.
        foreach (Match match in OfferAvailable().Matches(body))
            if (!ForSomethingElse(body, match)) yield return new Shape(match.Index, match.Length, false, match.Groups["be"].Success, match.Groups["soft"].Success);

        // "Your visa will be sponsored by the company": the visa is the subject, and the employer the one who sponsors.
        foreach (Match match in OfferPassive().Matches(body))
            yield return new Shape(match.Index, match.Length, true, true, false);

        // "We offer ...", "we sponsor ...", "this role is eligible for ...", "you will receive ...": subject and verb.
        foreach (var rule in (Regex[])[OfferWeOffer(), OfferWeSponsor(), OfferAlso(), OfferEligible(), OfferYouGet(), OfferTelegraphic()])
            foreach (Match match in rule.Matches(body))
                if (!ForSomethingElse(body, match))
                    yield return new Shape(match.Index, match.Length, true, true, match.Groups["soft"].Success, Bare: ReferenceEquals(rule, OfferTelegraphic()) || match.Groups["role"].Success);

        // "Contoso offers visa sponsorship": the employer by name. Any other name says nothing about this employer.
        foreach (var name in EmployerNames(company))
        {
            for (var at = body.IndexOf(name, StringComparison.OrdinalIgnoreCase); at >= 0; at = body.IndexOf(name, at + Math.Max(1, name.Length), StringComparison.OrdinalIgnoreCase))
            {
                // A name inside a longer word ("Megacorp" for "Corp") has the rest of that word before it, and no
                // statement begins there.
                var rest = OfferByName().Match(body, at + name.Length);
                if (rest.Success && !ForSomethingElse(body, rest)) yield return new Shape(at, name.Length + rest.Length, true, true, false);
            }
        }
    }

    /// <summary>
    /// "We offer sponsorship for your ACCA", "sponsorship is available for our annual hackathon": where no visa is
    /// named, sponsorship "for" something is the kind that is read here only when that is the role, the people hired
    /// or a visa. Anything else it is given for makes it another kind.
    /// </summary>
    private static bool ForSomethingElse(string body, Match match)
    {
        var words = match.Groups["np"];
        if (!words.Success || VisaContext().IsMatch(words.Value)) return false;
        return Elsewhere(body[(words.Index + words.Length)..]) || Elsewhere(body[(match.Index + match.Length)..]);
    }

    private static bool Elsewhere(string rest) => Purpose().IsMatch(rest) && !PeopleOrRole().IsMatch(rest);

    /// <summary>The employer's name as a posting may write it: in full, and without its last words ("Contoso" for "Contoso Ltd").</summary>
    private static IEnumerable<string> EmployerNames(string? company)
    {
        if (string.IsNullOrWhiteSpace(company)) yield break;
        var words = company.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var count = Math.Min(words.Length, 4); count >= 1; count--)
        {
            var name = string.Join(' ', words[..count]).TrimEnd(',', '.');
            // One common word ("The", "Most") is not a name, and neither is nothing at all (a name of marks only).
            if (name.Length > 0 && !(count == 1 && NotAName().IsMatch(name))) yield return name;
        }
    }

    /// <summary>
    /// Whether words that have the shape of an offer are one. They are not when a negation stands inside them, when
    /// what leads up to them in their clause is not known to leave them as they are, when the sentence asks or doubts
    /// before them, or when what follows negates them or takes them back. A condition or a restriction makes them
    /// possible.
    /// </summary>
    private static Reading Judge(string body, bool fromStart, bool toEnd, bool whole, Shape shape)
    {
        var words = body.Substring(shape.Index, shape.Length);
        if (Negation().IsMatch(words) || Doubt().IsMatch(words)) return Reading.Mention;

        var start = ClauseStart(body, shape.Index);
        // The clause may have begun before the place where a long run was cut.
        if (start == 0 && !fromStart) return Reading.Mention;
        var lead = body[start..shape.Index];
        if (!AllowedLead().IsMatch(lead) && !(shape.OwnSubject ? AfterAnotherClause(lead, words) : AfterAnotherItem(lead, shape.OwnVerb))) return Reading.Mention;

        // A word that asks or doubts counts wherever it stands before the statement, and so does what follows it.
        var before = Before(body, shape.Index, whole);
        var qualified = shape.Soft || Restricted().IsMatch(words);
        if (Doubt().IsMatch(before))
        {
            // "If the business case is approved, we sponsor your visa" says when, where the sentence begins with it.
            // "Ask us whether we sponsor visas" says nothing. Of a long run it is not known where a sentence begins.
            if (!(whole && ConditionFirst().IsMatch(before))) return Reading.Mention;
            qualified = true;
        }

        // What is set before the clause with a comma or a dash says of whom, when or how often it holds: "For other
        // roles, ...", "Once we hold a licence, ...", "Senior hires only - ...". After "and" or "but" stands another
        // clause, which is about something else.
        var fronted = start > 0 && !ClauseJoin().IsMatch(lead) ? body[ClauseStart(body, start - 1)..start] : "";
        if (OthersOrOnce().IsMatch(fronted) || Seldom().IsMatch(fronted)) return Reading.Mention;
        qualified |= Restricted().IsMatch(fronted) || ConditionAfter().IsMatch(fronted) || Sometimes().IsMatch(fronted);

        // What follows may take the statement back. Where a long run was cut before all of that could be seen, the
        // statement is not claimed: an offer is read only with everything that could qualify it in view.
        if (!toEnd && shape.Index + shape.Length + Reach > body.Length) return Reading.Mention;
        var rest = After(body, shape.Index + shape.Length, whole);
        // "Visa sponsorship available: TBC". The words are a label, and its value is not one that says yes.
        if (NegatedAfter(rest) || ValueFollows().IsMatch(rest) || Unconfirmed().IsMatch(rest)) return Reading.Mention;
        // The rest of the statement's own clause says whom or what it is for. Said of the people an employer sells
        // to, it is what the employer sells.
        var tail = SameClause(rest);
        if (AboutSomethingElse().IsMatch(tail)) return Reading.Mention;
        // A restriction counts wherever it stands in what follows ("..., limited to senior roles"). It may belong to
        // something else there ("... and only hire in Germany"); the statement is then read as possible, which costs
        // little. So do words in the statement's own clause that are not known to leave it as it is ("under certain
        // conditions", "at the company's discretion"), and people named with more than their need ("for candidates
        // already in the UK").
        qualified |= Restricted().IsMatch(rest) || Excepted().IsMatch(rest) || ConditionAfter().IsMatch(rest) || ForSomePeople().IsMatch(rest) || !SafeTail().IsMatch(tail);
        // Of a run that is longer than a sentence may be, a rule sees a fixed way around the statement, and what
        // qualifies it may stand further away than that. Such a statement is read as possible at most.
        return qualified || !whole ? Reading.Possible : Reading.Offer;
    }

    /// <summary>What follows a statement in its own clause: up to a comma, a bracket, or a word that begins another clause.</summary>
    private static string SameClause(string rest)
    {
        var next = ClauseEnd().Match(rest);
        return next.Success ? rest[..next.Index] : rest;
    }

    /// <summary>
    /// "... and we sponsor visas": the statement brings its own subject and verb, so what stands before "and" is
    /// another clause. A clause that denies what is said ("we cannot say that ... and ...") is not passed over.
    /// </summary>
    private static bool AfterAnotherClause(string lead, string words)
    {
        var join = ClauseJoin().Match(lead);
        if (!join.Success || !AllowedLead().IsMatch(join.Groups["tail"].Value)) return false;
        // "... so we can sponsor visas" says what something is done for, not that it is so.
        if (join.Groups["join"].Value.Equals("so", StringComparison.OrdinalIgnoreCase) && InOrderTo().IsMatch(words)) return false;
        var before = join.Groups["before"].Value;
        return !(Negation().IsMatch(before) && Reporting().IsMatch(before));
    }

    /// <summary>
    /// "Relocation assistance and visa sponsorship provided": one of several things offered together. Words that put
    /// the sponsorship under something else ("more information about relocation and visa sponsorship is available")
    /// do not lead up to an offer.
    /// </summary>
    private static bool AfterAnotherItem(string lead, bool ownVerb)
    {
        if (Negation().IsMatch(lead)) return false;
        if (WithLead().IsMatch(lead)) return true;
        var join = ItemJoin().Match(lead);
        if (!join.Success) return false;
        var before = join.Groups["before"].Value;
        // "Roles where relocation and ...", "information about relocation and ...": what stands before "and" is not a
        // thing that is offered beside the sponsorship, but the beginning of a statement about both.
        if (Subordinate().IsMatch(before) || GoverningTail().IsMatch(before)) return false;
        // Without a verb of their own ("... and visa sponsorship available"), the words are an offer only beside a benefit.
        return ownVerb || Benefit().IsMatch(before);
    }

    /// <summary>
    /// What follows the words that end at <paramref name="end"/>. In a sentence that is all of it. In a part of a long
    /// run a rule looks as far as <see cref="Reach"/>, so that it finds the same wherever the run was cut.
    /// </summary>
    private static string After(string s, int end, bool whole) => whole ? s[end..] : s[end..Math.Min(s.Length, end + Reach)];

    /// <summary>What stands before the words at <paramref name="index"/>: all of it in a sentence, as far as a rule looks in a part of a long run.</summary>
    private static string Before(string s, int index, bool whole) => whole ? s[..index] : s[Math.Max(0, index - Reach)..index];

    /// <summary>The words that were found, with what stands before and after them.</summary>
    private static string Near(string s, Match match, bool whole) =>
        Before(s, match.Index, whole) + match.Value + After(s, match.Index + match.Length, whole);

    /// <summary>Whether a negation stands between the start of the clause and the words at <paramref name="index"/>.</summary>
    private static bool NegatedBefore(string sentence, int index) => Negation().IsMatch(sentence[ClauseStart(sentence, index)..index]);

    /// <summary>
    /// Whether a verb that offers, and is not itself negated, governs the sponsorship at <paramref name="index"/>:
    /// "we offer relocation and visa sponsorship ...". A verb further away ("you will provide technical leadership to
    /// the team visa sponsorship is not available") does not.
    /// </summary>
    private static bool OfferedBefore(string sentence, int index)
    {
        var verb = GoverningVerb().Match(sentence[..index]);
        return verb.Success && !Negation().IsMatch(sentence[ClauseStart(sentence, verb.Index)..verb.Index]);
    }

    /// <summary>
    /// Whether what follows negates the words before it: in the rest of their own clause ("we sponsor visas for no
    /// one"), or in a later clause that takes them back ("..., though not for contractors", "(not for interns)").
    /// A later clause about something else ("... and do not accept agency CVs") does not.
    /// </summary>
    private static bool NegatedAfter(string rest)
    {
        return Negation().IsMatch(SameClause(rest)) || TakenBack().IsMatch(rest);
    }

    /// <summary>
    /// Where the clause begins that holds the words at <paramref name="index"/>. A comma begins a clause, unless the
    /// words before it cannot end one ("we cannot, unfortunately, offer") or a phrase is set between two commas ("we
    /// are unable, at this time, to offer"): then the clause began earlier.
    /// </summary>
    private static int ClauseStart(string s, int index)
    {
        var position = index;
        while (true)
        {
            var at = LastBreak(s, position);
            if (at < 0) return 0;
            if (s[at] != ',') return at + 1;
            if (OpenWord().IsMatch(LastWord(s[..at]))) { position = at; continue; }
            var earlier = LastBreak(s, at);
            // Between two commas stands a phrase that was set into the clause: one of the usual ones (", at this
            // time,"), or any phrase after a word that cannot end a clause ("we cannot, for reasons of size, offer").
            if (earlier >= 0 && s[earlier] == ',' && (Insertion().IsMatch(s[(earlier + 1)..at].Trim()) || OpenWord().IsMatch(LastWord(s[..earlier])))) { position = earlier; continue; }
            return at + 1;
        }
    }

    /// <summary>The place of the last mark before <paramref name="position"/> that can end a clause, or -1.</summary>
    private static int LastBreak(string s, int position)
    {
        for (var i = Math.Min(position, s.Length) - 1; i >= 0; i--)
        {
            switch (s[i])
            {
                case ',' or ';' or ':' or '(' or ')' or '!' or '?' or '|' or '–' or '—' or '•':
                    return i;
                case '-' when i > 0 && i + 1 < s.Length && s[i - 1] == ' ' && s[i + 1] == ' ':
                    return i;
            }
        }

        return -1;
    }

    private static string LastWord(string text)
    {
        var end = text.Length;
        while (end > 0 && !char.IsLetterOrDigit(text[end - 1])) end--;
        var start = end;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '\'')) start--;
        return text[start..end];
    }
}
