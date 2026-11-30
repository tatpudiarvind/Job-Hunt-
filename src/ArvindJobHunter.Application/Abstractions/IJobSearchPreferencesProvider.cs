using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Abstractions;

/// <summary>
/// A kind of role the user looks for, with the other words postings use for it: ".NET Developer" with "C# Developer"
/// and "ASP.NET Core". The user writes both; nothing is derived from them.
/// </summary>
public sealed record RoleFamily
{
    public const int MaxNameLength = 80;
    public const int MaxAliasLength = 60;
    public const int MaxAliases = 25;

    public string Name { get; init; } = "";
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>The name and every alias. A method, so that it is not written to the data file.</summary>
    public IReadOnlyList<string> Terms() => [Name, .. Aliases];
}

public sealed record JobSearchPreferences
{
    public const int MaxRoleFamilies = 40;
    public const int MaxCountries = 80;
    public const int MaxCountryLength = 60;
    public const int MaxLocationKeywords = 40;
    public const int MaxLocationKeywordLength = 60;

    /// <summary>The work modes a user can choose. "Flexible" was a fourth choice of earlier versions and means no preference.</summary>
    public static readonly IReadOnlyList<string> KnownWorkModes = ["Remote", "Hybrid", "Onsite"];

    public IReadOnlyList<string> PreferredCountries { get; init; } = [];

    /// <summary>The target countries the user wants first. A subset of the target countries; a file without it has none.</summary>
    public IReadOnlyList<string> PriorityCountries { get; init; } = [];

    public string? LinkedInProfileUrl { get; init; }
    public string? ResumeLinkedInProfileUrl { get; init; }

    /// <summary>The names of <see cref="RoleFamilies"/>. Earlier versions stored the roles here, as names only.</summary>
    public IReadOnlyList<string> PreferredRoles { get; init; } = [];

    /// <summary>The roles the user looks for, each with its aliases. A file of an earlier version has only <see cref="PreferredRoles"/>.</summary>
    public IReadOnlyList<RoleFamily> RoleFamilies { get; init; } = [];

    /// <summary>The one work mode of earlier versions. It is kept in step with <see cref="WorkModes"/> when that names exactly one.</summary>
    public string? WorkMode { get; init; }

    /// <summary>The work modes the user accepts. None means no preference.</summary>
    public IReadOnlyList<string> WorkModes { get; init; } = [];

    public string? SalaryExpectation { get; init; }
    public string? WorkAuthorization { get; init; }

    /// <summary>How what a posting says about visa sponsorship counts in discovery and in the Jobs list. A file without it means relaxed.</summary>
    public SponsorshipFilterMode SponsorshipMode { get; init; } = SponsorshipFilterMode.RELAXED;

    /// <summary>
    /// The share of the skills a posting names that must be among the verified skills for discovery to import it,
    /// 0 to 100. Not set, the starting value of the configuration applies.
    /// </summary>
    public int? MinimumSkillCoveragePercent { get; init; }

    /// <summary>
    /// The fit score from which an analysed job is marked as qualified, 0 to 100. Not set, the starting value of the
    /// configuration applies.
    /// </summary>
    public int? MinimumFitScore { get; init; }

    /// <summary>
    /// Whether a remote role that names no country and no wider area is in scope. Such a role is not a role in every
    /// country; it is listed as "remote, area not stated". Not set, it counts.
    /// </summary>
    public bool? IncludeRemoteWithoutArea { get; init; }

    /// <summary>
    /// Places the user also looks in, as postings write them: a city or a region the application does not know. A
    /// posting whose location names one is in scope although no target country covers it.
    /// </summary>
    public IReadOnlyList<string> LocationKeywords { get; init; } = [];

    /// <summary>The job sources the user switched off, by name. A source that is not named here is asked.</summary>
    public IReadOnlyList<string> DisabledSources { get; init; } = [];

    /// <summary>
    /// The personal details the user chose to have on a resume (<see cref="OptionalResumeDetail.Keys"/>).
    /// None is chosen unless the user chooses it; the app adds none of them either way, and only stops noting one the
    /// resume already states.
    /// </summary>
    public IReadOnlyList<string> ResumePersonalDetails { get; init; } = [];

    public string? EffectiveLinkedInProfileUrl =>
        !string.IsNullOrWhiteSpace(LinkedInProfileUrl)
            ? LinkedInProfileUrl
            : string.IsNullOrWhiteSpace(ResumeLinkedInProfileUrl) ? null : ResumeLinkedInProfileUrl;

