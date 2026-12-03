namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// A review of public GitHub repositories (plan 4.5): a scorecard of each repository by fixed rules, the order to pin
/// them in, and the skills the code evidences. Each skill is only proposed: it becomes a fact when the user adds it,
/// and that fact is unverified until the user verifies it. Owning a repository does not prove that its owner wrote
/// every line, and little recent activity says nothing about skill.
/// </summary>
public sealed record PortfolioReview(
    Guid Id,
    DateTimeOffset CreatedAt,
    string? Username,
    IReadOnlyList<RepositoryReview> Repositories,
    IReadOnlyList<SkillProposal> Skills,
    IReadOnlyList<string> PinOrder,
    IReadOnlyList<string> Notes,
    int RulesVersion)
{
    /// <summary>Marks a proposal as added, with the unverified fact it became.</summary>
    public PortfolioReview WithSkillAdded(string proposalId, Guid factId) =>
        this with
        {
            Skills = Skills.Select(skill => skill.Id == proposalId ? skill with { Status = SkillProposal.Added, FactId = factId } : skill).ToList()
        };
}

/// <summary>
/// One repository as the review saw it, with each check (<see cref="RepositoryCheck"/>) and its evidence. <see cref="Score"/>
/// is the share of the checks that could be made that it meets, out of 100.
/// </summary>
public sealed record RepositoryReview(
    string FullName,
    string Url,
    string? DefaultBranch,
    string? Description,
    string? Homepage,
    IReadOnlyList<string> Topics,
    bool IsFork,
    bool IsArchived,
    DateTimeOffset? PushedAt,
    IReadOnlyList<LanguageShare> Languages,
    IReadOnlyList<RepositoryCheck> Checks,
    int Score,
    IReadOnlyList<string> Gaps)
{
    /// <summary>Whether every check could be made: only then can its score be compared with another repository's.</summary>
    public bool IsComplete() => Checks.All(check => check.Passed is not null);
}

public sealed record LanguageShare(string Language, int Percent);

/// <summary>
/// One rule of the scorecard: whether the repository meets it, and the path, address or text that shows it.
/// <see cref="Passed"/> is null when the check could not be made, because GitHub did not answer for the part it needs.
/// </summary>
public sealed record RepositoryCheck(string Key, string Label, bool? Passed, string? Evidence);

/// <summary>
/// A skill the repositories evidence, with where. <see cref="Status"/> is PROPOSED, ADDED (the user added it as an
/// unverified fact, <see cref="FactId"/>), VERIFIED (already a verified fact) or ON_PROFILE (already a fact, unverified).
/// </summary>
public sealed record SkillProposal(string Id, string Name, IReadOnlyList<SkillEvidence> Evidence, string Status, Guid? FactId = null)
{
    public const string Proposed = "PROPOSED";
    public const string Added = "ADDED";
    public const string Verified = "VERIFIED";
    public const string OnProfile = "ON_PROFILE";
}

/// <summary>Where a skill shows: the repository, its address, and what shows it ("C#: 62% of the code", or a file path).</summary>
public sealed record SkillEvidence(string Repository, string Url, string What, string? Path);
