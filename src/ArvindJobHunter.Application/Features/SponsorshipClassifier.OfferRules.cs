using System.Text.RegularExpressions;

namespace ArvindJobHunter.Application.Features;

/// <summary>The wordings that can be read as an offer, and the words around them that decide whether they are one.</summary>
public static partial class SponsorshipClassifier
{
    // "Sponsorship", "visa sponsorship", "Skilled Worker visa sponsorship", "full visa sponsorship".
    private const string Np = @"(?:(?:full|free|complete|company|employer|employment|uk|us|u\.s\.|eu|international)\s+)?(?:" + VisaTerm + @"\s+(?:visas?\s+)?(?:(?:and|or|&|/)\s+" + VisaTerm + @"\s+)?)?sponsorships?";

    // A word that may stand in what is offered: "we offer relocation, a pension and visa sponsorship". A word that
    // turns the statement, negates it, asks, puts another relation between the verb and the sponsorship ("advice on",
    // "an alternative to", "jobs for people who need") or starts another clause is not one.
    private const string Plain = @"(?!(?:but|however|although|though|while|whereas|if|unless|until|when|where|whether|who|whom|whose|which|that|because|so|not|no|never|nor|neither|none|without|cannot|can't|won't|don't|doesn't|didn't|isn't|aren't|unable|except|instead|rather|than|lieu|unlike|about|regarding|concerning|on|with|for|to|into|against|versus|beyond|besides|requir\w*|need\w*|seek\w*|want\w*|ask\w*|question\w*|discuss\w*|we|you|they|it|i|is|are|was|were|will|would|can|could|should|must|may|might|do|does|did|has|have|had|only|limited|restricted|partial|occasional|little|minimal|seldom|rarely|hardly|barely|scarcely|zero)\b)[\w'/&+.#-]+";
    private const string Listed = "(?:" + Plain + @"(?:\s*,\s*|\s+)){0,20}?";

    // What may follow the sponsorship that is offered. "Visa sponsorship guidance", "sponsorship questions" and
    // "sponsorship compliance" are other things.
    private const string NpEnd = @"(?=\s*(?:$|[.,;:!)(]|\s[–—-]\s)|\s+(?:for|of|to|and|or|as|in|with|where|if|when|plus|under|through|so|but|which|that|who|from|at|on|too|also|here|package|packages|support|assistance|costs|fees|after|once|until|during|within|upon|while|because|since|unless|except|subject|depending|via|across|throughout|only|&|\+)\b)";

    private const string Company = @"(?:we(?:'re|'ll|'ve)?|they(?:'re|'ll)?|(?:(?:the|this|our|my|your)\s+)?(?:company|employer|client|firm|business|organi[sz]ation))";
    private const string BenefitsNoun = @"(?:(?:(?:our|the|your|company|employee|additional|other|key)\s+)?(?:benefits|perks|package|offer|offering|rewards|compensation)(?:\s+package)?)";

    // What may stand between the one who offers and the verb: "we are happy to offer", "we can also sponsor". A word
    // that makes it less than a plain statement ("only", "usually") is kept, and the statement is read as possible.
    private const string AuxWord = @"(?:will|can|do|does|did|shall|are|is|am|also|gladly|happily|proudly|actively|always|now|currently|regularly|routinely|certainly|definitely|absolutely|able|happy|glad|ready|pleased|delighted|willing|excited|proud|keen|prepared|thrilled|to|be|even|both|still|already|indeed|of\s+course|in\s+fact|not\s+only|(?:don't|do\s+not|does\s+not|doesn't)\s+(?:just|only|merely)|(?<soft>only|solely|exclusively|typically|usually|generally|normally|often|sometimes|occasionally))";
    private const string GiveVerb = @"(?:offer|offers|offering|provide|provides|providing|give|gives|giving|arrange|arranges|arranging|support|supports|supporting|grant|grants|cover|covers|covering|fund|funds|include|includes)";
    // "We provide successful candidates with visa sponsorship."
    private const string Recipient = @"(?:\s+(?:you|(?:(?:successful|eligible|qualified|suitable|international|overseas|all|new|our)\s+)?(?:candidates|applicants|hires|employees|joiners|people|staff))\s+with)?";
    private const string SponsorObject = @"(?:\s*(?:[.!)]|$)|\s+(?:for|in)\s+(?:this|the)\s+(?:role|position|job)\b|\s+(?:" + Plain + @"\s+){0,4}?(?:" + VisaTerm + @"|candidates?|applicants?|employees|hires|talent|engineers|developers|professionals|people|individuals|you(?!r)|them)\b)";
    private const string Able = @"(?:able|happy|glad|pleased|proud|delighted|willing|ready)";