    /// <summary>
    /// The same preferences, cleaned: trimmed, without blanks and repeats, and with the properties of earlier versions
    /// and their successors in step. `with` keeps every property that is not cleaned here, so that a property added
    /// later is not lost on the way to the file.
    /// </summary>
    public JobSearchPreferences Normalized()
    {
        var families = CleanFamilies(RoleFamilies);
        // A file of an earlier version names its roles only in PreferredRoles.
        if (families.Count == 0) families = CleanFamilies((PreferredRoles ?? []).Select(role => new RoleFamily { Name = role ?? "" }).ToList());

        var modes = CleanWorkModes(WorkModes);
        var earlierMode = CleanOptional(WorkMode);
        // A file of an earlier version names one work mode.
        if (modes.Count == 0 && earlierMode is not null && CanonicalWorkMode(earlierMode) is { } known) modes = [known];

        return this with
        {
            PreferredCountries = CleanList(PreferredCountries),
            PriorityCountries = CleanList(PriorityCountries),
            LinkedInProfileUrl = CleanOptional(LinkedInProfileUrl),
            ResumeLinkedInProfileUrl = CleanOptional(ResumeLinkedInProfileUrl),
            RoleFamilies = families,
            PreferredRoles = families.Select(family => family.Name).ToList(),
            WorkModes = modes,
            WorkMode = modes.Count switch
            {
                1 => modes[0],
                // "Flexible" names no mode. It is kept as it was written, and has no effect.
                0 when earlierMode is not null && CanonicalWorkMode(earlierMode) is null => earlierMode,
                _ => null
            },
            SalaryExpectation = CleanOptional(SalaryExpectation),
            WorkAuthorization = CleanOptional(WorkAuthorization),
            SponsorshipMode = Enum.IsDefined(SponsorshipMode) ? SponsorshipMode : SponsorshipFilterMode.RELAXED,
            MinimumSkillCoveragePercent = MinimumSkillCoveragePercent is { } percent ? Math.Clamp(percent, 0, 100) : null,
            MinimumFitScore = MinimumFitScore is { } fit ? Math.Clamp(fit, 0, 100) : null,
            LocationKeywords = CleanList(LocationKeywords),
            DisabledSources = CleanList(DisabledSources),
            // Only the details there are, written as their keys are.
            ResumePersonalDetails = OptionalResumeDetail.Keys
                .Where(key => (ResumePersonalDetails ?? []).Contains(key, StringComparer.OrdinalIgnoreCase)).ToList()
        };
    }

