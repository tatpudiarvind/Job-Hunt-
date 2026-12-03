using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

public static class PortfolioReviewMapper
{
    public static PortfolioReviewResponse ToResponse(this PortfolioReview review) =>
        new(review.Id,
            review.CreatedAt,
            review.Username,
            (review.Repositories ?? []).Select(repo => new RepositoryReviewResponse(repo.FullName, repo.Url, repo.DefaultBranch, repo.Description, repo.Homepage, repo.Topics ?? [],
                repo.IsFork, repo.IsArchived, repo.PushedAt,
                (repo.Languages ?? []).Select(language => new LanguageShareResponse(language.Language, language.Percent)).ToList(),
                (repo.Checks ?? []).Select(check => new RepositoryCheckResponse(check.Key, check.Label, check.Passed, check.Evidence)).ToList(),
                repo.Score, repo.Gaps ?? [])).ToList(),
            (review.Skills ?? []).Select(skill => new SkillProposalResponse(skill.Id, skill.Name,
                (skill.Evidence ?? []).Select(e => new SkillEvidenceResponse(e.Repository, e.Url, e.What, e.Path)).ToList(), skill.Status, skill.FactId)).ToList(),
            review.PinOrder ?? [],
            review.Notes ?? [],
            review.RulesVersion);

    public static PortfolioReviewSummaryResponse ToSummary(this PortfolioReview review) =>
        new(review.Id, review.CreatedAt, review.Username, (review.Repositories ?? []).Count, (review.Skills ?? []).Count(skill => skill.Status == SkillProposal.Proposed));
}