    // What follows "if" when the condition is the applicant's need: "if needed", "if you require it", "if you do not
    // have the right to work", "if you are relocating". The statement holds for the people it is made for.
    private const string Needing = @"(?:(?:you\s+)?(?:need|needed|require|required|necessary|applicable)\b|you\s+(?:do\s+not|don't)\s+(?:(?:yet|already|currently)\s+)?(?:have|hold)\b|you(?:'re|\s+are)\s+(?:relocating|moving|joining|coming|based|from|outside|not\s+(?:a|an|from|based|yet))\b)";

    // A word of the first thing said of a subject, before "and" and a second one: "we [are a licensed sponsor] and can
    // sponsor visas". A word that doubts, hedges or begins another clause is not one. A word that negates may stand
    // there; the statement as a whole then has a negation in it, and is not read as an offer.
    private const string Said = @"(?!(?:if|whether|unless|until|but|however|although|though|while|whereas|who|whom|whose|which|that|may|might|could|would|should|must|ask\w*|question\w*|wonder\w*|doubt\w*|need\w*|requir\w*|only|and)\b)[\w'/&+.#-]+";

    // Words that leave the statement after them as it is.
    private const string Opener = @"(?:and|but|so|also|plus|because|as|since|however|therefore|thus|yes|additionally|furthermore|moreover|fortunately|luckily|happily|importantly|finally|lastly|here|now|today|currently|then|still|naturally|indeed|well|nb|ps|fyi|in\s+addition|of\s+course|as\s+well|in\s+fact|good\s+news|great\s+news|best\s+of\s+all|on\s+top\s+of\s+that|what's\s+more|(?:please\s+|do\s+)?note(?:\s+that)?|please\s+be\s+(?:aware|advised)\s+that|rest\s+assured(?:\s+that)?|the\s+good\s+news\s+is(?:\s+that)?|we(?:\s+are|'re)\s+(?:pleased|happy|proud|delighted|glad|excited|thrilled)\s+to\s+(?:say|confirm|announce|share|report)\s+that|we\s+can\s+confirm\s+that|(?:this|that|which)\s+means(?:\s+that)?|(?:here\s+)?at\s+(?-i:[A-Z][\w&.'-]*(?:\s+[A-Z][\w&.'-]*){0,2})|for\s+(?:this|the|our|all)\s+(?:role|position|job|vacancy|opening|team)s?|(?:if|where|when)\s+(?:needed|required|necessary|applicable)|(?:if|should)\s+you\s+(?:need|require)\s+(?:it|one|sponsorship|a\s+visa))";

    // "Visa sponsorship is available", "sponsorship for this role is provided", "visa sponsorship and a relocation
    // package are available", "Tier 2 sponsorship available". "Visa sponsorship information is available" is not one:
    // what stands between must be a place ("for this role") or another thing that is offered.
    [GeneratedRegex(
        @"\b(?<np>" + Np + @")(?:\s+(?:for|in|to|under|at|within|across|from)\s+(?:" + Plain + @"\s+){1,5}?|\s+(?:and|or|plus|&|as\s+well\s+as)\s+(?:" + Plain + @"\s+){1,5}?|\s+)"
        + @"(?:(?<be>is|are|will\s+be|can\s+be|will\s+also\s+be)\s+)?(?:(?:also|now|currently|fully|readily|gladly)\s+)?(?:(?<soft>only|solely|exclusively|sometimes|usually|often|generally|typically|normally|occasionally)\s+)?"
        + @"(?:available|offered|provided|included|guaranteed|on\s+offer|supported|given|arranged|part\s+of\s+(?:the|our|your)\s+(?:package|offer|benefits))\b", Options, TimeoutMs)]
    private static partial Regex OfferAvailable();

    // "We offer visa sponsorship", "our benefits include a pension and visa sponsorship", "this role offers H-1B
    // sponsorship". A role that "includes" sponsorship may have it among its duties, so a role offers or comes with it.
    [GeneratedRegex(
        @"(?:\bnot\s+only\s+(?:do|does|will|can)\s+)?\b(?:" + Company + @"\s+(?:" + AuxWord + @"\s+){0,5}?" + GiveVerb + Recipient
        + "|" + BenefitsNoun + @"\s+(?:(?:also|now|will|can)\s+){0,2}?(?:include|includes|including|cover|covers|comprise|comprises|contain|contains|feature|features)"
        + "|" + ThisRole + @"\s+(?:(?:also|now|will|can|does)\s+){0,2}?(?:offer|offers|provide|provides|come\s+with|comes\s+with|carry|carries)"
        + @")\s+" + Listed + "(?<np>" + Np + ")" + NpEnd, Options, TimeoutMs)]
    private static partial Regex OfferWeOffer();

