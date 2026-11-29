using System.Buffers;
using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>The words the rules look for: what the sentence is about, what refuses, and what leaves it open.</summary>
public static partial class SponsorshipClassifier
{
    private const string Sp = @"sponsor(?:s|ed|ing|ship|ships)?";
    private const string VisaTerm = @"(?:visas?|work[- ]permits?|work authori[sz]ation|employment authori[sz]ation|blue cards?|skilled worker|tier 2|h-?1b|residence permits?|immigration)";

    // A word inside one statement. A word that turns the sentence ("but", "however") or opens a condition ends it,
    // and so does "and" before a new subject: in "we do not accept agency CVs and we sponsor visas" the negation does
    // not reach the second statement. The full stop is for abbreviations inside a sentence ("U.S.").
    private const string Word = @"(?!(?:but|however|although|though|while|whereas|if|unless|until|when|whether)\b|(?:and|or)\s+(?:we|you|they|it|i)\b)[\w'/&+.-]+";

    // Gaps are words and blanks only. A comma, a colon or a bracket starts something else.
    private const string Gap2 = "(?:" + Word + @"\s+){0,2}?";
    private const string Gap3 = "(?:" + Word + @"\s+){0,3}?";
    private const string Gap4 = "(?:" + Word + @"\s+){0,4}?";
    private const string Gap6 = "(?:" + Word + @"\s+){0,6}?";

    private const string Neg = @"(?<!\b(?:may|might|could)\s+)(?:cannot|can't|can not|unable to|not able to|not in a position to|won't|will not|would not|wouldn't|do not|don't|does not|doesn't|did not|didn't|are not|aren't|is not|isn't|not currently|no longer|never|not|unable)";

    // What may stand between a negation and the verb it negates, commas included: "do not currently offer", "not able
    // to sponsor", "cannot, unfortunately, offer", "are unable, at this time, to offer". "Don't worry, we offer" and
    // "don't have to handle" have other words there, and are not refusals.
    private const string Aux = @"(?:currently|presently|generally|typically|usually|normally|yet|now|able|to|be|being|in|a|position|actively|ever|going|planning|willing|prepared|at|present|this|the|time|moment|stage|point|any|right|unfortunately|sadly|regrettably|however|though)";
    private const string AuxRun = @"(?:,?\s+" + Aux + @"){0,8},?\s+";
    private const string Giving = @"(?:offers?|offering|provides?|providing|gives?|giving|supports?|supporting|considers?|considering|accepts?|accepting|assists?|assisting|helps?|helping|handles?|covers?|facilitates?|arranges?|process|entertain|includes?|including|grants?|funds?|extends?|do|comes?\s+with)";

    // What may stand between "no" and "sponsorship": "no relocation or visa sponsorship", but not "no fee and visa sponsorship".
    private const string Kind = @"(?:visas?|work|permits?|work-permits?|employer|company|immigration|relocation|or|and|h-?1b|tier|2|skilled|worker|blue|card|current|future|further|additional|uk|us|eu)";

    // One of several things that a negated verb refuses: "cannot offer relocation, remote work and visa sponsorship".
    // A word that starts another clause, or puts another relation in between ("jobs for people who need ..."), is not one.
    private const string ListWord = @"(?!(?:but|however|although|though|while|whereas|if|unless|until|when|whether|who|whom|whose|which|that|because|so|we|you|they|it|i|is|are|was|were|will|would|can|could|should|must|may|might|do|does|did|has|have|had|not|no|never|for|to|with|about|on|regarding|need\w*|requir\w*|seek\w*)\b)[\w'/&+.#-]+";
    private const string RefusedList = @"(?:(?:any\s+of\s+)?the\s+following\s*:\s*)?(?:" + ListWord + @"(?:\s*,\s*|\s+)){0,20}?";

    // Between "sponsorship" and the word that negates it, anything may stand except a word that already says it is
    // offered, one that starts another statement, or one that makes the sentence about something else ("sponsorship
    // fees are not covered"): "sponsorship is available for candidates who do not ..." is an offer, and in "we offer
    // sponsorship and do not accept agency CVs" the negation belongs to another verb.
    private const string Between = @"(?!(?:available|offered|provided|included|possible|considered|guaranteed|may|might|who|whom|whose|which|that|if|when|unless|until|because|but|however|although|though|while|whereas|so|we|you|they|it|i|do|does|did|details|questions?|requirements?|process|policy|information|costs?|fees?|applications?|paperwork|timelines?|options|rules|experience|knowledge|advice|guidance|documents?)\b)[\w'/&+.-]+";