    /// <summary>The name as the application writes it ("Onsite" for "on-site"), or null for a word that is no work mode.</summary>
    public static string? CanonicalWorkMode(string? value)
    {
        var compact = (value ?? "").Trim().Replace("-", "").Replace(" ", "");
        return KnownWorkModes.FirstOrDefault(mode => mode.Equals(compact, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Role families without blanks. Two families of the same name become one that has the aliases of both.</summary>
    public static IReadOnlyList<RoleFamily> CleanFamilies(IReadOnlyList<RoleFamily>? families)
    {
        var cleaned = new List<RoleFamily>();
        foreach (var family in families ?? [])
        {
            var name = CleanOptional(family?.Name);
            if (name is null) continue;
            var aliases = CleanList(family!.Aliases).Where(alias => !alias.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            var index = cleaned.FindIndex(existing => existing.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (index < 0) cleaned.Add(new RoleFamily { Name = name, Aliases = aliases });
            else cleaned[index] = cleaned[index] with { Aliases = cleaned[index].Aliases.Concat(aliases).Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
        }

        return cleaned;
    }

    private static IReadOnlyList<string> CleanWorkModes(IReadOnlyList<string>? values) =>
        KnownWorkModes.Where(mode => (values ?? []).Any(value => CanonicalWorkMode(value) == mode)).ToList();

    private static IReadOnlyList<string> CleanList(IReadOnlyList<string>? values) =>
        (values ?? [])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string? CleanOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The starting values for a search, read from configuration (`Discovery:Defaults`). They are used for a setting
/// only as long as the user has saved nothing for it, and the pages say when that is so. The rules of the
/// application name no role and no country of their own.
/// </summary>
public sealed record JobDiscoveryDefaults
{
    /// <summary>The share of a posting's skills that must be verified skills, where neither the user nor the configuration says otherwise.</summary>
    public const int StandardMinimumSkillCoveragePercent = 60;

    public IReadOnlyList<RoleFamily> RoleFamilies { get; init; } = [];
    public IReadOnlyList<string> Countries { get; init; } = [];
    public IReadOnlyList<string> PriorityCountries { get; init; } = [];
    public int MinimumSkillCoveragePercent { get; init; } = StandardMinimumSkillCoveragePercent;

    /// <summary>No starting values: no role, no country, and the standard skill threshold.</summary>
    public static JobDiscoveryDefaults None { get; } = new();

    public JobDiscoveryDefaults Normalized()
    {
        var cleaned = new JobSearchPreferences { RoleFamilies = RoleFamilies, PreferredCountries = Countries, PriorityCountries = PriorityCountries }.Normalized();
        return new JobDiscoveryDefaults
        {
            RoleFamilies = cleaned.RoleFamilies,
            Countries = cleaned.PreferredCountries,
            // A priority country that is not a starting country would be a priority among nothing.
            PriorityCountries = cleaned.PriorityCountries.Where(country => cleaned.PreferredCountries.Contains(country, StringComparer.OrdinalIgnoreCase)).ToList(),
            MinimumSkillCoveragePercent = Math.Clamp(MinimumSkillCoveragePercent, 0, 100)
        };
    }
}

/// <summary>
/// What a search uses: for each setting what the user saved, or the starting value while nothing is saved for it.
/// </summary>
public sealed record EffectiveJobSearchPreferences(
    IReadOnlyList<RoleFamily> RoleFamilies,
    bool RolesAreDefaults,
    IReadOnlyList<string> Countries,
    bool CountriesAreDefaults,
    IReadOnlyList<string> PriorityCountries,
    IReadOnlyList<string> WorkModes,
    int MinimumSkillCoveragePercent,
    bool MinimumSkillCoverageIsDefault)
{
    /// <summary>Whether a remote role that names no place is in scope. It is, unless the user said otherwise.</summary>
    public bool IncludeRemoteWithoutArea { get; init; } = true;

    public IReadOnlyList<string> LocationKeywords { get; init; } = [];

    /// <summary>
    /// The countries searched that are neither a country nor a wider area the application knows. No city and no other
    /// name of them is known, so a posting is in one only when its location has the name as it is written here.
    /// </summary>
    public IReadOnlyList<string> CountriesMatchedByNameOnly { get; init; } = [];

    public static EffectiveJobSearchPreferences From(JobSearchPreferences saved, JobDiscoveryDefaults? defaults)
    {
        saved = saved.Normalized();
        defaults = (defaults ?? JobDiscoveryDefaults.None).Normalized();
        var ownRoles = saved.RoleFamilies.Count > 0;
        var ownCountries = saved.PreferredCountries.Count > 0;
        var countries = ownCountries ? saved.PreferredCountries : defaults.Countries;
        // The user's priorities belong to the user's countries. With the starting countries, the starting priorities apply
        // unless the user chose priorities among them.
        var priorities = ownCountries || saved.PriorityCountries.Count > 0 ? saved.PriorityCountries : defaults.PriorityCountries;
        return new EffectiveJobSearchPreferences(
            ownRoles ? saved.RoleFamilies : defaults.RoleFamilies,
            !ownRoles && defaults.RoleFamilies.Count > 0,
            countries,
            !ownCountries && defaults.Countries.Count > 0,
            priorities.Where(country => countries.Contains(country, StringComparer.OrdinalIgnoreCase)).ToList(),
            saved.WorkModes,
            saved.MinimumSkillCoveragePercent ?? defaults.MinimumSkillCoveragePercent,
            saved.MinimumSkillCoveragePercent is null)
        {
            IncludeRemoteWithoutArea = saved.IncludeRemoteWithoutArea ?? true,
            LocationKeywords = saved.LocationKeywords,
            CountriesMatchedByNameOnly = countries.Where(country => CountryCatalogue.Find(country) is null && CountryCatalogue.FindArea(country) is null).ToList()
        };
    }
}

public interface IJobSearchPreferencesProvider
{
    Task<JobSearchPreferences> GetAsync(CancellationToken cancellationToken);
    Task SaveAsync(JobSearchPreferences preferences, CancellationToken cancellationToken);
}