    // "We can sponsor" says what is sponsored only by what follows: a visa, the people hired, or nothing more.
    // "We can sponsor your certification" is not about a visa.
    [GeneratedRegex(@"(?:\bnot\s+only\s+(?:do|does|will|can)\s+)?\b" + Company + @"\s+(?:" + AuxWord + @"\s+){0,5}?sponsor(?:s|ing)?" + SponsorObject, Options, TimeoutMs)]
    private static partial Regex OfferWeSponsor();

    // "We are a licensed sponsor and can sponsor visas", "we hire globally and offer visa sponsorship": the second of
    // two things said of the one who offers. What stands between may not negate, doubt or hedge, and "sponsors" must
    // have what is sponsored right after it ("agencies and sponsors of visas" names people).
    [GeneratedRegex(
        @"\b" + Company + @"\s+(?:" + Said + @"\s+){1,8}?and\s+(?:(?:so|also|therefore|thus)\s+)?(?:" + AuxWord + @"\s+){0,5}?(?:" + GiveVerb + Recipient + @"\s+" + Listed + "(?<np>" + Np + ")" + NpEnd
        + @"|sponsor(?:s|ing)?\s+(?:(?:a|an|the|your|their|our|work|employment|skilled|uk|us|new|international|foreign|overseas|all|eligible|successful)\s+){0,3}(?:" + VisaTerm + @"|candidates?|applicants?|employees|hires|talent|engineers|developers|professionals|people|you(?!r)|them)\b)", Options, TimeoutMs)]
    private static partial Regex OfferAlso();

    // "This role is eligible for Skilled Worker visa sponsorship."
    [GeneratedRegex(
        @"\b(?:" + ThisRole + @"|(?:(?:successful|eligible|qualified|suitable|international|overseas|all|new)\s+)?(?:candidates|applicants|hires|employees|joiners)|you(?:'re|'ll)?)\s+(?:(?:is|are|will|be|would|also|fully)\s+){0,3}?(?:eligible\s+for|qualif(?:y|ies)\s+for|entitled\s+to)\s+"
        + Listed + "(?<np>" + Np + ")" + NpEnd, Options, TimeoutMs)]
    private static partial Regex OfferEligible();

    // "You will receive visa sponsorship", "successful candidates get relocation and visa sponsorship".
    [GeneratedRegex(
        @"\b(?:you(?:'ll)?|(?:(?:successful|eligible|international|overseas|all|new)\s+)?(?:candidates|applicants|hires|employees|joiners)|the\s+successful\s+(?:candidate|applicant))\s+(?:(?:will|can|also|would)\s+){0,2}?(?:gets?|receives?|benefits?\s+from|enjoys?|be\s+(?:offered|given|provided\s+with))\s+"
        + Listed + "(?<np>" + Np + ")" + NpEnd, Options, TimeoutMs)]
    private static partial Regex OfferYouGet();

    // A line that leaves the employer out: "Will sponsor visas", "Offering visa sponsorship".
    [GeneratedRegex(
        @"^[^\p{L}\p{N}]*(?:(?:will(?:ing\s+to)?|can|able\s+to|happy\s+to)\s+sponsor" + SponsorObject
        + @"|(?:offering|offers|providing|provides)\s+" + Listed + "(?<np>" + Np + ")" + NpEnd + ")", Options, TimeoutMs)]
    private static partial Regex OfferTelegraphic();

    // What follows the employer's own name: "Contoso offers visa sponsorship", "Contoso will sponsor your visa".
    [GeneratedRegex(
        @"\G\s+(?:(?:also|now|proudly|gladly|happily|currently|actively)\s+)?(?:(?:offers|provides|gives|arranges|supports|covers|funds|(?:will|can|does)\s+(?:also\s+|gladly\s+|happily\s+)?(?:offer|provide|give|arrange|support|cover|fund)|is\s+" + Able + @"\s+to\s+(?:offer|provide|give|arrange|support))\s+"
        + Listed + "(?<np>" + Np + ")" + NpEnd + @"|(?:sponsors|(?:will|can|does)\s+(?:also\s+|gladly\s+|happily\s+)?sponsor|is\s+" + Able + @"\s+to\s+sponsor)" + SponsorObject + ")", Options, TimeoutMs)]
    private static partial Regex OfferByName();

    // "for", "of" or "to" before what the sponsorship is given for or to.
    [GeneratedRegex(@"^\s+(?:for|of|towards|to)\s+\w", Options, TimeoutMs)]
    private static partial Regex Purpose();

