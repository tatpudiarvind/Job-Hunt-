using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>What configuration changes in one country's conventions. A value left out keeps the built-in one.</summary>
/// <param name="CommonDetails">Whether each personal detail (<see cref="OptionalResumeDetail.Keys"/>) is common in the country.</param>
public sealed record CountryGuidanceEntry(
    string? DocumentName = null,
    int? MaxPages = null,
    string? Spelling = null,
    string? DateFormat = null,
    IReadOnlyList<string>? Sections = null,
    IReadOnlyList<string>? Notes = null,
    IReadOnlyDictionary<string, bool>? CommonDetails = null);

/// <summary>
/// The country conventions in use: the built-in table of <see cref="CountryProfiles"/> as starting values, with what
/// configuration changes (<c>CountryGuidance:Countries:{code}</c>). It describes what is usual; which personal details
/// a resume carries is the user's choice, and nothing here adds one.
/// </summary>
public sealed class CountryGuidance
{
    public static CountryGuidance BuiltIn { get; } = new(null);

    private readonly Dictionary<string, CountryGuidanceEntry> entries = new(StringComparer.OrdinalIgnoreCase);

    public CountryGuidance(IReadOnlyDictionary<string, CountryGuidanceEntry>? configured)
    {
        var unknown = new List<string>();
        foreach (var (key, entry) in configured ?? new Dictionary<string, CountryGuidanceEntry>())
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            // A country is named as anywhere else in the app: by its code, its name or another name of it ("UK", "Deutschland").
            var code = key.Trim().Equals(CountryProfiles.DefaultCode, StringComparison.OrdinalIgnoreCase) ? CountryProfiles.DefaultCode : CountryProfiles.Normalize(key);
            if (code is null) unknown.Add(key.Trim());
            else entries[code] = entry;
        }

        Unknown = unknown;
    }

    /// <summary>The codes of the countries configuration changes, for the log at start-up.</summary>
    public IReadOnlyCollection<string> Configured => entries.Keys;

    /// <summary>What configuration names that is not a country with conventions here. It changes nothing, and the log at start-up says so.</summary>
    public IReadOnlyList<string> Unknown { get; }

    public CountryProfile Get(string? code)
    {
        var profile = CountryProfiles.Get(code);
        if (!entries.TryGetValue(profile.Code, out var entry)) return profile;

        bool Common(string key, bool otherwise) =>
            entry.CommonDetails?.FirstOrDefault(pair => pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { Key: not null } found ? found.Value : otherwise;

        var changed = profile with
        {
            DocumentName = string.IsNullOrWhiteSpace(entry.DocumentName) ? profile.DocumentName : entry.DocumentName.Trim(),
            MaxPages = entry.MaxPages is >= 1 and <= 10 ? entry.MaxPages.Value : profile.MaxPages,
            Spelling = Enum.TryParse<SpellingVariant>(entry.Spelling, true, out var spelling) && Enum.IsDefined(spelling) ? spelling : profile.Spelling,
            DateFormat = entry.DateFormat is "MM/yyyy" or "MMM yyyy" ? entry.DateFormat : profile.DateFormat,
            RequiredSections = Clean(entry.Sections) ?? profile.RequiredSections,
            Notes = Clean(entry.Notes) ?? profile.Notes,
            PhotoExpected = Common(OptionalResumeDetail.Photo, profile.PhotoExpected),
            IncludeDateOfBirth = Common(OptionalResumeDetail.DateOfBirth, profile.IncludeDateOfBirth),
            IncludeNationality = Common(OptionalResumeDetail.Nationality, profile.IncludeNationality)
        };
        var maritalStatus = Common(OptionalResumeDetail.MaritalStatus,
            profile.DetailsOrDefault().FirstOrDefault(detail => detail.Key == OptionalResumeDetail.MaritalStatus)?.Common ?? false);
        return changed with { OptionalDetails = OptionalResumeDetail.For(changed, maritalStatus) };
    }

    private static IReadOnlyList<string>? Clean(IReadOnlyList<string>? values)
    {
        var list = values?.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return list is { Count: > 0 } ? list : null;
    }
}
