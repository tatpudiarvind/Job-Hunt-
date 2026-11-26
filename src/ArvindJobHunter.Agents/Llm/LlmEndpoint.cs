namespace ArvindJobHunter.Agents.Llm;

/// <summary>
/// What may be used as the address of an OpenAI-compatible provider. Job postings, resume text and the API key are
/// sent there, so the address must be a web address, and it must not carry credentials: it is written to the log and
/// to the audit trail.
/// </summary>
public static class LlmEndpoint
{
    /// <summary>Why the address cannot be used, or null when it can.</summary>
    public static string? Problem(string? baseUrl)
    {
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var uri)) return "Base URL must be an absolute URL.";
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return "Base URL must start with https:// or http://.";
        if (uri.UserInfo.Length > 0) return "Base URL must not contain a user name or a password. Enter the key in the API key field.";
        return null;
    }

    /// <summary>
    /// What the user should know about an address that is allowed: plain http to another computer sends the API key
    /// and the resume text unencrypted. A model server on this computer is reached over http as a matter of course.
    /// </summary>
    public static string? Warning(string? baseUrl) =>
        Problem(baseUrl) is null && new Uri(baseUrl!.Trim()) is { IsLoopback: false } uri && uri.Scheme == Uri.UriSchemeHttp
            ? $"The provider address uses http, so the API key and everything sent to {uri.Host} travel unencrypted. Use https unless the provider runs on your own network."
            : null;
}