    private const string People = @"(?:candidates?|applicants?|applications?|those|anyone|individuals?|people|persons?)";
    private const string Cross = @"(?:❌|✗|✘|✖|🚫|⛔)";
    private const string Tick = @"(?:✅|✓|✔|☑)";
    private const string ThisRole = @"(?:this|the)\s+(?:role|position|job|vacancy|post|opportunity|opening|contract)";

    // "This role does not qualify", "this is not one of them", "not for this role", "every role but this one": said
    // after sponsorship was spoken of.
    // The words end their clause: "this role does not have any." refers back, and "this role does not have any direct
    // reports" and "this role is not one of those you can do half-asleep" say something else.
    private const string Ends = @"(?=\s*(?:[.,;!)]|$))";
    private const string OneOfThem = @"one\s+of\s+(?:them|(?:those|these)(?:\s+(?:roles?|positions?|jobs?|vacancies|posts?|openings?|opportunities|contracts?))?)" + Ends;
    private const string NotThisRole =
        "(?:" + ThisRole + @"\s+(?:does\s+not|doesn't|is\s+not|isn't|will\s+not|won't|cannot|can't|would\s+not|wouldn't)\s+(?:currently\s+)?"
        + @"(?:(?:qualify|be\s+eligible|eligible)(?=\s*(?:[.,;!)]|$)|\s+for\s+(?:(?:it|this|that|one)\s*(?:[.,;!)]|$)|sponsorship\b|(?:a\s+)?visa\b))|" + OneOfThem + @"|among\s+(?:them|those)" + Ends
        + @"|(?:come\s+with|have|offer|provide|include|attract)\s+(?:it|one|any)" + Ends + ")"
        + @"|this\s+(?:one\s+)?is\s+not\s+" + OneOfThem + @"|not\s+for\s+(?:" + ThisRole + @"|this\s+one)\b"
        // "For every role but this one", "for all roles except this one": the words end the clause. "..., but this role
        // is remote" begins another.
        + @"|(?:but|except|excluding|apart\s+from|other\s+than|save)\s+(?:for\s+)?(?:" + ThisRole + @"|this\s+one)" + Ends + ")";

    // "Conditions apply", "T&Cs apply", "some restrictions may apply": offered, and not to everyone.
    private const string ConditionsApply = @"(?:(?:some|certain)\s+)?(?:conditions|restrictions|limits|limitations|exceptions|exclusions|criteria|terms(?:\s+and\s+conditions)?|t\s*&\s*cs?|eligibility\s+(?:criteria|rules|requirements))\s+(?:may\s+|will\s+|do\s+)?apply\b";

    // Words a sentence begins with when it turns against the one before it.
    private const string Turn = @"(?:unfortunately|sadly|regrettably|however|but|though|although|just|only|alas|that\s+said|(?:please\s+)?note(?:\s+that)?)";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Words without which no rule finds anything. They are looked for as plain text: most lines of a posting have none
    // of them, and most postings none at all.
    private static readonly SearchValues<string> TopicWords = SearchValues.Create(
        ["sponsor", "visa", "work permit", "work-permit", "blue card", "right to work", "authoris", "authoriz", "eligib", "permission to work", "immigration", "relocat", "h1b", "h-1b", "tier 2", "skilled worker", "residence permit"],
        StringComparison.OrdinalIgnoreCase);

    private static bool Topical(string text) => text.AsSpan().ContainsAny(TopicWords);

