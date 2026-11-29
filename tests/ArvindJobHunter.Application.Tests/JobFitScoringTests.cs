using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// The fit score is worked out by fixed rules from what is stored. Each test names one part of it: what earns its
/// points, what earns none, and what leaves the part out of the total.
/// </summary>
public sealed class JobFitScoringTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private static JobSearchPreferences Saved(string[]? roles = null, string[]? countries = null, string[]? priority = null, string[]? modes = null, bool? remoteWithoutArea = null) => new()
    {
        RoleFamilies = (roles ?? []).Select(role => new RoleFamily { Name = role }).ToList(),
        PreferredCountries = countries ?? [],
        PriorityCountries = priority ?? [],
        WorkModes = modes ?? [],
        IncludeRemoteWithoutArea = remoteWithoutArea
    };

    private static JobFitInput Input(
        string title = "Senior .NET Developer",
        string location = "Berlin, Germany",
        string description = "We build payment services. We offer visa sponsorship. Hybrid working.",
        string[]? required = null,
        string[]? preferred = null,
        string[]? skills = null,
        JobSearchPreferences? saved = null,
        JobDiscoveryDefaults? defaults = null,
        SponsorshipFilterMode mode = SponsorshipFilterMode.RELAXED,
        string? currentRole = null,
        int? postedDaysAgo = 2,
        string? countryOfTheJob = null)
    {
        var job = Job.Create(title, "Contoso", location, "Fake", "https://careers.example.com/jobs/1", description);
        if (countryOfTheJob is not null) job = job.WithCountry(countryOfTheJob);
        // The date its source gave for the posting.
        if (postedDaysAgo is { } days) job = job with { PostedAt = Now.AddDays(-days) };
        var analysis = new JobAnalysis(required ?? ["C#", "Azure"], preferred ?? ["Docker"], "Senior", "", [], Now);
        var preferences = EffectiveJobSearchPreferences.From(saved ?? Saved(roles: [".NET Developer"], countries: ["Germany"], priority: ["Germany"], modes: ["Hybrid"]), defaults);
        return new JobFitInput(job, analysis, skills ?? ["C#", "Azure", "Docker"], preferences, mode, currentRole, Now);
    }

    private static JobFitComponent Part(JobMatch match, string key) => Assert.Single(match.Fit!.Components, part => part.Key == key);

    [Fact]
    public void AJobThatMeetsEveryPart_ScoresAHundred_AndEveryPartIsListedWithItsWeight()
    {
        var match = JobFitScoring.Score(Input());

        Assert.Equal(100, match.Score);
        Assert.Equal(100, match.Fit!.EvaluatedWeight);
        Assert.Equal(
            [JobFitComponents.RequiredSkills, JobFitComponents.PreferredSkills, JobFitComponents.Role, JobFitComponents.Location, JobFitComponents.WorkMode, JobFitComponents.Sponsorship, JobFitComponents.Freshness],
            match.Fit.Components.Select(part => part.Key));
        Assert.Equal([45, 10, 15, 10, 5, 10, 5], match.Fit.Components.Select(part => part.Weight));
        Assert.Equal(100, match.Fit.Components.Sum(part => part.Weight));
        Assert.All(match.Fit.Components, part => Assert.Equal(part.Weight, part.Points));
        Assert.Empty(match.Fit.Warnings);
        Assert.Equal(Now, match.MatchedAt);
    }

    [Fact]
    public void TheScoreSaysWhichRulesItWasWorkedOutBy()
    {
        Assert.Equal(1, JobFitScoring.RulesVersion);
        Assert.Equal(JobFitScoring.RulesVersion, JobFitScoring.Score(Input()).Fit!.RulesVersion);
    }

    [Fact]
    public void TheSameInput_GivesTheSameScoreAndTheSameBreakdown()
    {
        var first = JobFitScoring.Score(Input(required: ["C#", "Kafka", "Azure"], skills: ["Azure", "C#"]));
        var second = JobFitScoring.Score(Input(required: ["C#", "Kafka", "Azure"], skills: ["Azure", "C#"]));

        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
    }

    [Theory]
    [InlineData(4, 4, 45)]
    [InlineData(3, 4, 34)]
    [InlineData(2, 4, 23)]
    [InlineData(1, 4, 11)]
    [InlineData(0, 4, 0)]
    [InlineData(1, 3, 15)]
    public void RequiredSkills_EarnTheShareOfTheirWeightThatIsCovered(int covered, int of, int points)
    {
        var required = Enumerable.Range(1, of).Select(number => $"Skill{number}").ToArray();
        var match = JobFitScoring.Score(Input(required: required, skills: required.Take(covered).ToArray()));

        var part = Part(match, JobFitComponents.RequiredSkills);
        Assert.Equal(points, part.Points);
        Assert.Equal(covered, part.Matched.Count);
        Assert.Equal(required.Skip(covered), part.Missing);
        Assert.Equal($"{covered} of {of} are covered by your verified skills.", part.Detail);
    }

    [Fact]
    public void PreferredSkills_EarnTheirShare_AndASkillThatIsAlsoRequiredIsNotCountedTwice()
    {
        var match = JobFitScoring.Score(Input(required: ["C#"], preferred: ["Docker", "Kafka", "c#"], skills: ["C#", "Docker"]));

        var part = Part(match, JobFitComponents.PreferredSkills);
        Assert.Equal(5, part.Points);
        Assert.Equal(["Docker"], part.Matched);
        Assert.Equal(["Kafka"], part.Missing);
    }

    [Fact]
    public void WhatIsRecordedAsMatched_IsTheVerifiedSkill_AndWhatIsMissingIsTheRequirement()
    {
        var match = JobFitScoring.Score(Input(
            required: ["ASP.NET Core Web API", "Kafka", "SQL"],
            preferred: ["REST APIs"],
            skills: ["ASP.NET Core", "SQL Server", "REST API", "Rust"]));

        // Only verified skills are named as matched, in the user's own spelling: what is written from a match can
        // then name nothing else.
        Assert.Equal(["ASP.NET Core", "SQL Server", "REST API"], match.MatchedSkills);
        Assert.Equal(["Kafka"], match.MissingSkills);
        Assert.Equal(["ASP.NET Core Web API (your skill: ASP.NET Core)", "SQL (your skill: SQL Server)"], Part(match, JobFitComponents.RequiredSkills).Matched);
        Assert.Equal("Your verified skills cover 2 of 3 required skill(s); not covered: Kafka.", match.Reason);
    }

    [Theory]
    // The same name, in any case.
    [InlineData("c#", "C#", "C#")]
    // The skill is named in the requirement.
    [InlineData("ASP.NET Core Web API", "ASP.NET Core", "ASP.NET Core")]
    [InlineData("Cloud platforms (AWS, Azure or GCP)", "Azure", "Azure")]
    // The requirement is named in the skill.
    [InlineData("SQL", "SQL Server", "SQL Server")]
    // A plural "s" makes no difference, either way round.
    [InlineData("REST APIs", "REST API", "REST API")]
    [InlineData("Microservice", "Microservices", "Microservices")]
    // A word inside another word is not that word.
    [InlineData("JavaScript", "Java", null)]
    [InlineData("Java", "JavaScript", null)]
    [InlineData("Google Cloud", "Go", null)]
    [InlineData("C", "C#", null)]
    [InlineData("Kafka", "RabbitMQ", null)]
    // A skill of one or two letters is too easily a word of its own. It is found in its own case only, and not inside
    // a longer name: "C" does not cover a degree, "R" does not cover a department.
    [InlineData("CS degree", "C", null)]
    [InlineData("CSS", "CS", null)]
    [InlineData("R&D experience", "R", null)]
    [InlineData("Willing to go the extra mile", "Go", null)]
    [InlineData("Go-to-market experience", "Go", null)]
    [InlineData("C-level stakeholder management", "C", null)]
    [InlineData("Go or Rust", "Go", "Go")]
    [InlineData("Statistics with R", "R", "R")]
    // The same name is the same skill, however it is written.
    [InlineData("GO", "Go", "Go")]
    // A plural is a lower-case "s", and a short word has none: "iOS" is not several "iO".
    [InlineData("REST APIS", "REST API", null)]
    [InlineData("iOS", "iO", null)]
    public void ARequirementIsCovered_WhenAVerifiedSkillIsNamedInIt_OrNamesIt_AsAWholeWord(string requirement, string skill, string? covering)
    {
        Assert.Equal(covering, JobFitScoring.CoveringSkill(requirement, [skill]));
    }

    [Fact]
    public void OfSeveralSkillsNamedInARequirement_TheSameNameWins_ThenTheLongest()
    {
        Assert.Equal("Azure DevOps", JobFitScoring.CoveringSkill("Azure DevOps pipelines", ["Azure", "Azure DevOps", "DevOps"]));
        Assert.Equal("Azure", JobFitScoring.CoveringSkill("azure", ["Azure DevOps", "Azure"]));
        Assert.Null(JobFitScoring.CoveringSkill("  ", ["Azure"]));
    }

    [Fact]
    public void WithoutARequiredSkillInTheAnalysis_ThePartIsLeftOut_AndTheScoreSaysWhatItRestsOn()
    {
        var match = JobFitScoring.Score(Input(required: [], preferred: []));

        Assert.Null(Part(match, JobFitComponents.RequiredSkills).Points);
        Assert.Equal("The analysis lists no required skill.", Part(match, JobFitComponents.RequiredSkills).Detail);
        Assert.Null(Part(match, JobFitComponents.PreferredSkills).Points);
        // The other parts are all met, and the two that are left out neither raise nor lower the score.
        Assert.Equal(100, match.Score);
        Assert.Equal(45, match.Fit!.EvaluatedWeight);
        Assert.Contains(match.Fit.Warnings, warning => warning.StartsWith("The analysis lists no required skill"));
        Assert.Contains(match.Fit.Warnings, warning => warning == "Only 45 of 100 points could be evaluated, so the score rests on little.");
        Assert.Empty(match.MatchedSkills);
        Assert.Empty(match.MissingSkills);
        Assert.False(match.Fit.RestsOnRequiredSkills());
    }

    [Fact]
    public void WithoutAVerifiedSkill_TheRequirementsAreAllMissing_AndTheScoreSaysWhy()
    {
        var match = JobFitScoring.Score(Input(skills: []));

        Assert.Equal(0, Part(match, JobFitComponents.RequiredSkills).Points);
        Assert.Equal(["C#", "Azure"], match.MissingSkills);
        Assert.Contains(match.Fit!.Warnings, warning => warning.StartsWith("You have no verified skill"));
        Assert.True(match.Fit.RestsOnRequiredSkills());
    }

    [Fact]
    public void APartThatCannotBeEvaluated_NeitherRaisesNorLowersTheScore()
    {
        // Half of the required skills, and nothing else that can be evaluated.
        var bare = Input(title: "Platform Specialist", location: "", description: "We build payment services.", required: ["C#", "Kafka"], preferred: [], skills: ["C#"],
            saved: Saved(), postedDaysAgo: null);

        var match = JobFitScoring.Score(bare);

        // 23 of 45 points: a part earns whole points, and the score is what those points come to.
        Assert.Equal(23, Part(match, JobFitComponents.RequiredSkills).Points);
        Assert.Equal(51, match.Score);
        Assert.Equal(45, match.Fit!.EvaluatedWeight);
        Assert.Equal([JobFitComponents.RequiredSkills], match.Fit.Components.Where(part => part.Points is not null).Select(part => part.Key));
        // The same job with a date that is known and recent gains the points of that part, and only those.
        var dated = JobFitScoring.Score(bare with { Job = bare.Job with { PostedAt = Now.AddDays(-1) } });
        Assert.Equal(50, dated.Fit!.EvaluatedWeight);
        Assert.Equal((int)Math.Round(100.0 * (23 + 5) / 50, MidpointRounding.AwayFromZero), dated.Score);
    }

    [Fact]
    public void WhenNothingCanBeEvaluated_ThereIsNoScore_AndTheBreakdownSaysSo()
    {
        var match = JobFitScoring.Score(Input(title: "Platform Specialist", location: "", description: "We build payment services.", required: [], preferred: [], saved: Saved(), postedDaysAgo: null));

        Assert.Equal(0, match.Score);
        Assert.Equal(0, match.Fit!.EvaluatedWeight);
        Assert.All(match.Fit.Components, part => Assert.Null(part.Points));
        Assert.Contains("Nothing could be evaluated, so there is no score.", match.Fit.Warnings);
    }

    [Theory]
    [InlineData("Senior .NET Developer", 15, "The title matches \".NET Developer\".")]
    [InlineData("C# Engineer", 15, "The title matches \"C# Developer\".")]
    [InlineData("Senior Software Engineer", 0, "The title matches none of your roles.")]
    [InlineData("Marketing Manager", 0, "The title matches none of your roles.")]
    public void TheTitle_IsComparedWithTheRolesAndTheirAliases(string title, int points, string detail)
    {
        var saved = Saved(countries: ["Germany"]) with { RoleFamilies = [new RoleFamily { Name = ".NET Developer", Aliases = ["C# Developer"] }] };

        var part = Part(JobFitScoring.Score(Input(title: title, saved: saved)), JobFitComponents.Role);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    [Fact]
    public void ATitleThatIsCloseToARole_EarnsHalfOfThePart()
    {
        var part = Part(JobFitScoring.Score(Input(title: "Backend Engineer", saved: Saved(roles: ["Backend Platform Engineer"], countries: ["Germany"]))), JobFitComponents.Role);

        Assert.Equal(8, part.Points);
        Assert.Equal("The title is close to \"Backend Platform Engineer\".", part.Detail);
    }

    [Fact]
    public void WithoutARole_TheTitleIsComparedWithTheCurrentRoleOfTheProfile_AndWithoutThatThePartIsLeftOut()
    {
        var none = Part(JobFitScoring.Score(Input(saved: Saved(countries: ["Germany"]))), JobFitComponents.Role);
        var fromProfile = Part(JobFitScoring.Score(Input(saved: Saved(countries: ["Germany"]), currentRole: ".NET Developer")), JobFitComponents.Role);

        Assert.Null(none.Points);
        Assert.Equal("You have saved no role to compare the title with.", none.Detail);
        Assert.Equal(15, fromProfile.Points);
        Assert.Equal("The title matches \".NET Developer\", the current role of your profile.", fromProfile.Detail);
    }

    // Review 3, finding 5. The current role used to count beside the roles the user saved, so someone who is moving
    // away from support work was given full points for every support role.
    [Fact]
    public void TheCurrentRole_StandsInOnlyWhileTheUserHasSavedNoRoleOfTheirOwn()
    {
        var startingValues = new JobDiscoveryDefaults { RoleFamilies = [new RoleFamily { Name = ".NET Developer" }] };

        var own = Part(JobFitScoring.Score(Input(title: "Support Engineer", saved: Saved(roles: [".NET Developer"], countries: ["Germany"]), currentRole: "Support Engineer")), JobFitComponents.Role);
        var beside = Part(JobFitScoring.Score(Input(title: "Support Engineer", saved: Saved(countries: ["Germany"]), defaults: startingValues, currentRole: "Support Engineer")), JobFitComponents.Role);
        var startingValue = Part(JobFitScoring.Score(Input(saved: Saved(countries: ["Germany"]), defaults: startingValues, currentRole: "Support Engineer")), JobFitComponents.Role);

        Assert.Equal(0, own.Points);
        Assert.Equal("The title matches none of your roles.", own.Detail);
        Assert.Equal(15, beside.Points);
        Assert.Equal("The title matches \"Support Engineer\", the current role of your profile.", beside.Detail);
        Assert.Equal("The title matches \".NET Developer\".", startingValue.Detail);
    }

    [Fact]
    public void RolesAndCountriesThatAreStartingValues_AreUsed_AndTheScoreSaysThatTheyAreNotTheUsersOwn()
    {
        var defaults = new JobDiscoveryDefaults { RoleFamilies = [new RoleFamily { Name = ".NET Developer" }], Countries = ["Germany"] };

        var match = JobFitScoring.Score(Input(saved: Saved(), defaults: defaults));

        Assert.Equal(15, Part(match, JobFitComponents.Role).Points);
        Assert.Equal(8, Part(match, JobFitComponents.Location).Points);
        Assert.Contains(match.Fit!.Warnings, warning => warning.StartsWith("You have saved no role of your own."));
        Assert.Contains(match.Fit.Warnings, warning => warning.StartsWith("You have chosen no target country of your own."));
    }

    [Theory]
    // A priority country, a target country, another country.
    [InlineData("Berlin, Germany", 10, "The role is in Berlin, Germany. Germany has priority among the places you look in.")]
    [InlineData("Paris, France", 8, "The role is in Paris, France. France is one of the places you look in.")]
    [InlineData("Toronto, Canada", 0, "The role is somewhere else: Toronto, Canada. That is none of the places you look in.")]
    // A remote role that names no place is in scope, and where it can be done from is still not known.
    [InlineData("Remote", 4, "The role is remote, and the posting does not say from where. You count such roles; where the work can be done from is still not known.")]
    public void ThePlace_IsComparedWithTheTargetCountries_AndThePartSaysWhy(string location, int points, string detail)
    {
        var saved = Saved(roles: [".NET Developer"], countries: ["Germany", "France"], priority: ["Germany"], modes: ["Hybrid"]);

        var part = Part(JobFitScoring.Score(Input(location: location, description: "We build payment services.", saved: saved)), JobFitComponents.Location);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    // Review 3. A country the user set on the job's page used to raise the score and then counted for nothing.
    [Theory]
    [InlineData("", "DE", 10, "The posting names no country. The country set for this job is Germany, which has priority among the places you look in.")]
    [InlineData("Remote", "IE", 8, "The posting names no country. The country set for this job is Ireland, which is one of the places you look in.")]
    [InlineData("", "CA", 0, "The posting names no country. The country set for this job is Canada, which is none of the places you look in.")]
    // What the posting says comes first.
    [InlineData("Dublin, Ireland", "DE", 8, "The role is in Dublin, Ireland. Ireland is one of the places you look in.")]
    [InlineData("Remote - Europe", "CA", 7, "The role is remote, within Europe, with no country named. A wider area counts for less than a country you look in.")]
    public void WhereThePostingNamesNoCountry_TheCountrySetForTheJobCounts_AndThePartSaysWhereItIsFrom(string location, string countryOfTheJob, int points, string detail)
    {
        var saved = Saved(roles: [".NET Developer"], countries: ["Germany", "Ireland"], priority: ["Germany"]);

        var part = Part(JobFitScoring.Score(Input(location: location, description: "We build payment services.", saved: saved, countryOfTheJob: countryOfTheJob)), JobFitComponents.Location);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    // Replaces Domain.Tests PreferredCountryBoostTests. A job in a country the user prefers used to get five points on
    // top of the score a model gave. The place is a part of the score now, and as before the country is known by its
    // name, another name of it or its code, and a job somewhere else gains nothing.
    [Theory]
    [InlineData("United Kingdom", "London, United Kingdom", 8)]
    [InlineData("UK", "Manchester, England", 8)]
    [InlineData("Deutschland", "Munich, Germany", 8)]
    [InlineData("DE", "Berlin, Germany", 8)]
    [InlineData("Germany", "Austin, TX, United States", 0)]
    public void ATargetCountry_IsKnownByAnyOfItsNames_AndAJobElsewhereGainsNothing(string target, string location, int points)
    {
        var saved = Saved(roles: [".NET Developer"], countries: [target]);

        Assert.Equal(points, Part(JobFitScoring.Score(Input(location: location, description: "We build payment services.", saved: saved)), JobFitComponents.Location).Points);
    }

    [Theory]
    // A wider area that a target country lies in.
    [InlineData("Remote - Europe", 7, "The role is remote, within Europe, with no country named. A wider area counts for less than a country you look in.")]
    [InlineData("EMEA", 7, "The role is in EMEA, with no country named. A wider area counts for less than a country you look in.")]
    // Anywhere, and a place the user listed by name.
    [InlineData("Remote (Worldwide)", 6, "The role can be done from anywhere. That counts for less than a country you look in.")]
    [InlineData("Tokyo", 6, "The posting names a place you listed (Tokyo). That counts for less than a country you look in.")]
    public void AWiderArea_Anywhere_AndAPlaceTheUserListed_EarnLessThanATargetCountry(string location, int points, string detail)
    {
        var saved = Saved(roles: [".NET Developer"], countries: ["Germany"]) with { LocationKeywords = ["Tokyo"] };

        var part = Part(JobFitScoring.Score(Input(location: location, description: "We build payment services.", saved: saved)), JobFitComponents.Location);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    [Theory]
    // A wider area as a target: a country in it, and an area that overlaps it.
    [InlineData("Europe", "Munich, Germany", 8, "The role is in Germany, which is in Europe. Europe is one of the places you look in.")]
    [InlineData("Europe", "Remote - EMEA", 7, "The role is remote, within EMEA. A wider area counts for less than a country you look in.")]
    // A country the list of countries does not know is looked for by its name.
    [InlineData("Wakanda", "Birnin Zana, Wakanda", 8, "The posting names Wakanda. Wakanda is one of the places you look in.")]
    public void ATargetThatIsAnAreaOrAnUnknownName_IsSaidInFullSentencesToo(string target, string location, int points, string detail)
    {
        var part = Part(JobFitScoring.Score(Input(location: location, description: "We build payment services.", saved: Saved(roles: [".NET Developer"], countries: [target]))), JobFitComponents.Location);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    [Theory]
    [InlineData(1, 3, 33)]
    [InlineData(2, 3, 67)]
    [InlineData(5, 7, 71)]
    [InlineData(5, 8, 62)]
    public void TheScore_IsRoundedToTheNearestWholeNumber(int covered, int of, int score)
    {
        // Nothing but the required skills can be evaluated, so the score is their share: 15, 30, 32 and 28 of 45 points.
        var required = Enumerable.Range(1, of).Select(number => $"Skill{number}").ToArray();

        var match = JobFitScoring.Score(Input(title: "Platform Specialist", location: "", description: "We build payment services.", required: required, preferred: [],
            skills: required.Take(covered).ToArray(), saved: Saved(), postedDaysAgo: null));

        Assert.Equal(45, match.Fit!.EvaluatedWeight);
        Assert.Equal(score, match.Score);
    }

    [Fact]
    public void ARemoteRoleThatNamesNoPlace_EarnsNothing_WhenTheUserLeavesSuchRolesOut_AndThePartSaysWhy()
    {
        var saved = Saved(roles: [".NET Developer"], countries: ["Germany"], remoteWithoutArea: false);

        var part = Part(JobFitScoring.Score(Input(location: "Remote", description: "We build payment services.", saved: saved)), JobFitComponents.Location);

        Assert.Equal(0, part.Points);
        Assert.Equal("The role is remote, and the posting does not say from where. You leave such roles out.", part.Detail);
    }

    // Review 3, finding 6. The warning said the place had been compared with the starting values where there was no
    // place to compare.
    [Fact]
    public void ThatTheCountriesAreStartingValues_IsSaidOnlyWhereThePlaceWasCompared()
    {
        var defaults = new JobDiscoveryDefaults { RoleFamilies = [new RoleFamily { Name = ".NET Developer" }], Countries = ["Germany"] };

        var noPlace = JobFitScoring.Score(Input(location: "", description: "We build payment services.", saved: Saved(), defaults: defaults));
        var elsewhere = JobFitScoring.Score(Input(location: "Toronto, Canada", description: "We build payment services.", saved: Saved(), defaults: defaults));

        Assert.Null(Part(noPlace, JobFitComponents.Location).Points);
        Assert.DoesNotContain(noPlace.Fit!.Warnings, warning => warning.StartsWith("You have chosen no target country of your own."));
        Assert.Equal(0, Part(elsewhere, JobFitComponents.Location).Points);
        Assert.Contains(elsewhere.Fit!.Warnings, warning => warning.StartsWith("You have chosen no target country of your own."));
    }

    [Fact]
    public void ThePlaceIsLeftOut_WhenThePostingNamesNone_OrWhenNoTargetCountryIsSet()
    {
        var noPlace = Part(JobFitScoring.Score(Input(location: "", description: "We build payment services.")), JobFitComponents.Location);
        var noTargets = Part(JobFitScoring.Score(Input(saved: Saved(roles: [".NET Developer"]))), JobFitComponents.Location);

        Assert.Null(noPlace.Points);
        Assert.Equal("The posting does not say where the role is.", noPlace.Detail);
        Assert.Null(noTargets.Points);
        Assert.Equal("You have chosen no target country to compare the place with.", noTargets.Detail);
    }

    [Theory]
    [InlineData("Hybrid working from our Berlin office.", new[] { "Hybrid" }, 5)]
    [InlineData("This is an on-site role.", new[] { "Onsite" }, 5)]
    [InlineData("Fully remote within Germany.", new[] { "Hybrid", "Onsite" }, 0)]
    [InlineData("Hybrid or remote, as you prefer.", new[] { "Remote" }, 5)]
    public void TheWorkMode_CountsWhenThePostingMentionsOneTheUserAccepts(string description, string[] accepted, int points)
    {
        var saved = Saved(roles: [".NET Developer"], countries: ["Germany"], modes: accepted);

        Assert.Equal(points, Part(JobFitScoring.Score(Input(description: description, saved: saved)), JobFitComponents.WorkMode).Points);
    }

    [Fact]
    public void TheWorkModeIsLeftOut_WhenThePostingMentionsNone_OrWhenTheUserHasChosenNone()
    {
        var notMentioned = Part(JobFitScoring.Score(Input(description: "We build payment services.")), JobFitComponents.WorkMode);
        var noPreference = Part(JobFitScoring.Score(Input(saved: Saved(roles: [".NET Developer"], countries: ["Germany"]))), JobFitComponents.WorkMode);

        Assert.Null(notMentioned.Points);
        Assert.Equal("The posting mentions no work mode.", notMentioned.Detail);
        Assert.Null(noPreference.Points);
    }

    [Theory]
    [InlineData("Visa sponsorship is available.", 10, "The posting says visa sponsorship is available.")]
    [InlineData("Sponsorship may be considered for the right candidate.", 5, "The posting says visa sponsorship is possible or considered.")]
    [InlineData("We do not provide visa sponsorship.", 0, "The posting says visa sponsorship is not available.")]
    public void WhatThePostingSaysAboutSponsorship_Counts(string description, int points, string detail)
    {
        var part = Part(JobFitScoring.Score(Input(description: description)), JobFitComponents.Sponsorship);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    [Theory]
    [InlineData("We build payment services.")]
    [InlineData("You must have the right to work in Germany.")]
    public void APostingThatDoesNotSayWhetherSponsorshipIsOffered_IsNotCountedAgainstTheJob(string description)
    {
        var part = Part(JobFitScoring.Score(Input(description: description)), JobFitComponents.Sponsorship);

        Assert.Null(part.Points);
        Assert.Equal("The posting does not say whether visa sponsorship is offered.", part.Detail);
    }

    [Fact]
    public void WithTheSponsorshipSettingOff_SponsorshipIsLeftOut_EvenWhenThePostingRefusesIt()
    {
        var part = Part(JobFitScoring.Score(Input(description: "We do not provide visa sponsorship.", mode: SponsorshipFilterMode.OFF)), JobFitComponents.Sponsorship);

        Assert.Null(part.Points);
    }

    [Fact]
    public void TheUsersOwnSponsorshipStatus_IsWhatCounts()
    {
        var input = Input(description: "We do not provide visa sponsorship.");
        var corrected = SponsorshipClassifier.For(input.Job, Now).CorrectedTo(SponsorshipStatus.EXPLICITLY_AVAILABLE, Guid.NewGuid(), "The recruiter confirmed it.", Now);

        var part = Part(JobFitScoring.Score(input with { Job = input.Job with { Sponsorship = corrected } }), JobFitComponents.Sponsorship);

        Assert.Equal(10, part.Points);
        Assert.Equal("By your own status, visa sponsorship is available.", part.Detail);
    }

    [Theory]
    [InlineData(0, 5, "Posted today.")]
    [InlineData(1, 5, "Posted yesterday.")]
    [InlineData(7, 5, "Posted 7 days ago.")]
    [InlineData(8, 4, "Posted 8 days ago.")]
    [InlineData(14, 4, "Posted 14 days ago.")]
    [InlineData(15, 3, "Posted 15 days ago.")]
    [InlineData(30, 3, "Posted 30 days ago.")]
    [InlineData(31, 1, "Posted 31 days ago.")]
    [InlineData(60, 1, "Posted 60 days ago.")]
    [InlineData(61, 0, "Posted 61 days ago.")]
    public void ARecentPosting_EarnsMoreThanAnOldOne(int daysAgo, int points, string detail)
    {
        var part = Part(JobFitScoring.Score(Input(postedDaysAgo: daysAgo)), JobFitComponents.Freshness);

        Assert.Equal(points, part.Points);
        Assert.Equal(detail, part.Detail);
    }

    [Fact]
    public void WithoutADate_FreshnessIsLeftOut_AndADateInTheFutureCountsAsToday()
    {
        Assert.Null(Part(JobFitScoring.Score(Input(postedDaysAgo: null)), JobFitComponents.Freshness).Points);
        Assert.Equal("Posted today.", Part(JobFitScoring.Score(Input(postedDaysAgo: -3)), JobFitComponents.Freshness).Detail);
    }

    [Fact]
    public void TheScore_IsTheShareOfTheEvaluatedPointsThatWereEarned()
    {
        // Required 1 of 2 (23 of 45), preferred none listed (left out), role full (15), another country (0 of 10),
        // work mode not mentioned (left out), sponsorship possible (5 of 10), posted 20 days ago (3 of 5).
        var match = JobFitScoring.Score(Input(
            location: "Toronto, Canada",
            description: "We build payment services. Sponsorship may be considered for the right candidate.",
            required: ["C#", "Kafka"], preferred: [], skills: ["C#"], postedDaysAgo: 20));

        Assert.Equal(85, match.Fit!.EvaluatedWeight);
        Assert.Equal((int)Math.Round(100.0 * (23 + 15 + 0 + 5 + 3) / 85, MidpointRounding.AwayFromZero), match.Score);
        Assert.Equal(54, match.Score);
    }
}