    // The people hired, the role, or a visa, as what the sponsorship is for: the word ends the phrase, or a word
    // follows that says more about those people or that role. "For staff training" and "for professional
    // qualifications" name something else, and anything else that sponsorship is "for" makes it another kind.
    [GeneratedRegex(
        @"^\s+(?:for|of|towards|to)\s+(?:(?:this|the|our|all|any|every|each|a|an|successful|eligible|qualified|suitable|international|overseas|foreign|non-\w+|skilled|experienced|exceptional|senior|junior|right|certain|some|selected|specific|other|new|talented|top|outstanding|strong|work|employment|uk|us|eu|skilled\s+worker|tier\s+2|h-?1b)\s+){0,3}"
        + @"(?:candidates?|applicants?|employees|hires|joiners|starters|staff|colleagues|you|those|people|individuals|engineers|developers|talent|professionals|nationals|citizens|residents|workers|expats|graduates|everyone|anyone|roles?|positions?|jobs?|vacanc(?:y|ies)|openings?|posts?|opportunit(?:y|ies)|contracts?|teams?|employment|visas?|permits?)"
        + @"(?=\s*(?:[.,;:!)(]|$)|\s+(?:who|whose|that|which|and|or|with|without|from|in|on|at|of|if|when|where|is|are|will|may|can|as|to|under|through|but|so|already|currently|across|within|outside|based|joining|relocating|moving|requiring|needing|seeking)\b)", Options, TimeoutMs)]
    private static partial Regex PeopleOrRole();

    [GeneratedRegex(@"^(?:the|a|an|our|your|this|that|we|you|they|it|i|he|she|us|them|who|which|what|visa|job|jobs|work|team|group|company|hr|global|digital|tech|new|one|all|any|most|many|some|few|several|others|each|every|both|none|nobody|everyone|anyone|someone|people|employers|companies)$", Options, TimeoutMs)]
    private static partial Regex NotAName();

    [GeneratedRegex(@"^[\s""'“”(\[✅✓✔☑•*-]*(?:" + Opener + @"[\s,:!–—-]*)*$", Options, TimeoutMs)]
    private static partial Regex AllowedLead();

    // The last "and" or "but" before the statement, with what stands before and after it.
    [GeneratedRegex(@"^(?<before>.*)\b(?:and|but|so|because|since|plus|yet)\s+(?<tail>.*)$", Options, TimeoutMs)]
    private static partial Regex ClauseJoin();

    [GeneratedRegex(@"^(?<before>.+?)[\s,]*(?:\b(?:and|plus|as\s+well\s+as)|&|\+)\s*$", Options, TimeoutMs)]
    private static partial Regex ItemJoin();

    // "A permanent position with visa sponsorship available."
    [GeneratedRegex(@"^[\s""'“”(\[✅✓✔☑•*-]*(?:(?:this\s+is\s+)?(?:an?\s+|the\s+)?(?:[\w-]+\s+){0,3}(?:role|position|job|opportunity|contract|vacancy|post)\s+)?with\s*$", Options, TimeoutMs)]
    private static partial Regex WithLead();

    // Words that put what follows them under something else: "information about relocation and ...", "details of the salary and ...".
    [GeneratedRegex(@"(?:\b(?:about|regarding|concerning|on|for|with|without|to|into|over|around|re|covering|explaining|discussing|answering|including|requiring|needing|seeking|than|like|versus|vs)|\b(?:details|information|info|summary|overview|explanation|description|terms|questions?|topics?|matters?|polic(?:y|ies)|guidance|advice)\s+of)\s+(?:[\w'/&+.#-]+\s+){0,3}[\w'/&+.#-]+\W*$", Options, TimeoutMs)]
    private static partial Regex GoverningTail();

    // A word that begins a clause which is still open at the "and" that follows: "roles where relocation and ...".
    [GeneratedRegex(@"\b(?:where|whether|if|unless|when|who|whom|whose|which|that|because|although|though|while|whereas|until|once)\b", Options, TimeoutMs)]
    private static partial Regex Subordinate();

    // A verb that offers, with the sponsorship among the next few words: "offer relocation and visa [sponsorship]".
    [GeneratedRegex(@"\b(?:offer|offers|offering|provide|provides|providing|include|includes|including|get|receive|receives|sponsor|sponsors)\s+(?:[\w'/&+.-]+,?\s+){0,4}$", Options, TimeoutMs)]
    private static partial Regex GoverningVerb();