    [GeneratedRegex(@"\b" + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex SponsorWord();

    [GeneratedRegex(@"\bsponsorships?\b", Options, TimeoutMs)]
    private static partial Regex SponsorshipNoun();

    [GeneratedRegex(@"\b(?:" + VisaTerm + @"|authori[sz]ed to work|right to work|eligib\w+ to work|permission to work|certificates? of sponsorship)\b", Options, TimeoutMs)]
    private static partial Regex VisaContext();

    // A visa named as what is sponsored: "visa sponsorship", "sponsor your visa", "a sponsored visa", "work visas are
    // not sponsored". "Visa-sponsored" names who sponsors, and is not one of these.
    [GeneratedRegex(
        @"\b" + VisaTerm + @"(?:\s+visas?)?\s+sponsorships?\b|\bsponsorships?\s+(?:of|for)\s+(?:(?:a|an|the|your|their|our|work|employment|skilled|uk|us)\s+){0,3}" + VisaTerm + @"\b"
        + @"|\bsponsor(?:s|ing|ed)?\s+(?:(?:of|a|an|the|your|their|our|my|work|employment|skilled|uk|us|new|international|foreign|overseas)\s+){0,3}" + VisaTerm + @"\b|\bcertificates?\s+of\s+sponsorship\b|\bsponsor(?:ship)?\s+licen[cs]e\b"
        + @"|\b" + VisaTerm + @"\s+" + Gap2 + @"(?:(?:is|are|will\s+be|can\s+be|cannot\s+be|can't\s+be)\s+)?(?:not\s+|never\s+)?sponsored\b(?![- ]\w)", Options, TimeoutMs)]
    private static partial Regex VisaSponsorship();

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
        + @"|\b(?:licen[cs]ed|registered|recogni[sz]ed|approved)\s+sponsor\b|\bsponsor(?:ship)?[- ]licen[cs]ed?\b|\bsponsorship\s*[:–—-]", Options, TimeoutMs)]
    private static partial Regex EmploymentSponsorship();

    // Sponsoring of events, brands, projects, training and the like, and sponsorship as a line of business.
    [GeneratedRegex(
        @"\bsponsor(?:s|ed|ing|ship|ships)?\s+(?:(?:of|for|our|the|a|an|your|local|tech|industry|community|further|professional|relevant|aws|azure|microsoft|google|new|major|key|global|annual)\s+){0,3}(?:events?|conferences?|meetups?|hackathons?|communit(?:y|ies)|charit(?:y|ies)|open[- ]source|podcasts?|newsletters?|brands?|partners?|partnerships?|deals?|sales|revenue|banks?|teams?|clubs?|awards?|scholarships?|program(?:me)?s?|accelerators?|incubators?|experience|packages?\s+(?:to|for)\s+brands?|certifications?|certificates?|trainings?|courses?|education|stud(?:y|ies)|degrees?|mba|learning|development|talks?|memberships?|exams?|qualifications?|tuition|lunch(?:es)?|dinners?|strateg(?:y|ies)|activations?|inventory|proposals?|pitch(?:es)?|portfolios?|rights|agreements?|campaigns?|marketing|managers?|executives?|directors?|assets|leagues?|festivals?|tournaments?)\b"
        + @"|\b(?:executive|project|program|programme|business|clinical|trial|study|financial|event|title|headline|gold|silver|bronze|platinum|corporate|brand|sports?|media|bin|card|scheme|commercial|kit|shirt|stadium|festival|league|club|charity)\s+sponsor(?:s|ship|ships)?\b"
        + @"|\bsponsored\s+(?:content|posts?|ads?|links?|products?|by)\b|\bsponsors?\s+of\b", Options, TimeoutMs)]
    private static partial Regex OtherSponsorship();

    // A cross beside the words, as lists of benefits use it.
    [GeneratedRegex(Cross + @"\s*(?:[\w'-]+\s+){0,3}?" + Sp + @"\b|\b" + Sp + @"(?:\s+[\w'-]+){0,2}?\s*" + Cross, Options, TimeoutMs)]
    private static partial Regex RefusalMarked();

