using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Which of the user's roles a job is for: the role family whose name or alias the title matched. It is recorded on the
/// job when a search finds it and when it is analysed, so that what was asked for can be counted later by role, as it
/// stood then. Nothing is derived beyond the match: a title that matched no role, or only the profile's current role,
/// has none.
/// </summary>
public static class RoleFamilyMatch
{
    /// <summary>The family whose name or one of whose aliases is <paramref name="term"/>.</summary>
    public static string? FamilyOf(string? term, IReadOnlyList<RoleFamily> families) =>
        string.IsNullOrWhiteSpace(term)
            ? null
            : families.FirstOrDefault(family => family.Terms().Contains(term.Trim(), StringComparer.OrdinalIgnoreCase))?.Name;

    /// <summary>The family the role part of a fit score rests on, when the title was close to one of the user's roles.</summary>
    public static string? FamilyOf(JobMatch match, IReadOnlyList<RoleFamily> families) =>
        (match.Fit?.Components ?? []).FirstOrDefault(part => part.Key == JobFitComponents.Role && part.Points > 0) is { Matched: [var term, ..] }
            ? FamilyOf(term, families)
            : null;
}