    // A word that cannot end a clause. After one, a comma does not begin another: "we cannot, unfortunately, offer ...".
    [GeneratedRegex(@"^(?:that|whether|if|unless|and|or|but|nor|not|cannot|can't|don't|doesn't|didn't|won't|isn't|aren't|wouldn't|couldn't|shouldn't|unable|able|to|is|are|was|were|be|been|am|we|you|they|it|i|will|would|can|could|may|might|shall|should|must|do|does|did|has|have|had|the|a|an|of|for|with|about|on|in|at|by|as|than|because|since|when|where|while|although|though|whereas|also|only|just|confirm|know|say|think|believe|guarantee|promise|sure|certain|aware|note|mean|means|ensure|assume|offer|offers|provide|provides|include|includes|get|give|need|require|regret|afraid|doubt)$", Options, TimeoutMs)]
    private static partial Regex OpenWord();

    // A phrase set between two commas, inside the clause that began before it: ", at this time,", ", however,".
    [GeneratedRegex(@"^(?:at|in|for|on|as|by|to|with|under|during|after|before|unfortunately|sadly|regrettably|however|though|therefore|frankly|currently|presently|alas|of\s+course|right\s+now|naturally|admittedly|honestly|generally|typically|usually|sometimes)\b(?:\s+\S+){0,4}$", Options, TimeoutMs)]
    private static partial Regex Insertion();

    // Words that ask, or leave open, whether what follows is so. "If needed" and "if you require it" speak of the
    // applicant's need, and leave the statement as it is.
    [GeneratedRegex(@"\b(?:whether|unless|in\s+case|if(?!\s+" + Needing + @")|ask|asks|asked|asking|questions?|query|queries|enquir\w+|inquir\w+|find\s+out|unsure|not\s+sure|unclear|uncertain|unknown|depends|depend|wonder\w*|tbc|tbd|to\s+be\s+(?:confirmed|determined|decided)|let\s+(?:you|us|me)\s+know|rumou?rs?|myth|doubt\w*|don't\s+know|do\s+not\s+know)\b", Options, TimeoutMs)]
    private static partial Regex Doubt();

    // "If you join us from abroad, ..." at the start of a sentence: a condition, with the statement after the comma.
    [GeneratedRegex(@"^\W*(?:if|provided(?:\s+that)?|as\s+long\s+as|assuming)\b[^,;:]*,\s*", Options, TimeoutMs)]
    private static partial Regex ConditionFirst();

    [GeneratedRegex(@"\b(?:say|says|said|think|thinks|believe|believes|know|knows|confirm|confirms|guarantee|guarantees|promise|promises|claim|claims|assume|assumes|expect|expects|mean|means|suggest|suggests|imply|implies|true|case|sure|certain|that)\b", Options, TimeoutMs)]
    private static partial Regex Reporting();

    // "Only", "limited to", "for certain roles", "in rare cases": offered to some, which is not offered for this posting.
    [GeneratedRegex(@"(?<!\bnot\s+)\b(?:only|solely|exclusively)\b|\b(?:limited|restricted)\s+to\b|\b(?:for|in|at|from|with)\s+(?:certain|some|selected|select|specific|particular|senior|other|rare|special|limited|individual|a\s+few|few)\s+\w+|\belsewhere\b", Options, TimeoutMs)]
    private static partial Regex Restricted();

    // "Except for contractors", "apart from interns": offered, and not to everyone.
    [GeneratedRegex(@"\b(?:except|excluding|apart\s+from|other\s+than|with\s+the\s+exception\s+of|save\s+for)\b", Options, TimeoutMs)]
    private static partial Regex Excepted();

    // What is offered once something else has happened, where something else holds, or later, is not offered as it
    // stands: "once we hold a licence", "after probation", "where the role qualifies", "from 2027". "If needed" and
    // "where required" speak of the applicant's need. "(Terms apply)" says that there are conditions.
    [GeneratedRegex(@"\b(?:once|when|where|as\s+soon\s+as|after|pending|provided\s+that|if|unless|until|as\s+long\s+as|assuming)\b(?!\s+" + Needing + @")|\bfrom\s+(?:19|20)\d\d\b|\bnext\s+year\b|\bin\s+(?:the\s+)?future\b|\b(?:soon|eventually|one\s+day)\b|\b(?:up)?on\s+request\b|\b" + ConditionsApply, Options, TimeoutMs)]
    private static partial Regex ConditionAfter();

    // A short value after a colon: "...: N", "...: see below".
    [GeneratedRegex(@"^\s*[:=|]\s*\S+(?:\s+\S+){0,2}\s*$", Options, TimeoutMs)]
    private static partial Regex ValueFollows();

