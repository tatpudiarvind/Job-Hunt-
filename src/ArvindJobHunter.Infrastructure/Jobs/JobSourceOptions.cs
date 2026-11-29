using System.Text.RegularExpressions;

namespace ArvindJobHunter.Infrastructure.Jobs;

/// <summary>A public careers board of one employer: the name shown for the employer, and the name the board has at its provider.</summary>
public sealed record CareerBoard(string Company, string Token);

/// <summary>
/// Which boards the job sources ask, and the limits they keep. Read from configuration (<c>Discovery:Greenhouse:Boards</c>,
/// <c>Discovery:Lever:Accounts</c>, <c>Discovery:Arbeitnow:MaxPages</c>, <c>Discovery:Limits</c>). The application names
/// no employer of its own: without configuration no board is asked.
/// </summary>
public sealed partial record JobSourceOptions
{
    public const int MaxBoardsPerSource = 200;
    public const long StandardMaxResponseBytes = 32L * 1024 * 1024;
    public const int StandardMaxConcurrentRequests = 4;
    public const int StandardRequestTimeoutSeconds = 30;
    public const int StandardArbeitnowMaxPages = 5;

    public IReadOnlyList<CareerBoard> GreenhouseBoards { get; init; } = [];
    public IReadOnlyList<CareerBoard> LeverAccounts { get; init; } = [];

    /// <summary>How many pages of the Arbeitnow board are read. None switches the source off.</summary>
    public int ArbeitnowMaxPages { get; init; } = StandardArbeitnowMaxPages;

    /// <summary>The size up to which one answer is read. A larger one is not read, and the result says so.</summary>
    public long MaxResponseBytes { get; init; } = StandardMaxResponseBytes;

    /// <summary>How many boards of one source are asked at a time.</summary>
    public int MaxConcurrentRequests { get; init; } = StandardMaxConcurrentRequests;

    /// <summary>How long one board may take to answer, from the request to the end of its answer.</summary>
    public int RequestTimeoutSeconds { get; init; } = StandardRequestTimeoutSeconds;

    public TimeSpan RequestTimeout => TimeSpan.FromSeconds(RequestTimeoutSeconds);

    /// <summary>
    /// The same options within their bounds: each board once, at most <see cref="MaxBoardsPerSource"/> of them, an
    /// employer's name for every board (the name of the board where none is given). A name that is no board name stays
    /// in the list, so that the source can say that it was not asked.
    /// </summary>
    public JobSourceOptions Normalized() => this with
    {
        GreenhouseBoards = Clean(GreenhouseBoards),
        LeverAccounts = Clean(LeverAccounts),
        ArbeitnowMaxPages = Math.Clamp(ArbeitnowMaxPages, 0, 20),
        MaxResponseBytes = Math.Clamp(MaxResponseBytes, 64 * 1024, 256L * 1024 * 1024),
        MaxConcurrentRequests = Math.Clamp(MaxConcurrentRequests, 1, 16),
        RequestTimeoutSeconds = Math.Clamp(RequestTimeoutSeconds, 5, 120)
    };

    /// <summary>
    /// Whether a name can be a board at a provider: letters, digits, hyphens and underscores. It becomes part of the
    /// address that is asked, so nothing that could change that address is accepted.
    /// </summary>
    public static bool IsBoardName(string? token) => token is not null && BoardName().IsMatch(token);

    private static IReadOnlyList<CareerBoard> Clean(IReadOnlyList<CareerBoard>? boards)
    {
        var cleaned = new List<CareerBoard>();
        foreach (var board in boards ?? [])
        {
            var token = board?.Token?.Trim();
            if (string.IsNullOrEmpty(token) || cleaned.Any(known => known.Token.Equals(token, StringComparison.OrdinalIgnoreCase))) continue;
            var company = board!.Company?.Trim();
            cleaned.Add(new CareerBoard(string.IsNullOrEmpty(company) ? token : company, token));
            if (cleaned.Count == MaxBoardsPerSource) break;
        }

        return cleaned;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex BoardName();
}