    // A value right after the words, inside a longer line: "Engineer (Visa Sponsorship N/A)", "... visa sponsorship: no.",
    // "visa sponsorship (not available)". The value ends there: "sponsorship (no relocation)" and "sponsorship (not
    // available for contractors)" say something else.
    [GeneratedRegex(
        @"\b" + Sp + @"(?:\s+(?:available|offered|provided|possible|supported|support))?\s*(?:[:=]\s*|\s[–—-]\s*|\(\s*)(?:(?:unfortunately|sadly|currently)\s+)?(?:(?:no|none|false|unavailable|n/a)(?=\s*(?:[).,;!]|$))"
        + @"|not\s+(?:available|offered|provided|possible|supported|applicable|included)\b(?=\s*(?:[().,;!]|$|for\s+" + ThisRole + @"\b|at\s+(?:this|the)\s+(?:time|moment)))|not\s*[).]?\s*$)"
        + @"|\b" + Sp + @"\s+(?:n/a|not applicable|unavailable|none)(?![\w/])", Options, TimeoutMs)]
    private static partial Regex RefusalLabel();

    [GeneratedRegex(@"\b(?:requir\w*|need\w*|necessary|information|info|details|guidance|advice|questions?|queries|faq|polic(?:y|ies)|experience|knowledge|about|regarding|on)\b", Options, TimeoutMs)]
    private static partial Regex NotALabel();

    // "No sponsorship is required" speaks of what the applicant needs, and "no sponsorship questions" of something else.
    [GeneratedRegex(@"(?:\b(?:no|not any|zero)|[,;(]\s*not|\bbut\s+not)\s+(?:" + Kind + @"\s+){0,4}" + Sp + @"\b(?!\s+(?:(?:is|are)\s+)?(?:required|needed|necessary|questions?|requirements?|needs?|issues?|problems?|restrictions?|limits?|status|experience|fees?|costs?|charges?)\b)", Options, TimeoutMs)]
    private static partial Regex RefusalNoSponsorship();

