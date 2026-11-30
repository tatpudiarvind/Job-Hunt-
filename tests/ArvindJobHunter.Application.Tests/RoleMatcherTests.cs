using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// Phase 2, step 2.3: a title is compared with the roles the user looks for by the words that tell a role apart.
/// The same comparison ranks postings in discovery and decides, in every source, whether a posting is read further.
/// </summary>
public sealed class RoleMatcherTests
{
    [Theory]
    // The usual spellings of one word are one word.
    [InlineData("Full-Stack Engineer", "Fullstack Engineer")]
    [InlineData("Full-Stack Engineer", "Full Stack Engineer")]
    [InlineData("Fullstack Engineer", "Senior Full-Stack Engineer")]
    [InlineData("Backend Engineer", "Back-End Engineer")]
    [InlineData("Backend Engineer", "Back End Engineer")]
    [InlineData("Frontend Developer", "Front-end Developer")]
    [InlineData(".NET Developer", "Dotnet Developer")]
    [InlineData(".NET Developer", "Dot Net Developer")]
    [InlineData("C# Developer", "C Sharp Developer")]
    [InlineData("DevOps Engineer", "Dev-Ops Engineer")]
    [InlineData("Node.js Developer", "NodeJS Developer")]
    // Someone who builds software is an engineer, a developer or a programmer.
    [InlineData("Backend Engineer", "Backend Developer")]
    [InlineData(".NET Developer", ".NET Engineer")]
    [InlineData("Software Engineer", "Software Programmer")]
    // The level, the contract and "(m/f/d)" do not tell one role from another.
    [InlineData("Backend Engineer", "Senior Backend Engineer II")]
    [InlineData("Senior Backend Engineer", "Backend Engineer")]
    [InlineData("Backend Engineer", "Sr. Backend Engineer (m/f/d)")]
    [InlineData("Backend Engineer", "Backend Engineer m/w/d - Remote")]
    [InlineData("Backend Engineer", "Lead Backend Engineer (all genders)")]
    // The words of the role may stand anywhere in the title.
    [InlineData("Backend Engineer", "Software Engineer, Backend")]
    [InlineData(".NET Developer", "Software Engineer (.NET)")]
    [InlineData(".NET Developer", "C#/.NET Engineer")]
    [InlineData("React Developer", "Frontend Engineer - React")]
    // A word that says another one as well.
    [InlineData(".NET Developer", "ASP.NET Developer")]
    [InlineData("React Developer", "React.js Developer")]
    // A role that names no builder is matched by its words alone.
    [InlineData("Data Scientist", "Senior Data Scientist")]
    [InlineData("DevOps", "DevOps Engineer")]
    public void ATitleThatHasEveryWordOfTheRole_Matches(string role, string title)
    {
        var closeness = RoleMatcher.Best(title, [role]);

        Assert.Equal(RoleMatcher.FullPoints, closeness.Points);
        Assert.True(closeness.Full);
        Assert.Equal(role, closeness.Term);
    }

    [Theory]
    // One shared word such as "engineer" is not a match: it was worth ten points before this step.
    [InlineData("Backend Engineer", "Platform Engineer")]
    [InlineData("Software Engineer", "Backend Engineer")]
    [InlineData(".NET Developer", "Java Developer")]
    [InlineData(".NET Developer", "C# Engineer")]
    // A role that builds software is not matched by a title that manages, sells or supports it.
    [InlineData("Backend Engineer", "Backend Engineering Manager")]
    [InlineData("Software Engineer", "Software Engineering Director")]
    [InlineData("Backend Engineer", "Sales Engineer, Backend Platform")]
    [InlineData("Backend Engineer", "Support Engineer (Backend)")]
    [InlineData("Software Engineer", "Software Sales Executive")]
    // Not a word of the role inside another word.
    [InlineData("Java Developer", "JavaScript Developer")]
    [InlineData("React Developer", "Reactive Systems Developer")]
    // One of three words that tell the role apart is less than half of them.
    [InlineData(".NET Backend Cloud Developer", "Cloud Engineer")]
    [InlineData("Backend Engineer", "")]
    [InlineData("", "Backend Engineer")]
    [InlineData("Senior", "Senior Backend Engineer")]
    public void ATitleThatIsAnotherRole_DoesNotMatch(string role, string title)
    {
        var closeness = RoleMatcher.Best(title, [role]);

        Assert.Equal(0, closeness.Points);
        Assert.Null(closeness.Term);
    }

