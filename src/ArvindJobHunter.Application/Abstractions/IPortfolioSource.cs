namespace ArvindJobHunter.Application.Abstractions;

/// <summary>
/// Reads public repositories. <c>GitHubPublicSource</c> asks GitHub's public API without signing in. Whatever a
/// repository holds is untrusted data: it is read by fixed rules and never followed as an instruction.
/// </summary>
public interface IPortfolioSource
{
    /// <summary>
    /// The account's public repositories, most recently changed first, or the named ones. Never throws for a
    /// repository or an account that cannot be read: the result says so in its notes. Only the caller's cancellation throws.
    /// </summary>
    Task<PortfolioSourceResult> ReadAsync(PortfolioRequest request, CancellationToken cancellationToken);
}

/// <param name="Username">A GitHub account, or null to read only <paramref name="Repositories"/>.</param>
/// <param name="Repositories">Repositories named by the user, as owner and name.</param>
/// <param name="MaxRepositories">How many repositories are read at most.</param>
public sealed record PortfolioRequest(string? Username, IReadOnlyList<RepositoryName> Repositories, int MaxRepositories);

public sealed record RepositoryName(string Owner, string Name)
{
    public string FullName => $"{Owner}/{Name}";
}

public sealed record PortfolioSourceResult(IReadOnlyList<RepositorySnapshot> Repositories, IReadOnlyList<string> Notes);

/// <summary>
/// What was read of one repository. <see cref="Paths"/> are the files of its default branch, at most a fixed number;
/// <see cref="PathsTruncated"/> says when there were more. <see cref="Readme"/> is its README text, shortened.
/// <see cref="FilesRead"/> and <see cref="ReadmeRead"/> say whether GitHub answered for the files and the README: when it
/// did not, an empty list or a missing README says nothing about the repository, and the checks that need them are
/// not made. A README that GitHub says does not exist counts as read.
/// </summary>
public sealed record RepositorySnapshot(
    string Owner,
    string Name,
    string HtmlUrl,
    string? Description,
    string? Homepage,
    IReadOnlyList<string> Topics,
    string? License,
    bool IsFork,
    bool IsArchived,
    DateTimeOffset? PushedAt,
    string? DefaultBranch,
    IReadOnlyDictionary<string, long> Languages,
    IReadOnlyList<string> Paths,
    bool PathsTruncated,
    string? ReadmePath,
    string? Readme,
    int? Releases,
    bool FilesRead = true,
    bool ReadmeRead = true)
{
    public string FullName => $"{Owner}/{Name}";
}