    // A question without its mark: "Do you sponsor visas", "Is visa sponsorship available for this position".
    [GeneratedRegex(@"^\W*(?:(?:faq|q|question)\W+)?(?:do|does|did|will|would|can|could|is|are|has|have)\s+(?:(?:you|we|they|i|it|there|the|this|that|these|those|your|our|my|a|an|any|visa|visas|sponsorship|candidates|applicants|employers?|compan(?:y|ies))\b|(?-i:[A-Z][\w&.'-]*)\s+(?:offer|provide|sponsor|support)\b)", Options, TimeoutMs)]
    private static partial Regex Inversion();

    // "Label: value", "Label = value", "Label | value", "Label - value", "Label (Y/N): N". The choice is not part of the label.
    [GeneratedRegex(@"^(?<label>[^:=|]{1,160}?)\s*(?:\(\s*(?:y\s*/\s*n|yes\s*/\s*no)\s*\))?\s*(?:[:=|]|\s[–—-]\s)\s*(?<value>[^:=|]{1,90}?)\s*$", Options, TimeoutMs)]
    private static partial Regex LabelLine();

    [GeneratedRegex(@"^(?<label>[^()]{1,160}?)\s*\(\s*(?<value>[^()]{1,90}?)\s*\)\W*$", Options, TimeoutMs)]
    private static partial Regex LabelInBrackets();

    // The forms a posting uses as a label for whether sponsorship is offered.
    [GeneratedRegex(
        @"^[^\p{L}\p{N}]*(?:(?:is|are)\s+" + Np + @"\s+(?:available|offered|provided|possible|supported|included)"
        + @"|(?:do|does|will|can)\s+(?:you|we|the\s+(?:company|employer)|this\s+(?:company|employer))\s+(?:(?:offer|provide|support)\s+" + Np + @"|sponsor(?:\s+(?:" + Plain + @"\s+){0,2}?" + VisaTerm + ")?)"
        + @"|(?:(?:the\s+)?(?:employer|company)|we)\s+(?:will|can)\s+sponsor(?:\s+(?:" + Plain + @"\s+){0,2}?" + VisaTerm + ")?"
        + @"|(?:will|can)\s+sponsor(?:\s+" + VisaTerm + ")?"
        + "|" + Np + @"(?:\s+(?:available|offered|provided|possible|supported|support|package|assistance|included))?"
        + @")(?:\s+for\s+" + ThisRole + @")?\s*$", Options, TimeoutMs)]
    private static partial Regex LabelForm();

    [GeneratedRegex(
        @"^[^\p{L}\p{N}❌✗✘✖🚫⛔]*(?:(?:unfortunately|sadly|currently|sorry)[,\s]+)*(?:no|none|nope|n|not\s+(?:available|offered|provided|possible|supported|applicable|included|currently|yet|at\s+(?:this|the)\s+(?:time|moment|stage))|n/a|unavailable|false|not|" + Cross + ")"
        + @"(?:[,\s]+(?:sorry|unfortunately|for\s+" + ThisRole + @"|at\s+(?:this|the)\s+(?:time|moment|stage)|currently|right\s+now|at\s+present))*(?:\s*\([^()]*\))?[^\p{L}\p{N}]*$", Options, TimeoutMs)]
    private static partial Regex NegativeValue();

    [GeneratedRegex(@"^[^\p{L}\p{N}✅✓✔☑]*(?:yes|y|available|offered|provided|included|supported|true|" + Tick + @")(?:[,\s]+(?:for\s+" + ThisRole + @"|of\s+course|absolutely|definitely|indeed))*[^\p{L}\p{N}]*$", Options, TimeoutMs)]
    private static partial Regex PositiveValue();

    [GeneratedRegex(@"^\W*(?:possible|possibly|maybe|case[- ]by[- ]case|on request|considered|negotiable|to be discussed)\W*$", Options, TimeoutMs)]
    private static partial Regex PossibleValue();

    [GeneratedRegex(@"^\W*(?:yes|available|offered|provided|included|supported)\b", Options, TimeoutMs)]
    private static partial Regex PositiveStart();

    [GeneratedRegex(@"not\b|n't\b|\bno\b|\bnever\b|\bunable\b|\bexclu|\bmissing\b|\bbenefit|\bperk|\breward|\boffer|\bpackage|\bcompensation|\bget\b|\breceive\b|\benjoy\b|\bin\s+return\b|\bwhy\s+(?:join|work)\b|\bin\s+it\s+for\s+you\b|\bprovide\b|\bgive\b|\bexpect\b", Options, TimeoutMs)]
    private static partial Regex HeadingHint();

