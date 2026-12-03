namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// The address of a posting, as it is compared. Two addresses that differ only in what does not name the posting
/// are the same posting: http or https, the case of the host, a default port, a fragment, a slash at the end, the
/// order of the parameters, and parameters that say where a visitor came from. The address that is stored and shown
/// is the one that was given; this form is only compared.
/// </summary>
public static class JobUrl
{
    // Parameters that say where a visitor came from, not which posting is meant. A parameter that could name a
    // posting at some site ("ref", "id", "src") is not among them: two postings are rather kept apart than merged.
    private static readonly HashSet<string> Tracking = new(StringComparer.OrdinalIgnoreCase)
    {
        "gh_src", "lever-source", "lever-origin", "source", "referrer", "referer", "trk", "fbclid", "gclid", "msclkid", "mc_cid", "mc_eid", "igshid"
    };

    /// <summary>Whether the text is a whole http or https address. Nothing else is stored as the address of a posting, because it is shown as a link.</summary>
    public static bool IsWebAddress(string? url) => Parse(url) is not null;

    /// <summary>The address in the form in which it is compared, or null when it is no web address.</summary>
    public static string? Canonical(string? url)
    {
        if (Parse(url) is not { } address) return null;
        var kept = address.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(parameter => !IsTracking(parameter.Split('=', 2)[0]))
            .Order(StringComparer.Ordinal);
        var query = string.Join('&', kept);
        var port = address.IsDefaultPort ? "" : $":{address.Port}";
        return $"https://{address.IdnHost.ToLowerInvariant()}{port}{address.AbsolutePath.TrimEnd('/')}{(query.Length > 0 ? $"?{query}" : "")}";
    }

    /// <summary>Whether two addresses name the same posting. An address that is no web address names none.</summary>
    public static bool Same(string? first, string? second) =>
        Canonical(first) is { } one && string.Equals(one, Canonical(second), StringComparison.Ordinal);

    private static bool IsTracking(string name) => Tracking.Contains(name) || name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase);

    private static Uri? Parse(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps) && address.Host.Length > 0
            ? address
            : null;
}