    [Theory]
    // At least half of the words that tell the role apart.
    [InlineData("Applied AI Engineer", "AI Engineer")]
    [InlineData("Senior .NET Backend Developer", "Backend Engineer")]
    // A role as general as "Developer" is close to every title that builds software, and the same as none.
    [InlineData("Developer", "Backend Developer")]
    [InlineData("Senior Engineer", "Platform Engineer")]
    public void ATitleThatHasHalfOfTheRole_OrARoleThatIsVeryGeneral_IsClose_NotAMatch(string role, string title)
    {
        var closeness = RoleMatcher.Best(title, [role]);

        Assert.Equal(RoleMatcher.PartialPoints, closeness.Points);
        Assert.False(closeness.Full);
        Assert.Equal(role, closeness.Term);
    }

    [Fact]
    public void ASalesEngineer_IsMatched_WhenThatIsTheRoleTheUserLooksFor()
    {
        Assert.Equal(RoleMatcher.FullPoints, RoleMatcher.Best("Senior Sales Engineer", ["Sales Engineer"]).Points);
    }

    [Fact]
    public void AnAlias_IsWhatMakesACSharpEngineerADotNetDeveloper_AndTheAnswerNamesIt()
    {
        var family = new RoleFamily { Name = ".NET Developer", Aliases = ["C# Developer", "ASP.NET Core Developer"] };

        var withoutTheAlias = RoleMatcher.Best("Senior C# Engineer", [family.Name]);
        var withIt = RoleMatcher.Best("Senior C# Engineer", family.Terms());

        // Nothing is derived: that the two are one role is something the user says.
        Assert.Equal(0, withoutTheAlias.Points);
        Assert.Equal(RoleMatcher.FullPoints, withIt.Points);
        Assert.Equal("C# Developer", withIt.Term);
    }

    [Fact]
    public void TheClosestRoleWins_AndTheFirstNamedAmongEquals()
    {
        var roles = new RoleSet(["Engineer", "Applied AI Engineer", "AI Engineer", " ai engineer ", null, ""]);

        var best = roles.Best("Senior AI Engineer");

        Assert.Equal(3, roles.Count);
        Assert.Equal(RoleMatcher.FullPoints, best.Points);
        Assert.Equal("AI Engineer", best.Term);
        Assert.Equal("Engineer", roles.Best("Platform Engineer").Term);
        Assert.Equal(default, new RoleSet([]).Best("Backend Engineer"));
    }

    [Theory]
    [InlineData("We use Java and Kotlin.", "Java", true)]
    [InlineData("We use JavaScript.", "Java", false)]
    [InlineData("C#, .NET and Azure", "C#", true)]
    [InlineData("C#, .NET and Azure", "C", false)]
    [InlineData("C++ and Rust", "C", false)]
    [InlineData("C++ and Rust", "C++", true)]
    [InlineData("Go, Rust", "Go", true)]
    [InlineData("Google Cloud", "Go", false)]
    [InlineData("ASP.NET Core", ".NET", false)]
    [InlineData("(.NET)", ".NET", true)]
    [InlineData("react and node", " React ", true)]
    [InlineData("", "React", false)]
    [InlineData("React", "", false)]
    [InlineData(null, "React", false)]
    public void APhrase_IsFoundAsWholeWords_InAnyCase(string? text, string phrase, bool found)
    {
        Assert.Equal(found, RoleMatcher.ContainsPhrase(text, phrase));
    }

    // Review 3, finding 4. A phrase of one or two letters is too easily a word of its own: "Go" was found in "go the
    // extra mile", "C" in "C-level" and "R" in "R&D", and each gave a posting a skill it does not ask for.
    [Theory]
    [InlineData("Go, Rust and Kafka", "Go", true)]
    [InlineData("Services in Go/Rust", "Go", true)]
    [InlineData("You go the extra mile.", "Go", false)]
    [InlineData("Go-to-market strategy", "Go", false)]
    [InlineData("C-level stakeholders", "C", false)]
    [InlineData("Objective-C", "C", false)]
    [InlineData("C, C++ and Rust", "C", true)]
    [InlineData("Our R&D department", "R", false)]
    [InlineData("Statistics in R.", "R", true)]
    [InlineData("AI/ML", "AI", true)]
    [InlineData("ai tools", "AI", false)]
    [InlineData("AI-powered search", "AI", false)]
    // A longer phrase is found in any case and beside a hyphen, and "&" joins a name there as well.
    [InlineData("sql-based reporting", "SQL", true)]
    [InlineData("M&A and SQL", "SQL", true)]
    [InlineData("AT&T", "AT&T", true)]
    [InlineData("the PL&SQL team", "SQL", false)]
    // A name of two characters that are not both letters is no word of the language: it is found in any case and beside a hyphen.
    [InlineData("senior c# developer", "C#", true)]
    [InlineData("C#-based services", "C#", true)]
    public void AShortPhrase_IsFoundInItsOwnCaseOnly_AndNothingIsFoundInsideAJoinedName(string text, string phrase, bool found)
    {
        Assert.Equal(found, RoleMatcher.ContainsPhrase(text, phrase));
    }

