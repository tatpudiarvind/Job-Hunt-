using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// What a fit score is worked out from: the job with its analysis, the names of the verified skills, the search
/// preferences as they apply, and the time. The date of the posting is the job's, where its source gave one.
/// </summary>
public sealed record JobFitInput(
    Job Job,
    JobAnalysis Analysis,
    IReadOnlyList<string> VerifiedSkills,
    EffectiveJobSearchPreferences Preferences,
    SponsorshipFilterMode SponsorshipMode,
    string? CurrentRole,
    DateTimeOffset Now);

/// <summary>
/// Works out how well a job fits, by fixed rules, from what is stored: the requirements the analysis names, the
/// verified skills, the search preferences, what the posting says about sponsorship and where the role is.
/// <para>
/// The score is not asked of a model. The same job with the same facts and the same preferences gets the same score,
/// and every point of it can be shown: each part has a weight, the points it earned and the words they rest on. A
/// part that cannot be evaluated (the posting names no place, the analysis lists no preferred skill) is listed as
/// such and left out of the total, so that missing information neither raises nor lowers a score.
/// </para>
/// <para>
/// A requirement counts as covered when one of the verified skills is named in it, or names it, as a whole word or
/// phrase ("ASP.NET Core Web API" by "ASP.NET Core", "SQL" by "SQL Server", "REST APIs" by "REST API"; "Java" is not
/// in "JavaScript", and a skill of one or two letters is found in its own case only). What is recorded as matched is
/// the verified skill, never the words of the posting, so nothing that is written from a match can name a skill the
/// user has not verified.
/// </para>
/// </summary>
public static class JobFitScoring
{
    /// <summary>Raised whenever a weight or a rule changes, so that a score says which rules it was worked out by.</summary>
    public const int RulesVersion = 1;

    public const int RequiredSkillsWeight = 45;
    public const int PreferredSkillsWeight = 10;
    public const int RoleWeight = 15;
    public const int LocationWeight = 10;
    public const int WorkModeWeight = 5;
    public const int SponsorshipWeight = 10;
    public const int FreshnessWeight = 5;

    /// <summary>Below this many of the 100 points evaluated, the score says that it rests on little.</summary>
    public const int ThinEvidenceWeight = 50;

    /// <summary>
    /// The score from which a job is marked as qualified: the user's own, or the one of the configuration while the
    /// user has saved none. Always from 0 to 100, whatever the configuration holds.
    /// </summary>
    public static int QualifyingScore(int? saved, int configured) => Math.Clamp(saved ?? configured, 0, 100);

    // How postings write each work mode.
    private static readonly (string Mode, string[] Words)[] WorkModeWords =
    [
        ("Remote", ["remote"]),
        ("Hybrid", ["hybrid"]),
        ("Onsite", ["onsite", "on-site", "on site", "in-office", "in office"])
    ];