    [GeneratedRegex(@"\b(?:neither|nor)\s+(?:" + Kind + @"\s+){0,4}" + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNeitherNor();

    // "With or without sponsorship" names both cases, and refuses neither.
    [GeneratedRegex(@"(?<!\bwith\s+or\s+)\bwithout\s+(?:the\s+)?(?:need\s+(?:for|of)\s+|requiring\s+|needing\s+|any\s+)?(?:(?:current|future|present|employer|company|visa|work[- ]permit|immigration|or|and|now|additional|further)\s+){0,5}" + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalWithoutSponsorship();

    // The negation governs the verb itself: only an adverb, an auxiliary or a phrase set between commas may stand between them.
    [GeneratedRegex(@"\b(?:" + Neg + @"|stopped|ceased|discontinued|paused|suspended)" + AuxRun + @"sponsor(?:s|ed|ing)?\b(?!\s+(?:every|all|everyone|everybody)\b)", Options, TimeoutMs)]
    private static partial Regex RefusalCannotSponsor();

    // "We do not offer visa sponsorship", "we cannot offer relocation, remote work and visa sponsorship", "we do not
    // provide the following: ...". When the sponsorship goes on as the subject of its own statement ("we do not offer
    // relocation, visa sponsorship is available"), it is not what the verb refuses.
    [GeneratedRegex(@"\b(?:" + Neg + @"|stopped|ceased|discontinued|paused|suspended)" + AuxRun + Giving + @"\s+(?:" + Gap4 + "|" + RefusedList + ")" + Sp + @"\b(?!\s+(?:is|are|will|can|available|offered|provided|included)\b)", Options, TimeoutMs)]
    private static partial Regex RefusalDoNotOffer();

    // "We sponsor no visas", "we sponsor zero work permits", "we will sponsor neither visas nor relocation".
    [GeneratedRegex(@"\bsponsor(?:s|ing)?\s+(?:(?:no|zero)\s+(?:(?:new|more|further|additional|work|employment)\s+){0,2}(?:visas?|work[- ]permits?|permits?|candidates|applicants|employees|one)\b|neither\b|nobody\b|no-one\b)", Options, TimeoutMs)]
    private static partial Regex RefusalSponsorNone();

    // "We do not have visa sponsorship available."
    [GeneratedRegex(@"\b" + Neg + AuxRun + @"have\s+(?:any\s+)?" + Gap3 + Sp + @"\s+(?:available|on\s+offer|to\s+offer)\b", Options, TimeoutMs)]
    private static partial Regex RefusalHaveNone();

    // "Not guaranteed" and "not required" are not refusals; neither is "not a problem".
    [GeneratedRegex(@"\bsponsorship,?\s+(?:" + Between + @",?\s+){0,7}?(?:not|never|unavailable|cannot|can't|unable|isn't|aren't|won't|wouldn't|no longer|no more|stopped|ceased|discontinued|withdrawn)\b(?!\s+(?:only|just|merely|limited|restricted|required|needed|necessary|guaranteed|promised|assured|certain|automatic|always|an?\s+(?:problem|issue|concern|obstacle|barrier|given))\b)", Options, TimeoutMs)]
    private static partial Regex RefusalSponsorshipNot();

    // The negation is what is said of the sponsorship itself: "sponsorship is not available", "sponsorship cannot be offered".
    [GeneratedRegex(@"^sponsorship,?\s+(?:(?:is|are|was|will|would|can|could|has|have|be|been|unfortunately|sadly|regrettably|currently|simply|still|also|now)\s+){0,3}(?:not|never|unavailable|cannot|can't|unable|isn't|aren't|won't|wouldn't|no\s+longer|no\s+more)\b", Options, TimeoutMs)]
    private static partial Regex SaidOfSponsorship();

    [GeneratedRegex(@"(?:(?:\bnot|n't)\s+(?:be\s+)?(?:eligible|qualify|qualified|open|available)|\bineligible)\s+(?:for|to)\s+" + Gap3 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNotEligible();

    // People who need sponsorship are not considered, or are excluded. The sponsorship must be what those people need:
    // a sentence that offers it and refuses something else ("we offer sponsorship and do not accept agency CVs") is not one of these.
    [GeneratedRegex(
        @"\b" + People + @"\s+" + Gap3 + @"(?:requir\w+|need\w*|seek\w*|with)\s+" + Gap3 + Sp + @"\s+" + Gap6
        + @"(?:(?:not|cannot|can't|unable|won't)\s+" + Gap3 + @"(?:consider(?:ed)?|accept(?:ed)?|progress(?:ed)?|proceed|process(?:ed)?|shortlist(?:ed)?|taken|supported|eligible)|excluded|ineligible|rejected|declined|disqualified|turned\s+away|screened\s+out)\b", Options, TimeoutMs)]
    private static partial Regex RefusalNotConsidered();

    [GeneratedRegex(@"(?:\bnot|n't)\s+meet\s+" + Gap6 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalThreshold();

    // "Sponsorship is something we do not offer."
    [GeneratedRegex(@"\b" + Sp + @"\s+(?:is\s+|isn't\s+)?(?:not\s+)?(?:something|a\s+thing|an\s+option)\s+(?:that\s+)?(?:we|they|the\s+company|the\s+employer)\s+(?:(?:currently|presently)\s+)?" + Neg + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNotSomethingWeDo();

    // "Please do not apply if you require sponsorship."
    [GeneratedRegex(@"\b(?:do not|don't|should not|shouldn't|need not)\s+apply\s+if\s+you\s+(?:(?:will|would|currently|now)\s+)?(?:require|need)\s+" + Gap3 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalDoNotApply();

    [GeneratedRegex(@"\b" + Sp + @"\s+(?:(?:is|are|remains|will\s+be)\s+)?(?:(?:unfortunately|sadly|simply|currently)\s+)?(?:out\s+of\s+the\s+question|off\s+the\s+table|a\s+no[- ]go|impossible)\b", Options, TimeoutMs)]
    private static partial Regex RefusalOutOfTheQuestion();

    // In the sentence that speaks of sponsoring, after it: "Sponsorship is available, but not for this role."
    [GeneratedRegex(@"\b" + Sp + @"\b.{0,200}?\b(?<no>" + NotThisRole + ")", Options, TimeoutMs)]
    private static partial Regex RefusalNotThisRole();

    // In the sentence after it: "Unfortunately, this position does not qualify."
    [GeneratedRegex(@"^\W*(?:" + Turn + @"[,\s]+)*(?<no>" + NotThisRole + ")", Options, TimeoutMs)]
    private static partial Regex NotThisRoleNext();

    // The sentence after it refers back and takes something away: "However, this does not apply to contract roles.",
    // "This excludes interns.", "This is only available to senior engineers.", "Not all roles qualify.", "Conditions
    // apply." What was offered is then offered to some. "This is not a remote role" and "It does not matter where you
    // are from" refer to nothing that was offered, and leave it as it is.
    [GeneratedRegex(
        @"^\W*(?:" + Turn + @"[,\s]+)*(?:(?:this|that|it|these|they|which)\s+(?:"
        + @"(?:does\s+not|doesn't|do\s+not|don't|will\s+not|won't|cannot|can't|would\s+not|wouldn't|may\s+not|might\s+not)\s+(?:currently\s+|always\s+|necessarily\s+)?(?:apply|extend)\b"
        + @"|(?:is\s+not|isn't|are\s+not|aren't)\s+(?:currently\s+|always\s+|necessarily\s+|yet\s+)?(?:available|offered|applicable|provided|guaranteed|possible\s+(?:for|in|at|everywhere))\b"
        + @"|excludes?\b|(?:is|are)\s+(?:only|solely|exclusively)\s+(?:available|offered|applicable|possible|provided|for|in|to)\b|(?:is|are)\s+(?:limited|restricted|subject)\s+to\b"
        // "This applies to permanent roles" names some; "it applies to all of our roles" takes nothing away.
        + @"|only\s+appl(?:y|ies)\b|appl(?:y|ies)\s+only\b|appl(?:y|ies)\s+(?:to|for|in|if|when|where)\b(?!\s+(?:all|every|any|each|both|everyone|everybody)\b)|depends?\s+on\b|(?:may|might|can|could|will)\s+(?:vary|differ)\b)"
        + @"|not\s+(?:all|every)\s+(?:of\s+(?:our|the)\s+)?(?:roles?|positions?|jobs?|vacancies|candidates?|applicants?|locations?|offices?|teams?|countr(?:y|ies))\b"
        + "|" + ConditionsApply + ")", Options, TimeoutMs)]
    private static partial Regex RefersBack();

    // Without a word of sponsoring: no help with a visa.
    [GeneratedRegex(@"\b" + Neg + AuxRun + Giving + @"\s+" + Gap3 + @"(?:visas?|work[- ]permits?|immigration)\s+(?:support|assistance|help|sponsorship|applications?|processing|costs?|fees?)\b", Options, TimeoutMs)]
    private static partial Regex RefusalNoVisaHelp();

    [GeneratedRegex(@"\b(?:no|without)\s+" + Gap2 + @"(?:visa|immigration|work[- ]permit)\s+(?:support|assistance|help)\b", Options, TimeoutMs)]
    private static partial Regex RefusalNoVisaSupport();

    // "We cannot support candidates who require a visa."
    [GeneratedRegex(@"\b" + Neg + AuxRun + Giving + @"\s+" + People + @"\s+(?:(?:who|that)\s+)?(?:requir\w+|need\w*)\s+" + Gap2 + VisaTerm + @"\b", Options, TimeoutMs)]
    private static partial Regex RefusalNoOneWhoNeeds();

    // "Candidates who do not require sponsorship", "must not need visa sponsorship". "You do not need sponsorship to
    // apply" says something else.
    [GeneratedRegex(@"\b(?:who|that|must|should|can|could|will|would|(?<!\byou\s+)do|does|to)\s*(?:not|n't)\s+(?:(?:currently|now|ever|already)\s+)?(?:require|need)\s+" + Gap3 + Sp + @"\b", Options, TimeoutMs)]
    private static partial Regex NoNeed();

    // A condition or a preference, which makes a sentence about people who need no sponsorship something less than a refusal.
    [GeneratedRegex(@"\b(?:if|whether|unless|in case|prefer\w*|ideally|advantage\w*|desirable|a plus|bonus)\b", Options, TimeoutMs)]
    private static partial Regex Softened();

    [GeneratedRegex(
        @"\b(?:may\s+(?:be|also|offer|provide|sponsor|consider)|might(?!\s+(?:need|require)\b)|could\s+(?:be|offer|provide|sponsor|consider)|possibly|(?<!\bas\s+\w+\s+as\s+)possible|potentially|consider|considers|considered|considering|consideration|case[- ]by[- ]case|subject to|depending on|depends on|in (?:some|certain) cases|exceptional (?:candidates?|cases?|circumstances)|for the right candidate|open to|(?:can|to) be discussed|(?:happy|open|willing|glad|pleased)\s+to\s+discuss|negotiable|limited\s+(?:visa\s+)?sponsorship"
        + @"|(?:welcomes?|encourages?)\s+(?:applications|applicants|candidates|people|talent|those)|no guarantee|(?:cannot|can't|can not|unable to|not)\s+(?:be\s+)?(?:guarantee|guaranteed|promise|promised|assured))\b", Options, TimeoutMs)]
    private static partial Regex Hedge();

    [GeneratedRegex(@"\b(?:licen[cs]ed|registered|recogni[sz]ed|approved|certified)\s+(?:(?:visa|skilled worker|uk|home office)\s+){0,2}sponsor\b|\bsponsor(?:ship)?[- ]licen[cs]ed?\b|\b(?:skilled worker|tier 2)\s+(?:visa\s+)?sponsor\b", Options, TimeoutMs)]
    private static partial Regex LicensedSponsor();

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

    // Where the clause of a statement ends, looking on from it. What follows "and", "so" or "who" is about something
    // else; what follows "but" or "though" is looked at separately, for whether it takes the statement back.
    [GeneratedRegex(@"[,;:()]|\s[–—-]\s|\b(?:and|so|because|since|which|that|who|whom|whose|where|when|if|as|but|however|though|although|yet|except|unless)\b", Options, TimeoutMs)]
    private static partial Regex ClauseEnd();

    // A later clause that takes back what was said: "but not for contractors", "though not for interns" (the turn and
    // the negation side by side); "but we do not offer it to contractors", "although we are not a licensed sponsor" (the
    // negation refers back, or is about sponsoring itself); ", not for interns", "(not available for contractors)" (a
    // clause that begins with the negation). "However, we do not cover relocation" and "but we do not cover visa fees"
    // are about something else.
    [GeneratedRegex(
        @"\b(?:but|however|though|although|except|unless|yet),?\s+(?:[\w'-]+\s+){0,1}?(?:not|never|no|none|nobody)\b(?!\s+(?:only|just|merely)\b)"
        + @"|\b(?:but|however|though|although|yet)\b[^,;.]{0,40}?(?:\b(?:not|cannot|never)\b|n't\b)[^,;.]{0,25}?\b(?:it|this|that|sponsor\w*|licen[cs]\w*)\b"
        + @"|(?:[,;:(]\s*|\s[–—-]\s+)(?:(?:just|sadly|unfortunately|alas|simply|certainly|definitely|obviously|clearly|though|although|but|however)\s+){0,2}(?:not|never)\b(?!\s+(?:only|just|merely)\b)"
        // What is offered and is not being offered now, or hardly ever, wherever in the rest of the sentence that is
        // said: "(currently paused)", "although this is rare", "as rarely as possible".
        + @"|\b(?:paused|suspended|halted|frozen|discontinued|withdrawn|stopped|ceased|on\s+hold|rare|rarely|seldom|unlikely|unusual|uncommon|as\s+(?:little|infrequently)\s+as)\b"
        // "..., although most roles do not."
        + @"|\b(?:but|however|though|although|yet)\b[^,;.]{0,60}?\b(?:do|does|did|is|are|was|will|would|can|could)\s*(?:not|n't)\s*(?:[.,;!)]|$)", Options, TimeoutMs)]
    private static partial Regex TakenBack();

    // Words that take back what a sentence seems to offer, or put it in doubt. "Stopped", "unlikely", "rarely",
    // "used to" and "we wish we could" are not negations in grammar, and count here. "Without" does not: before the
    // sponsorship it is a refusal of its own, and after it ("for candidates without the right to work") it says
    // who the sponsorship is for.
    [GeneratedRegex(@"\b(?:not|never|no|cannot|unable|neither|nor|nothing|none|nobody|stopped|ceased|discontinued|paused|suspended|unlikely|rarely|seldom|hardly|used\s+to|formerly|wish\s+(?:we|i|that|it)|if\s+only)\b(?!\s+(?:only|just|merely)\b)|n't\b(?!\s+(?:only|just|merely)\b)|\bn/a(?![\w/])|" + Cross, Options, TimeoutMs)]
    private static partial Regex Negation();
}