    [Theory]
    [InlineData("REST APIs", "REST API", true, false)]
    [InlineData("Microservices", "Microservice", true, false)]
    [InlineData("REST API", "REST API", true, true)]
    // A lower-case "s" only, and what follows it must end the word.
    [InlineData("REST APIS", "REST API", false, false)]
    [InlineData("Javascript", "Java", false, false)]
    // Not for a phrase of fewer than three characters, nor for one that does not end in a letter.
    [InlineData("iOS", "iO", false, false)]
    [InlineData("Gos", "Go", false, false)]
    [InlineData("C#s", "C#", false, false)]
    [InlineData("C++s", "C++", false, false)]
    public void ThePluralOfAPhrase_CountsAsThePhrase_WhereItIsAskedFor(string text, string phrase, bool withPlural, bool without)
    {
        Assert.Equal(withPlural, RoleMatcher.ContainsPhraseOrItsPlural(text, phrase));
        Assert.Equal(without, RoleMatcher.ContainsPhrase(text, phrase));
    }

    // A name that is a word of the language as well is found in the case it is written in only.
    [Theory]
    [InlineData("REST APIs", "REST", true)]
    [InlineData("You work with the rest of the team.", "REST", false)]
    [InlineData("Rest assured, we hire.", "REST", false)]
    public void APhraseAskedForInItsOwnCase_IsFoundInThatCaseOnly(string text, string phrase, bool found)
    {
        Assert.Equal(found, RoleMatcher.ContainsPhraseInItsOwnCase(text, phrase));
    }

    // Each place, by the same rules, and none counted twice.
    [Theory]
    [InlineData("C# and c#, C#. C++ and C#s", "C#", false, new[] { 0, 7, 11 })]
    [InlineData("REST APIs, a REST API and the rest", "REST API", false, new[] { 0, 13 })]
    [InlineData("REST APIs, a REST API and the rest", "REST", true, new[] { 0, 13 })]
    [InlineData("Go, go, Go-to and Google", "Go", false, new[] { 0 })]
    [InlineData("peer to peer to peer", "peer to peer", false, new[] { 0 })]
    [InlineData("", "C#", false, new int[0])]
    public void EachPlaceOfAPhrase_IsFound_ByTheSameRules(string text, string phrase, bool ownCase, int[] starts)
    {
        var occurrences = RoleMatcher.Occurrences(text, phrase, ownCase);

        Assert.Equal(starts, occurrences.Select(o => o.Index));
        Assert.All(occurrences, o => Assert.True(RoleMatcher.ContainsPhraseOrItsPlural(text.Substring(o.Index, o.Length), phrase) || ownCase));
    }

    // ---- What every source asks of a posting before it reads it further

    private static JobDiscoveryRequest Request(string[] roles, string[] skills, string? currentRole = null) =>
        new(currentRole, skills, [], roles, [], [], null, SponsorshipFilterMode.RELAXED, 20, [], 60);

    private static DiscoveredJobPosting Posting(string title, string description, params string[] tags) =>
        new("1", title, "Contoso", "Berlin, Germany", "Fake", "https://example.com/1", description, tags);

    [Fact]
    public void APosting_IsReadFurther_WhenItsTitleIsCloseToARole_OrItNamesAVerifiedSkill()
    {
        var relevance = new PostingRelevance(Request([".NET Developer", "C# Developer"], ["Azure", "Java"], currentRole: "Platform Engineer"));

        Assert.True(relevance.Includes(Posting("Senior C# Engineer", "We build things.")));
        Assert.True(relevance.Includes(Posting("Marketing Manager", "You will buy Azure credits.")));
        Assert.True(relevance.Includes(Posting("Marketing Manager", "We build things.", "Azure")));
        // The current role of the profile is one of the roles.
        Assert.True(relevance.Includes(Posting("Staff Platform Engineer", "We build things.")));
        Assert.False(relevance.Includes(Posting("Marketing Manager", "We build things.")));
        // "Java" inside "JavaScript" is not the skill. The sources looked for it as any run of letters before this step.
        Assert.False(relevance.Includes(Posting("Marketing Manager", "We use JavaScript.")));
        // A role named in the text and not in the title does not make the posting that role.
        Assert.False(relevance.Includes(Posting("Recruiter", "You will hire a .NET Developer.")));
    }

    [Fact]
    public void WithoutAVerifiedSkill_NoPostingIsLeftOutByTheSources()
    {
        var relevance = new PostingRelevance(Request(["Backend Engineer"], []));

        Assert.True(relevance.Includes(Posting("Marketing Manager", "We build things.")));
    }
}