    // A heading that says what is not offered. The verb stands at its end, so that something is still to follow:
    // "What we don't offer", "we are unable to provide the following". "We do not offer remote work" is complete.
    [GeneratedRegex(
        @"\b" + Neg + AuxRun + @"(?:" + Giving + @"|get|receive|have)(?:\s+with)?(?:\s+(?:you|candidates|applicants|employees))?(?:\s+(?:(?:any\s+of\s+)?the\s+following|these|this|below|here|either))?(?:\s+benefits)?(?:\s+(?:at\s+(?:the|this)\s+(?:moment|time)|at\s+present|currently|right\s+now|yet|unfortunately|sadly))?\s*$"
        + @"|^(?:excluded|exclusions?|what's\s+missing|not\s+part\s+of\s+(?:the|this|our)\s+(?:package|offer|role|contract))\s*$"
        + @"|(?:\b(?:not|no\s+longer|never)|n't)\s+(?:included|offered|provided|available|on\s+offer|covered)\s*$|\bexcluded\s*$", Options, TimeoutMs)]
    private static partial Regex RefusingHeading();

    // A heading says what is offered by what it begins with: "Benefits", "Our perks and benefits", "What we offer",
    // "In return, you will get", "Why join us", "Here is what we offer to everyone who joins". A line that has such
    // a word somewhere in it ("Send your CV and current compensation with the subject line") is not one.
    [GeneratedRegex(
        @"^[^\p{L}\p{N}]*(?:"
        + @"(?:(?:our|your|the|company|employee|staff|additional|other|key|great|more|some|all|many|few|a|of|top|core|extra|full|total|main|salary|pay|bonus|compensation|and)\b[\s,/&]*){0,4}(?:benefits?|perks?|rewards?|package|compensation)\b"
        + @"|(?:(?:in\s+return|in\s+addition|on\s+top\s+of\s+that|here(?:'s|\s+is)\s+what|plus|and|also)[,\s]+)?(?:we(?:'ll|\s+will|\s+can)?\s+(?:also\s+)?(?:offer|provide|give)\b|what\s+we\s+(?:can\s+|also\s+)?(?:offer|provide|give)\b"
        + @"|what\s+you(?:'ll|\s+will|\s+can)?\s+(?:also\s+)?(?:get|receive|enjoy|expect)\b|what's\s+in\s+it\s+for\s+you\b|you(?:'ll|\s+will|\s+can)?\s+(?:also\s+)?(?:get|receive|enjoy|benefit\s+from)\b"
        + @"|why\s+(?:join|work)\b|(?:on|our|the)\s+offer\b|in\s+return\b))", Options, TimeoutMs)]
    private static partial Regex OfferingHeading();

    // The questions that postings use as a heading for what they offer. The whole line is the question.
    [GeneratedRegex(
        @"^\W*(?:(?:so[,\s]+)?what(?:'s|\s+is)\s+in\s+it\s+for\s+you|what\s+(?:do\s+|can\s+)?we\s+offer(?:\s+you)?|what\s+do\s+you\s+get(?:\s+in\s+return)?|what\s+(?:will\s+)?you(?:'ll)?\s+(?:will\s+)?(?:get|receive)(?:\s+in\s+return)?"
        + @"|what\s+can\s+you\s+expect(?:\s+from\s+us)?|why\s+(?:join|work\s+(?:with|for|at))\s+(?:us|[\w&.'-]+))\W*$", Options, TimeoutMs)]
    private static partial Regex OfferingQuestion();

    // A line that has the reader choose or say something: what follows it is a choice or an answer, not what is offered.
    [GeneratedRegex(@"\b(?:which|select|choose|tick|pick|prefer\w*|interested|looking\s+for|matters?|important\s+to\s+you|do\s+you|would\s+you|are\s+you|tell\s+us|please\s+(?:indicate|state|list|specify)|you\s+(?:need|want|require|expect|would\s+like)|current|previous|expected|desired|required|requested|expectations?|history)\b", Options, TimeoutMs)]
    private static partial Regex AsksTheReader();

    // A line about what the employer sells or about those it sells to, not about what is offered to the person hired:
    // "Our package for clients includes".
    [GeneratedRegex(@"\b(?:clients?|customers?|users?|products?|platform|solutions?|software|competitors?)\b", Options, TimeoutMs)]
    private static partial Regex AboutSomethingElse();

    // Words of a line that names what the person hired does or must know, not what is offered.
    [GeneratedRegex(@"\b(?:responsib\w+|duties|tasks|requirements?|qualifications?|skills|experience|knowledge|understanding|familiarity|expertise|background|exposure|ability|proficiency|awareness|what\s+you(?:'ll|\s+will)\s+do|your\s+role|the\s+role|about\s+you|must[- ]haves?|nice\s+to\s+have|day[- ]to[- ]day|managing|handling|administration|administering|processing|supporting|advising|coordinating|overseeing|ensuring|maintaining|topics?|agenda|training\s+on)\b", Options, TimeoutMs)]
    private static partial Regex Duty();

