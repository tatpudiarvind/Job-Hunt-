using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>What an update of the preferences came to: the saved preferences, or the reasons why nothing was saved.</summary>
public sealed record JobSearchPreferencesUpdateResult(JobSearchPreferencesResponse? Preferences, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool Saved => Preferences is not null;
}

/// <summary>
/// Reads and changes the job search preferences. It says what the user saved, what the starting values of the
/// configuration are, and which of the two a search uses, so that no page has to work that out for itself.
/// </summary>
public sealed class JobSearchPreferencesService(
    IJobSearchPreferencesProvider provider,
    AuditService audit,
    JobDiscoveryDefaults? defaults = null,
    IRuntimeSettingsProvider? settings = null,
    IEnumerable<IJobDiscoverySource>? sources = null)
{
    private readonly JobDiscoveryDefaults starting = (defaults ?? JobDiscoveryDefaults.None).Normalized();

    // The job sources there are, by name, in the order they are asked. A source can be switched off, not added, here.
    private readonly IReadOnlyList<string> sourceNames = (sources ?? []).Select(source => source.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public async Task<JobSearchPreferencesResponse> GetAsync(CancellationToken cancellationToken) =>
        Describe(await provider.GetAsync(cancellationToken), await StartingFitScoreAsync(cancellationToken));

    /// <summary>The fit score from which a job is marked as qualified while the user has saved none: the one of the configuration.</summary>
    private async Task<int> StartingFitScoreAsync(CancellationToken cancellationToken) =>
        JobFitScoring.QualifyingScore(null, settings is null ? new RuntimeSettings().QualificationThreshold : (await settings.GetAsync(cancellationToken)).QualificationThreshold);

    /// <summary>What a search uses now: the saved value of each setting, or the starting value while none is saved.</summary>
    public async Task<EffectiveJobSearchPreferences> GetEffectiveAsync(CancellationToken cancellationToken) =>
        EffectiveJobSearchPreferences.From(await provider.GetAsync(cancellationToken), starting);

    /// <summary>
    /// Saves the preferences when every value is acceptable; otherwise saves nothing and says what is wrong.
    /// The settings that earlier versions knew are replaced by what the request holds, as they always were. A setting
    /// that was added later is kept when the request leaves it out, so that a client that does not know it cannot reset it.
    /// </summary>
    public async Task<JobSearchPreferencesUpdateResult> UpdateAsync(Guid userId, UpdateJobSearchPreferencesRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var current = await provider.GetAsync(cancellationToken);

        var countries = CleanList(request.PreferredCountries);
        if (countries.Count > JobSearchPreferences.MaxCountries) errors["preferredCountries"] = [$"Choose at most {JobSearchPreferences.MaxCountries} countries."];
        else if (countries.FirstOrDefault(country => country.Length > JobSearchPreferences.MaxCountryLength) is { } longName)
            errors["preferredCountries"] = [$"A country name has at most {JobSearchPreferences.MaxCountryLength} characters: '{Shorten(longName)}'."];

        var linkedInUrl = CleanOptional(request.LinkedInProfileUrl);
        if (linkedInUrl is not null)
        {
            if (!Uri.TryCreate(linkedInUrl, UriKind.Absolute, out var linkedInUri)) errors["linkedInProfileUrl"] = ["LinkedIn profile URL must be an absolute URL."];
            else if (!(linkedInUri.Host.Contains("linkedin.com", StringComparison.OrdinalIgnoreCase) || linkedInUri.Host.Contains("lnkd.in", StringComparison.OrdinalIgnoreCase))) errors["linkedInProfileUrl"] = ["LinkedIn profile URL must point to LinkedIn."];
        }

        var families = ReadRoleFamilies(request, current, errors);
        var (modes, earlierMode) = ReadWorkModes(request, current, errors);

        // Left out, the saved setting stays.
        SponsorshipFilterMode? sponsorshipMode = null;
        if (!string.IsNullOrWhiteSpace(request.SponsorshipMode))
        {
            var name = request.SponsorshipMode.Trim();
            if (Enum.GetNames<SponsorshipFilterMode>().Contains(name, StringComparer.OrdinalIgnoreCase) && Enum.TryParse<SponsorshipFilterMode>(name, true, out var parsed)) sponsorshipMode = parsed;
            else errors["sponsorshipMode"] = ["Sponsorship setting must be STRICT, RELAXED or OFF."];
        }

        if (request.MinimumSkillCoveragePercent is < 0 or > 100) errors["minimumSkillCoveragePercent"] = ["The minimum skill match is a whole number from 0 to 100."];
        else if (request.MinimumSkillCoveragePercent is not null && request.ResetMinimumSkillCoveragePercent == true)
            errors["minimumSkillCoveragePercent"] = ["Give a minimum skill match or go back to the starting value, not both."];

        if (request.MinimumFitScore is < 0 or > 100) errors["minimumFitScore"] = ["The minimum fit score is a whole number from 0 to 100."];
        else if (request.MinimumFitScore is not null && request.ResetMinimumFitScore == true)
            errors["minimumFitScore"] = ["Give a minimum fit score or go back to the starting value, not both."];

        // Left out, the saved places stay.
        var keywords = request.LocationKeywords is null ? current.LocationKeywords : CleanList(request.LocationKeywords);
        if (keywords.Count > JobSearchPreferences.MaxLocationKeywords) errors["locationKeywords"] = [$"Save at most {JobSearchPreferences.MaxLocationKeywords} places."];
        else if (keywords.FirstOrDefault(keyword => keyword.Length > JobSearchPreferences.MaxLocationKeywordLength) is { } longPlace)
            errors["locationKeywords"] = [$"A place has at most {JobSearchPreferences.MaxLocationKeywordLength} characters: '{Shorten(longPlace)}'."];

        // Left out, the saved switches stay.
        var switchedOff = current.DisabledSources;
        if (request.DisabledSources is not null)
        {
            var named = CleanList(request.DisabledSources);
            var strangers = named.Where(name => !sourceNames.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
            if (strangers.Count > 0)
                errors["disabledSources"] = [$"Not a job source of this app: {string.Join(", ", strangers.Take(5).Select(Shorten))}. {(sourceNames.Count == 0 ? "It has none that could be switched off." : $"The sources are: {string.Join(", ", sourceNames)}.")}"];
            // Written as the source itself is named.
            else switchedOff = named.Select(name => sourceNames.First(known => known.Equals(name, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        // Left out, the saved choice stays.
        var personalDetails = current.ResumePersonalDetails;
        if (request.ResumePersonalDetails is not null)
        {
            var named = CleanList(request.ResumePersonalDetails);
            var unknown = named.Where(key => !OptionalResumeDetail.Keys.Contains(key, StringComparer.OrdinalIgnoreCase)).ToList();
            if (unknown.Count > 0)
                errors["resumePersonalDetails"] = [$"Not a personal detail of a resume: {string.Join(", ", unknown.Take(5).Select(Shorten))}. They are: {string.Join(", ", OptionalResumeDetail.Keys)}."];
            else personalDetails = named;
        }

        // A priority is a priority among the countries the search covers: the chosen ones, or the starting ones while none is chosen.
        var searched = countries.Count > 0 ? countries : starting.Countries;
        IReadOnlyList<string> priorities;
        if (request.PriorityCountries is null)
        {
            // The request does not know the setting. A priority whose country is no longer searched goes with the country.
            priorities = current.PriorityCountries.Where(country => searched.Contains(country, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            priorities = CleanList(request.PriorityCountries);
            var strangers = priorities.Where(country => !searched.Contains(country, StringComparer.OrdinalIgnoreCase)).ToList();
            if (strangers.Count > 0)
                errors["priorityCountries"] = [$"A priority country must be one of your target countries. Not among them: {string.Join(", ", strangers.Take(5).Select(Shorten))}."];
            // Written as the country itself is written.
            else priorities = priorities.Select(country => searched.First(known => known.Equals(country, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        if (errors.Count > 0) return new JobSearchPreferencesUpdateResult(null, errors);

        var updated = (current with
        {
            PreferredCountries = countries,
            PriorityCountries = priorities,
            LinkedInProfileUrl = linkedInUrl,
            RoleFamilies = families,
            // The names follow from the families when the preferences are cleaned.
            PreferredRoles = [],
            WorkModes = modes,
            WorkMode = earlierMode,
            SalaryExpectation = CleanOptional(request.SalaryExpectation),
            WorkAuthorization = CleanOptional(request.WorkAuthorization),
            SponsorshipMode = sponsorshipMode ?? current.SponsorshipMode,
            // Left out, the saved minimum stays. Taken away, the starting value applies again.
            MinimumSkillCoveragePercent = request.ResetMinimumSkillCoveragePercent == true ? null : request.MinimumSkillCoveragePercent ?? current.MinimumSkillCoveragePercent,
            MinimumFitScore = request.ResetMinimumFitScore == true ? null : request.MinimumFitScore ?? current.MinimumFitScore,
            IncludeRemoteWithoutArea = request.IncludeRemoteWithoutArea ?? current.IncludeRemoteWithoutArea,
            LocationKeywords = keywords,
            DisabledSources = switchedOff,
            ResumePersonalDetails = personalDetails
        }).Normalized();

        await provider.SaveAsync(updated, cancellationToken);
        // Counts and settings only. What the user wrote (roles, aliases, salary, work authorisation) stays out of the audit trail.
        await audit.RecordAsync(userId, "JOB_SEARCH_PREFERENCES_UPDATED", "JobSearchPreferences", "local", "SUCCESS",
            $"Countries={updated.PreferredCountries.Count}; Priority={updated.PriorityCountries.Count}; Roles={updated.RoleFamilies.Count}; Aliases={updated.RoleFamilies.Sum(family => family.Aliases.Count)}; "
            + $"WorkModes={(updated.WorkModes.Count == 0 ? "(none)" : string.Join("+", updated.WorkModes))}; Sponsorship={updated.SponsorshipMode}; "
            + $"MinimumSkillMatch={(updated.MinimumSkillCoveragePercent is { } percent ? $"{percent}%" : "(starting value)")}; MinimumFit={(updated.MinimumFitScore is { } fit ? $"{fit}" : "(starting value)")}; LinkedIn={(updated.EffectiveLinkedInProfileUrl is null ? "missing" : "set")}; "
            + $"Places={updated.LocationKeywords.Count}; RemoteWithoutArea={(updated.IncludeRemoteWithoutArea switch { true => "counted", false => "left out", _ => "(not decided)" })}; "
            + $"SourcesOff={(updated.DisabledSources.Count == 0 ? "(none)" : string.Join("+", updated.DisabledSources))}",
            cancellationToken);
        return new JobSearchPreferencesUpdateResult(Describe(updated, await StartingFitScoreAsync(cancellationToken)), errors);
    }

    /// <summary>
    /// The role families of the request. A request that names families replaces them. One that names only roles, as
    /// earlier versions did, replaces the names and keeps the aliases of every name that stays.
    /// </summary>
    private static IReadOnlyList<RoleFamily> ReadRoleFamilies(UpdateJobSearchPreferencesRequest request, JobSearchPreferences current, Dictionary<string, string[]> errors)
    {
        IReadOnlyList<RoleFamily> families;
        if (request.RoleFamilies is not null)
        {
            if (request.RoleFamilies.Any(family => family is not null && string.IsNullOrWhiteSpace(family.Name) && (family.Aliases ?? []).Any(alias => !string.IsNullOrWhiteSpace(alias))))
            {
                errors["roleFamilies"] = ["A role needs a name. Aliases without a role name cannot be saved."];
                return [];
            }

            families = JobSearchPreferences.CleanFamilies(request.RoleFamilies
                .Where(family => family is not null)
                .Select(family => new RoleFamily { Name = family.Name ?? "", Aliases = family.Aliases ?? [] })
                .ToList());
        }
        else
        {
            var kept = current.Normalized().RoleFamilies;
            families = JobSearchPreferences.CleanFamilies(CleanList(request.PreferredRoles)
                .Select(role => kept.FirstOrDefault(family => family.Name.Equals(role, StringComparison.OrdinalIgnoreCase)) ?? new RoleFamily { Name = role })
                .ToList());
        }

        var problems = new List<string>();
        if (families.Count > JobSearchPreferences.MaxRoleFamilies) problems.Add($"Save at most {JobSearchPreferences.MaxRoleFamilies} roles.");
        if (families.FirstOrDefault(family => family.Name.Length > RoleFamily.MaxNameLength) is { } longName)
            problems.Add($"A role name has at most {RoleFamily.MaxNameLength} characters: '{Shorten(longName.Name)}'.");
        if (families.FirstOrDefault(family => family.Aliases.Count > RoleFamily.MaxAliases) is { } crowded)
            problems.Add($"A role has at most {RoleFamily.MaxAliases} aliases: '{Shorten(crowded.Name)}' has {crowded.Aliases.Count}.");
        if (families.SelectMany(family => family.Aliases).FirstOrDefault(alias => alias.Length > RoleFamily.MaxAliasLength) is { } longAlias)
            problems.Add($"An alias has at most {RoleFamily.MaxAliasLength} characters: '{Shorten(longAlias)}'.");
        if (problems.Count > 0) errors[request.RoleFamilies is not null ? "roleFamilies" : "preferredRoles"] = [.. problems];
        return families;
    }

    /// <summary>
    /// The work modes of the request, or the one mode that a request of an earlier version names. Such a request cannot
    /// name two modes, and is answered with no mode when two are saved; when it sends that back, the two stay.
    /// </summary>
    private static (IReadOnlyList<string> Modes, string? EarlierMode) ReadWorkModes(UpdateJobSearchPreferencesRequest request, JobSearchPreferences current, Dictionary<string, string[]> errors)
    {
        if (request.WorkModes is not null)
        {
            var given = CleanList(request.WorkModes);
            var unknown = given.Where(mode => JobSearchPreferences.CanonicalWorkMode(mode) is null).ToList();
            if (unknown.Count > 0) errors["workModes"] = [$"A work mode is Remote, Hybrid or Onsite. Not one of them: {string.Join(", ", unknown.Take(5).Select(Shorten))}."];
            return (given.Select(JobSearchPreferences.CanonicalWorkMode).OfType<string>().ToList(), null);
        }

        var single = CleanOptional(request.WorkMode);
        if (single is null) return (current.Normalized().WorkModes is { Count: > 1 } several ? several : [], null);
        if (JobSearchPreferences.CanonicalWorkMode(single) is { } known) return ([known], null);
        // "Flexible" was a choice of earlier versions. It names no mode, so it is kept as written and has no effect.
        if (single.Equals("Flexible", StringComparison.OrdinalIgnoreCase)) return ([], "Flexible");
        errors["workMode"] = ["Work mode must be Remote, Hybrid, Onsite, or Flexible."];
        return ([], null);
    }

    private JobSearchPreferencesResponse Describe(JobSearchPreferences saved, int startingFitScore)
    {
        saved = saved.Normalized();
        var effective = EffectiveJobSearchPreferences.From(saved, starting);
        return new JobSearchPreferencesResponse(
            saved.PreferredCountries,
            saved.LinkedInProfileUrl,
            saved.ResumeLinkedInProfileUrl,
            saved.EffectiveLinkedInProfileUrl,
            saved.PreferredRoles,
            saved.WorkMode,
            saved.SalaryExpectation,
            saved.WorkAuthorization,
            saved.SponsorshipMode.ToString(),
            ToContract(saved.RoleFamilies),
            saved.PriorityCountries,
            saved.WorkModes,
            saved.MinimumSkillCoveragePercent,
            new JobSearchDefaultsResponse(ToContract(starting.RoleFamilies), starting.Countries, starting.PriorityCountries, starting.MinimumSkillCoveragePercent, startingFitScore),
            new EffectiveJobSearchPreferencesResponse(
                ToContract(effective.RoleFamilies), effective.RolesAreDefaults,
                effective.Countries, effective.CountriesAreDefaults,
                effective.PriorityCountries, effective.WorkModes,
                effective.MinimumSkillCoveragePercent, effective.MinimumSkillCoverageIsDefault,
                effective.IncludeRemoteWithoutArea, effective.LocationKeywords, effective.CountriesMatchedByNameOnly,
                JobFitScoring.QualifyingScore(saved.MinimumFitScore, startingFitScore), saved.MinimumFitScore is null),
            saved.IncludeRemoteWithoutArea,
            saved.LocationKeywords,
            CountryCatalogue.Names,
            saved.MinimumFitScore,
            saved.DisabledSources,
            sourceNames,
            saved.ResumePersonalDetails);
    }

    private static IReadOnlyList<RoleFamilyDto> ToContract(IReadOnlyList<RoleFamily> families) =>
        families.Select(family => new RoleFamilyDto(family.Name, family.Aliases)).ToList();

    private static string Shorten(string value) => value.Length <= 40 ? value : value[..40] + "…";

    private static IReadOnlyList<string> CleanList(IReadOnlyList<string>? values) =>
        (values ?? [])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string? CleanOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
