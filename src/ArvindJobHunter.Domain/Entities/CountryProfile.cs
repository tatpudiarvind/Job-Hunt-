namespace ArvindJobHunter.Domain.Entities;

public enum SpellingVariant { US, UK }

/// <summary>
/// Resume conventions for one hiring country. They describe what is usual there and prescribe nothing: the personal
/// details some resumes carry (<see cref="OptionalDetails"/>) are the user's choice and left out unless the user
/// includes them, and nothing is said about the right to work that the user's own facts do not say.
/// </summary>
/// <param name="PhotoExpected">Whether a photo is common in the country. It is never added: <see cref="OptionalDetails"/>.</param>
/// <param name="IncludeDateOfBirth">Whether a date of birth is common in the country.</param>
/// <param name="IncludeNationality">Whether nationality is commonly stated in the country.</param>
/// <param name="OptionalDetails">Each personal detail with what is usual in the country, in neutral words.</param>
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
    IReadOnlyList<string> Notes,
    IReadOnlyList<OptionalResumeDetail>? OptionalDetails = null)
{
    /// <summary>The optional details, worked out from what is common in the country when none are given.</summary>
    public IReadOnlyList<OptionalResumeDetail> DetailsOrDefault() => OptionalDetails ?? OptionalResumeDetail.For(this, maritalStatusCommon: false);
}

/// <summary>
/// A personal detail that some resumes carry and others leave out. It is never added by the app, and a resume that has
/// it is only told so when the user has not chosen it.
/// </summary>
/// <param name="Key">One of <see cref="Keys"/>.</param>
/// <param name="Common">Whether it is usual in the country.</param>
/// <param name="Custom">What is usual, in neutral words.</param>
public sealed record OptionalResumeDetail(string Key, string Label, bool Common, string Custom)
{
    public const string Photo = "photo";
    public const string DateOfBirth = "dateOfBirth";
    public const string Nationality = "nationality";
    public const string MaritalStatus = "maritalStatus";

    public static readonly IReadOnlyList<string> Keys = [Photo, DateOfBirth, Nationality, MaritalStatus];

    public static string LabelOf(string key) => key switch
    {
        Photo => "Photo",
        DateOfBirth => "Date of birth",
        Nationality => "Nationality",
        MaritalStatus => "Marital status",
        _ => key
    };

    public static IReadOnlyList<OptionalResumeDetail> For(CountryProfile country, bool maritalStatusCommon) =>
    [
        Of(Photo, country.PhotoExpected, country), Of(DateOfBirth, country.IncludeDateOfBirth, country),
        Of(Nationality, country.IncludeNationality, country), Of(MaritalStatus, maritalStatusCommon, country)
    ];

    private static OptionalResumeDetail Of(string key, bool common, CountryProfile country)
    {
        var where = country.Code == CountryProfiles.DefaultCode ? "where no country is known" : CountryProfiles.In(country);
        return new OptionalResumeDetail(key, LabelOf(key), common, common ? $"Common {where}, and still your choice." : $"Usually left out {where}.");
    }
}

/// <summary>
/// Built-in country profiles: the starting values, which configuration can change (CountryGuidance). Which country a
/// location is in is read by <see cref="LocationNormalizer"/>.
/// </summary>
public static class CountryProfiles
{
    /// <summary>The code of the profile for a country that has none of its own.</summary>
    public const string DefaultCode = "XX";

    private static readonly string[] CoreSections = ["Summary", "Experience", "Skills", "Education"];

    // Where marital status is commonly stated in the built-in table. Before the profiles: they are made with it.
    private static readonly HashSet<string> MaritalStatusCommon = new(["AE", "IN"], StringComparer.OrdinalIgnoreCase);

    private const string RightToWork = "Employers here often ask about the right to work. Nothing about it is added to your resume; say it in your own words if you choose to.";

    public static readonly CountryProfile Default = WithDetails(new(DefaultCode, "Other", "Resume", 2, false, false, false, SpellingVariant.US, "MMM yyyy", CoreSections,
        ["No country-specific conventions; a plain layout with clear headings reads well."]));

    public static readonly IReadOnlyList<CountryProfile> All = new CountryProfile[]
    {
        new("US", "United States", "Resume", 2, false, false, false, SpellingVariant.US, "MMM yyyy", CoreSections,
            ["A photo, date of birth, marital status and nationality are usually left out (anti-discrimination norms).", "One page is common under 10 years of experience, otherwise two."]),
        new("CA", "Canada", "Resume", 2, false, false, false, SpellingVariant.US, "MMM yyyy", CoreSections,
            ["A photo and personal details are usually left out.", RightToWork]),
        new("GB", "United Kingdom", "CV", 2, false, false, false, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["A photo and date of birth are usually left out.", "UK spelling is usual.", RightToWork]),
        new("IE", "Ireland", "CV", 2, false, false, false, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["A photo is usually left out.", RightToWork]),
        new("DE", "Germany", "Lebenslauf", 2, true, true, true, SpellingVariant.UK, "MM/yyyy", [.. CoreSections, "Languages"],
            ["A photo, date of birth and nationality are common on a German CV; each is your choice.", "Language levels (CEFR) are often listed.", "A reverse-chronological, tabular layout is common."]),
        new("NL", "Netherlands", "CV", 2, false, false, true, SpellingVariant.UK, "MM/yyyy", [.. CoreSections, "Languages"],
            ["A photo is optional.", "Nationality is often stated; it is your choice.", RightToWork]),
        new("AU", "Australia", "Resume", 3, false, false, false, SpellingVariant.UK, "MMM yyyy", [.. CoreSections, "Referees"],
            ["Two to three pages is normal.", "Referees, or 'Referees available on request', are common.", RightToWork]),
        new("NZ", "New Zealand", "CV", 3, false, false, false, SpellingVariant.UK, "MMM yyyy", [.. CoreSections, "Referees"],
            ["Referees are common.", RightToWork]),
        new("AE", "United Arab Emirates", "CV", 2, true, true, true, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["A photo, nationality and other personal details are common; each is your choice.", "A notice period and availability are often asked about.", RightToWork]),
        new("SG", "Singapore", "Resume", 2, false, false, true, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["Nationality is often stated; it is your choice.", "Expected salary is often asked about.", RightToWork]),
        new("IN", "India", "Resume", 2, false, true, true, SpellingVariant.UK, "MMM yyyy", CoreSections,
            ["A short personal-details section is common; what it holds is your choice.", "A notice period and current or expected pay (CTC) are often asked about."]),
    }.Select(WithDetails).ToList();

    public static CountryProfile Get(string? code) =>
        All.FirstOrDefault(p => string.Equals(p.Code, Normalize(code), StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>"in Germany", "in the United Kingdom".</summary>
    public static string In(CountryProfile profile) =>
        profile.Name.StartsWith("United ", StringComparison.Ordinal) || profile.Name == "Netherlands" ? $"in the {profile.Name}" : $"in {profile.Name}";

    private static CountryProfile WithDetails(CountryProfile profile) =>
        profile with { OptionalDetails = OptionalResumeDetail.For(profile, MaritalStatusCommon.Contains(profile.Code)) };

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