    // The words and nothing else: a label, a list item, a table cell. "If needed" beside them speaks of the reader's need.
    [GeneratedRegex(@"^[^\p{L}\p{N}]*" + Np + @"(?:\s+(?:package|support|assistance))?(?:\s*[(,]?\s*(?:if|where|when|as)\s+(?:needed|required|necessary|applicable)\s*\)?)?\s*[:.!]?$", Options, TimeoutMs)]
    private static partial Regex BareItem();

    // A line that begins with them, as lists of benefits do: "Visa sponsorship for you and your family".
    [GeneratedRegex(@"^[^\p{L}\p{N}]*" + Np + @"\s+(?:for|and|plus|including|incl\.?|with|&|\+)(?!\w)", Options, TimeoutMs)]
    private static partial Regex LeadingItem();

    // One of several things named together: after a comma, a colon or "and", and before a comma, "and" or the end.
    [GeneratedRegex(@"(?:^[^\p{L}\p{N}]*|[,;:(/|]\s*|\b(?:and|plus)\s+|[&+]\s*)" + Np + @"\s*(?:$|[,;.)(/|+&!]|(?:and|plus)\b)", Options, TimeoutMs)]
    private static partial Regex ListMember();

    // Things named one after the other, and no word that makes a statement of them.
    [GeneratedRegex(@"^[^\p{L}\p{N}]*(?:" + Plain + @"(?:\s*[,/|&+]\s*|\s+)){0,40}" + Plain + @"[.!]?$", Options, TimeoutMs)]
    private static partial Regex PureList();

    // Words that only a list of benefits has.
    [GeneratedRegex(@"\b(?:competitive\s+(?:salary|pay|compensation)|pension|bonus(?:es)?|stock\s+options?|share\s+options?|equity|health\s*(?:care|insurance)|medical\s+insurance|private\s+(?:medical|health)|dental|\d+\s+days\s+(?:of\s+)?(?:holiday|annual\s+leave|vacation|leave)|annual\s+leave|paid\s+(?:time\s+off|holiday|leave)|pto|relocation\s+(?:packages?|assistance|support|allowance|bonus|budget)|gym|flexible\s+(?:hours|working)|hybrid\s+working|remote\s+working|(?:training|learning)\s+budget|401k|401\(k\)|life\s+insurance|company\s+car|free\s+(?:lunch|lunches|snacks)|parental\s+leave|sign[- ]on\s+bonus|wellness)\b", Options, TimeoutMs)]
    private static partial Regex Benefit();

    [GeneratedRegex(@"^\s*" + Tick, Options, TimeoutMs)]
    private static partial Regex TickFirst();

    // In a title, the words set apart from the name of the job: "Engineer (Visa Sponsorship)", "Engineer - Visa Sponsorship", "Engineer | Visa Sponsorship".
    [GeneratedRegex(@"(?:[(\[|–—/]|\s-\s|,)\s*(?:with\s+)?(?:(?:full|uk|us|eu)\s+)?" + VisaTerm + @"\s+" + Sp + @"\s*[)\]]?\s*$|^" + VisaTerm + @"\s+" + Sp + @"\s*(?:[|–—/:]|\s-\s)", Options, TimeoutMs)]
    private static partial Regex TitleTag();

    // "Visa Sponsored .NET Engineer". In a sentence, "a Visa-sponsored programme" and "on a sponsored visa" say other things.
    [GeneratedRegex(@"\bvisa[- ]sponsor(?:ed|ing)\b|\bsponsored\s+(?:work\s+)?visa\b", Options, TimeoutMs)]
    private static partial Regex TitleSponsored();

    // A job whose work is sponsorship: "HR Advisor", "Immigration Paralegal", "Visa Sponsorship Coordinator".
    [GeneratedRegex(@"\b(?:hr|human\s+resources|people|talent|recruit\w*|immigration|mobility|legal|compliance|visa|sponsorship|licen[cs]ing)\b.*\b(?:advis[eo]r|officer|coordinator|co-ordinator|specialist|manager|consultant|administrator|assistant|partner|analyst|lead|executive|associate|counsel|director|head|generalist)\b|\b(?:paralegal|solicitor|lawyer|attorney|caseworker|recruiter)\b", Options, TimeoutMs)]
    private static partial Regex HrTitle();
}
