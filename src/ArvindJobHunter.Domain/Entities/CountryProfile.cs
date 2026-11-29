namespace ArvindJobHunter.Domain.Entities;

public enum SpellingVariant { US, UK }

/// <summary>Resume conventions for one hiring country.</summary>
public sealed record CountryProfile(
    string Code,
    string Name,
    string DocumentName,
    int MaxPages,
    bool PhotoExpected,
    bool IncludeDateOfBirth,
    bool IncludeNationality,
    SpellingVariant Spelling,
    string DateFormat,
    IReadOnlyList<string> RequiredSections,
    IReadOnlyList<string> Notes);

/// <summary>Built-in country profiles. Which country a location is in is read by <see cref="LocationNormalizer"/>.</summary>
public static class CountryProfiles
{
    private static readonly string[] CoreSections = ["Summary", "Experience", "Skills", "Education"];

    public static readonly CountryProfile Default = new("XX", "Other", "Resume", 2, false, false, false, SpellingVariant.US, "MMM yyyy", CoreSections,
        ["No country-specific rules; using a neutral, ATS-friendly format."]);

    public static readonly IReadOnlyList<CountryProfile> All =
    [
        new("US", "United States", "Resume", 2, false, false, false, SpellingVariant.US, "MMM yyyy", CoreSections,
            ["No photo, date of birth, marital status or nationality (anti-discrimination norms).", "1 page under 10 years of experience, otherwise 2."]),
        new("CA", "Canada", "Resume", 2, false, false, false, SpellingVariant.US, "MMM yyyy", CoreSections,
            ["No photo or personal details.", "Mention work permit status if not a citizen or PR."]),
        new("GB", "United Kingdom", "CV", 2, false, false, false, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["No photo or date of birth.", "State right to work or sponsorship need.", "Use UK spelling."]),
        new("IE", "Ireland", "CV", 2, false, false, false, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["No photo.", "State Stamp 4 / work permit status."]),
        new("DE", "Germany", "Lebenslauf", 2, true, true, true, SpellingVariant.UK, "MM/yyyy", [.. CoreSections, "Languages"],
            ["Professional photo is common.", "Include date of birth, nationality and language levels (CEFR).", "Reverse-chronological, tabular style is expected."]),
        new("NL", "Netherlands", "CV", 2, false, false, true, SpellingVariant.UK, "MM/yyyy", [.. CoreSections, "Languages"],
            ["Photo optional.", "Mention nationality and whether you need a highly-skilled-migrant permit."]),
        new("AU", "Australia", "Resume", 3, false, false, false, SpellingVariant.UK, "MMM yyyy", [.. CoreSections, "Referees"],
            ["2-3 pages is normal.", "Add referees or 'Referees available on request'.", "State visa status."]),
        new("NZ", "New Zealand", "CV", 3, false, false, false, SpellingVariant.UK, "MMM yyyy", [.. CoreSections, "Referees"],
            ["Include referees.", "State visa status."]),
        new("AE", "United Arab Emirates", "CV", 2, true, true, true, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["Photo, nationality and visa status are commonly included.", "Mention notice period and availability."]),
        new("SG", "Singapore", "Resume", 2, false, false, true, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["Mention nationality and Employment Pass eligibility.", "Expected salary is often requested."]),
        new("IN", "India", "Resume", 2, false, true, true, SpellingVariant.UK, "MMM yyyy", [.. CoreSections, "Personal Details"],
            ["A short personal-details section is common.", "Mention notice period and current/expected CTC when asked."]),
    ];

    public const int PreferredCountryBonus = 5;

    /// <summary>Raises the score of a job in one of the user's preferred countries (names, aliases or ISO codes).</summary>
    public static JobMatch BoostForPreferredCountry(JobMatch match, string? jobCountryCode, IEnumerable<string> preferredCountries)
    {
        if (jobCountryCode is null) return match;
        var preferred = preferredCountries.Select(Normalize).Where(c => c is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!preferred.Contains(jobCountryCode)) return match;
        return match with
        {
            Score = Math.Min(100, match.Score + PreferredCountryBonus),
            Reason = $"{match.Reason} (+{PreferredCountryBonus}: {Get(jobCountryCode).Name} is a preferred country)".Trim()
        };
    }

    public static CountryProfile Get(string? code) =>
        All.FirstOrDefault(p => string.Equals(p.Code, Normalize(code), StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>
    /// The code of a country that has a profile here, from its code, its name or another name of it ("UK", "England",
    /// "Deutschland"), or from a place in it ("Munich"). Null for anything else.
    /// </summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var known = CountryCatalogue.Find(value)?.Code;
        return known is not null && HasProfile(known) ? known : Detect(value);
    }

    /// <summary>
    /// The country whose conventions apply to a location such as "London, UK (Hybrid)": the first country the location
    /// names that has a profile here. Null when it names none. Where a job is, is decided by
    /// <see cref="LocationNormalizer"/> alone; this only picks the profile.
    /// </summary>
    public static string? Detect(string? location) => FirstWithProfile(LocationNormalizer.Normalize(location));

    /// <summary>
    /// As <see cref="Detect(string?)"/>, and when the location names no place, from a sentence of the description that
    /// says where the role is. A head office or other offices named in the description do not count.
    /// </summary>
    public static string? Detect(string? location, string? description) => FirstWithProfile(LocationNormalizer.Locate(location, description));

    private static string? FirstWithProfile(NormalizedLocation where) =>
        where.Countries.Select(country => country.Code).FirstOrDefault(HasProfile);

    private static bool HasProfile(string code) => All.Any(profile => profile.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
}