    public static JobMatch Score(JobFitInput input)
    {
        var skills = input.VerifiedSkills.Where(skill => !string.IsNullOrWhiteSpace(skill)).Select(skill => skill.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var required = Requirements(input.Analysis.RequiredSkills);
        var preferred = Requirements(input.Analysis.NiceToHaveSkills).Where(skill => !required.Contains(skill, StringComparer.OrdinalIgnoreCase)).ToList();
        var warnings = new List<string>();

        var requiredPart = Skills(JobFitComponents.RequiredSkills, "Required skills", RequiredSkillsWeight, required, skills, "The analysis lists no required skill.", out var requiredCovered);
        var preferredPart = Skills(JobFitComponents.PreferredSkills, "Preferred skills", PreferredSkillsWeight, preferred, skills, "The analysis lists no preferred skill.", out var preferredCovered);
        var components = new List<JobFitComponent>
        {
            requiredPart,
            preferredPart,
            Role(input),
            Location(input),
            WorkMode(input),
            Sponsorship(input),
            Freshness(input)
        };

        var evaluated = components.Where(part => part.Points is not null).Sum(part => part.Weight);
        var earned = components.Sum(part => part.Points ?? 0);
        var score = evaluated == 0 ? 0 : (int)Math.Round(100.0 * earned / evaluated, MidpointRounding.AwayFromZero);

        if (required.Count == 0)
            warnings.Add("The analysis lists no required skill, so the score rests on the other parts only and the job is not marked as qualified by it.");
        else if (skills.Count == 0)
            warnings.Add("You have no verified skill, so no requirement could be covered. Verify your skills on the Profile page and analyse the job again.");
        if (evaluated is > 0 and < ThinEvidenceWeight)
            warnings.Add($"Only {evaluated} of 100 points could be evaluated, so the score rests on little.");
        if (evaluated == 0)
            warnings.Add("Nothing could be evaluated, so there is no score.");
        if (input.Preferences.RolesAreDefaults)
            warnings.Add("You have saved no role of your own. The title was compared with the starting values from the configuration.");
        // Said only where the place was compared with something.
        if (input.Preferences.CountriesAreDefaults && components.Any(part => part.Key == JobFitComponents.Location && part.Points is not null))
            warnings.Add("You have chosen no target country of your own. The place was compared with the starting values from the configuration.");

        var matched = requiredCovered.Concat(preferredCovered).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var reason = required.Count == 0
            ? "The analysis lists no required skills, so there is nothing to compare your verified skills with."
            : requiredPart.Missing.Count == 0
                ? $"Your verified skills cover all {required.Count} required skill(s)."
                : $"Your verified skills cover {required.Count - requiredPart.Missing.Count} of {required.Count} required skill(s); not covered: {string.Join(", ", requiredPart.Missing)}.";
        return new JobMatch(score, matched, requiredPart.Missing, reason, input.Now, new JobFitBreakdown(RulesVersion, components, evaluated, warnings));
    }

    /// <summary>
    /// The verified skill that covers a requirement, or null: the one of the same name, else the longest one named in
    /// the requirement, else the first one that names the requirement. A plural "s" makes no difference.
    /// </summary>
    public static string? CoveringSkill(string requirement, IReadOnlyList<string> verifiedSkills)
    {
        if (string.IsNullOrWhiteSpace(requirement)) return null;
        var wanted = requirement.Trim();
        var same = verifiedSkills.FirstOrDefault(skill => skill.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        if (same is not null) return same;
        var named = verifiedSkills.Where(skill => Names(wanted, skill)).OrderByDescending(skill => skill.Length).FirstOrDefault();
        return named ?? verifiedSkills.FirstOrDefault(skill => Names(skill, wanted));
    }

    private static bool Names(string text, string phrase) => RoleMatcher.ContainsPhraseOrItsPlural(text, phrase);

    private static List<string> Requirements(IReadOnlyList<string>? values) =>
        (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static JobFitComponent Skills(string key, string label, int weight, List<string> wanted, List<string> skills, string whenNone, out List<string> covering)
    {
        covering = [];
        if (wanted.Count == 0) return new JobFitComponent(key, label, weight, null, whenNone, [], []);
        var matched = new List<string>();
        var missing = new List<string>();
        foreach (var requirement in wanted)
        {
            if (CoveringSkill(requirement, skills) is { } skill)
            {
                // The requirement in the posting's words, with the verified skill it rests on where the two differ.
                matched.Add(skill.Equals(requirement, StringComparison.OrdinalIgnoreCase) ? requirement : $"{requirement} (your skill: {skill})");
                if (!covering.Contains(skill, StringComparer.OrdinalIgnoreCase)) covering.Add(skill);
            }
            else
            {
                missing.Add(requirement);
            }
        }

        var points = (int)Math.Round(weight * (double)matched.Count / wanted.Count, MidpointRounding.AwayFromZero);
        return new JobFitComponent(key, label, weight, points, $"{matched.Count} of {wanted.Count} are covered by your verified skills.", matched, missing);
    }

    private static JobFitComponent Role(JobFitInput input)
    {
        const string label = "Role";
        var families = input.Preferences.RoleFamilies;
        // The roles the user saved are the roles the user looks for. The current role of the profile stands in only
        // as long as none is saved, beside the starting values where there are any.
        var ownRoles = families.Count > 0 && !input.Preferences.RolesAreDefaults;
        var roles = new RoleSet([.. families.SelectMany(family => family.Terms()), ownRoles ? null : input.CurrentRole]);
        if (roles.Count == 0) return new JobFitComponent(JobFitComponents.Role, label, RoleWeight, null, "You have saved no role to compare the title with.", [], []);
        var closest = roles.Best(input.Job.Title);
        if (closest.Points == 0) return new JobFitComponent(JobFitComponents.Role, label, RoleWeight, 0, "The title matches none of your roles.", [], []);
        var whose = families.Any(family => family.Terms().Contains(closest.Term!, StringComparer.OrdinalIgnoreCase)) ? "" : ", the current role of your profile";
        return closest.Full
            ? new JobFitComponent(JobFitComponents.Role, label, RoleWeight, RoleWeight, $"The title matches \"{closest.Term}\"{whose}.", [closest.Term!], [])
            : new JobFitComponent(JobFitComponents.Role, label, RoleWeight, (RoleWeight + 1) / 2, $"The title is close to \"{closest.Term}\"{whose}.", [closest.Term!], []);
    }

    private static JobFitComponent Location(JobFitInput input)
    {
        const string label = "Location";
        var preferences = input.Preferences;
        JobFitComponent Part(int? points, string detail) => new(JobFitComponents.Location, label, LocationWeight, points, detail, [], []);
        if (preferences.Countries.Count == 0) return Part(null, "You have chosen no target country to compare the place with.");

        var where = LocationNormalizer.Locate(input.Job.Location, input.Job.Description);
        var scope = LocationNormalizer.Match(where, preferences.Countries, preferences.IncludeRemoteWithoutArea, preferences.LocationKeywords);
        string? Priority(NormalizedLocation place) =>
            preferences.PriorityCountries.FirstOrDefault(name => LocationNormalizer.Match(place, [name], includeRemoteWithoutArea: false).Kind == LocationMatchKind.Country)?.Trim();

        // The posting names no country. Where one is set for the job (the user can set it on the job's page), that is
        // the country there is, and the part says that it does not come from the posting.
        if (scope.Kind is LocationMatchKind.NoPlace or LocationMatchKind.RemoteAreaNotStated && CountryCatalogue.ByCode(input.Job.CountryCode ?? "") is { } country)
        {
            var set = LocationNormalizer.Locate(country.Name, null);
            var from = $"The posting names no country. The country set for this job is {country.Name}";
            if (LocationNormalizer.Match(set, preferences.Countries, includeRemoteWithoutArea: false).Kind != LocationMatchKind.Country)
                return Part(0, $"{from}, which is none of the places you look in.");
            return Priority(set) is null
                ? Part(8, $"{from}, which is one of the places you look in.")
                : Part(LocationWeight, $"{from}, which has priority among the places you look in.");
        }

        switch (scope.Kind)
        {
            case LocationMatchKind.NoPlace:
                return Part(null, "The posting does not say where the role is.");
            case LocationMatchKind.Country:
                return Priority(where) is { } priority
                    ? Part(LocationWeight, $"{scope.Sentence} {priority} has priority among the places you look in.")
                    : Part(8, $"{scope.Sentence} {scope.Target!.Trim()} is one of the places you look in.");
            case LocationMatchKind.Area:
                return Part(7, $"{scope.Sentence} A wider area counts for less than a country you look in.");
            case LocationMatchKind.Worldwide or LocationMatchKind.Keyword:
                return Part(6, $"{scope.Sentence} That counts for less than a country you look in.");
            case LocationMatchKind.RemoteAreaNotStated:
                // In scope when the user counts such roles; where the work can be done from is still not known.
                return scope.InScope
                    ? Part(4, $"{scope.Sentence} You count such roles; where the work can be done from is still not known.")
                    : Part(0, $"{scope.Sentence} You leave such roles out.");
            default:
                return Part(0, $"{scope.Sentence} That is none of the places you look in.");
        }
    }

    private static JobFitComponent WorkMode(JobFitInput input)
    {
        const string label = "Work mode";
        JobFitComponent Part(int? points, string detail, IReadOnlyList<string>? matched = null) => new(JobFitComponents.WorkMode, label, WorkModeWeight, points, detail, matched ?? [], []);
        var accepted = input.Preferences.WorkModes;
        if (accepted.Count == 0) return Part(null, "You have chosen no work mode to compare with.");
        var text = $"{input.Job.Title}\n{input.Job.Location}\n{input.Job.Description}";
        var mentioned = WorkModeWords.Where(mode => mode.Words.Any(word => RoleMatcher.ContainsPhrase(text, word))).Select(mode => mode.Mode).ToList();
        if (mentioned.Count == 0) return Part(null, "The posting mentions no work mode.");
        var shared = mentioned.Where(mode => accepted.Contains(mode, StringComparer.OrdinalIgnoreCase)).ToList();
        // The words are found, not understood: "no remote work" mentions "remote" too. The posting is the place to check.
        return shared.Count > 0
            ? Part(WorkModeWeight, $"The posting mentions a work mode you accept ({string.Join(", ", shared)}).", shared)
            : Part(0, $"The posting mentions {string.Join(", ", mentioned)}; you accept {string.Join(", ", accepted)}.");
    }

    private static JobFitComponent Sponsorship(JobFitInput input)
    {
        const string label = "Visa sponsorship";
        JobFitComponent Part(int? points, string detail) => new(JobFitComponents.Sponsorship, label, SponsorshipWeight, points, detail, [], []);
        if (input.SponsorshipMode == SponsorshipFilterMode.OFF) return Part(null, "Your sponsorship setting is off, so what the posting says about sponsorship does not count.");
        var evidence = SponsorshipClassifier.For(input.Job, input.Now);
        var whose = evidence.Correction is null ? "The posting says" : "By your own status,";
        return evidence.Status switch
        {
            SponsorshipStatus.EXPLICITLY_AVAILABLE => Part(SponsorshipWeight, $"{whose} visa sponsorship is available."),
            SponsorshipStatus.POSSIBLE_OR_CONSIDERED => Part(SponsorshipWeight / 2, $"{whose} visa sponsorship is possible or considered."),
            SponsorshipStatus.EXPLICITLY_NOT_AVAILABLE or SponsorshipStatus.EXCLUDED => Part(0, $"{whose} visa sponsorship is not available."),
            // Silence is not a refusal, and not an offer.
            _ => Part(null, "The posting does not say whether visa sponsorship is offered.")
        };
    }

    private static JobFitComponent Freshness(JobFitInput input)
    {
        const string label = "Freshness";
        JobFitComponent Part(int? points, string detail) => new(JobFitComponents.Freshness, label, FreshnessWeight, points, detail, [], []);
        // The date the source of the posting gave. A job that was added by hand has none.
        if (input.Job.PostedAt is not { } posted) return Part(null, "The date of the posting is not known.");
        var days = Math.Max(0, (int)Math.Floor((input.Now - posted).TotalDays));
        var points = days switch { <= 7 => FreshnessWeight, <= 14 => 4, <= 30 => 3, <= 60 => 1, _ => 0 };
        return Part(points, days == 0 ? "Posted today." : days == 1 ? "Posted yesterday." : $"Posted {days} days ago.");
    }
}
