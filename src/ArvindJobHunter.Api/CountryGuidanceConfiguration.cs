using System.Globalization;
using ArvindJobHunter.Application.Features;

namespace ArvindJobHunter.Api;

/// <summary>Reads what configuration changes in the built-in country conventions.</summary>
public static class CountryGuidanceConfiguration
{
    /// <summary>
    /// <c>CountryGuidance:Countries:{code}</c>, each with DocumentName, MaxPages, Spelling (US or UK), DateFormat
    /// (MM/yyyy or MMM yyyy), Sections, Notes and CommonDetails (photo, dateOfBirth, nationality, maritalStatus: true or
    /// false). A section that is missing changes nothing.
    /// </summary>
    public static CountryGuidance Read(IConfiguration configuration)
    {
        var countries = configuration.GetSection("CountryGuidance:Countries").GetChildren().ToDictionary(
            country => country.Key,
            country => new CountryGuidanceEntry(
                country["DocumentName"],
                int.TryParse(country["MaxPages"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pages) ? pages : null,
                country["Spelling"],
                country["DateFormat"],
                Values(country.GetSection("Sections")),
                Values(country.GetSection("Notes")),
                country.GetSection("CommonDetails").GetChildren()
                    .Where(detail => bool.TryParse(detail.Value, out _))
                    .ToDictionary(detail => detail.Key, detail => bool.Parse(detail.Value!))),
            StringComparer.OrdinalIgnoreCase);
        return new CountryGuidance(countries);
    }

    private static IReadOnlyList<string>? Values(IConfigurationSection section)
    {
        var values = section.GetChildren().Select(child => child.Value ?? "").ToList();
        return values.Count == 0 ? null : values;
    }
}
