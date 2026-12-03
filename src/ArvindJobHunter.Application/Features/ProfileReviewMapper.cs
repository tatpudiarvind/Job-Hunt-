using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

public static class ProfileReviewMapper
{
    /// <summary>
    /// The review as the API returns it. Each supporting fact is named as it is now, and says whether it is still
    /// verified: a fact can be withdrawn after the review, and the page then says so beside the suggestion.
    /// </summary>
    public static ProfileReviewResponse ToResponse(this ProfileReview review, IReadOnlyList<CandidateFact> facts)
    {
        var byId = facts.ToDictionary(fact => fact.Id);
        var profile = review.Profile ?? new LinkedInProfileText(null, null, null, [], null);
        return new ProfileReviewResponse(
            review.Id,
            review.CreatedAt,
            review.Origin,
            review.OriginReference,
            review.OverallScore(),
            new LinkedInSectionsResponse(profile.Headline, profile.About, profile.Experience, profile.Skills ?? [], profile.Featured),
            review.TargetRoles ?? [],
            (review.Scores ?? []).Select(score => new SectionScoreResponse(score.Section, score.Points, score.MaxPoints, score.Findings ?? [])).ToList(),
            (review.Suggestions ?? []).Select(suggestion => new ProfileSuggestionResponse(
                suggestion.Id,
                suggestion.Section,
                suggestion.Kind,
                suggestion.Existing,
                suggestion.Suggested,
                (suggestion.SupportingFactIds ?? []).Select(id => byId.TryGetValue(id, out var fact)
                    ? new SupportingFactResponse(id, fact.Name, fact.IsTrusted())
                    : new SupportingFactResponse(id, null, false)).ToList(),
                suggestion.SupportingText ?? [],
                suggestion.Reason,
                suggestion.DraftedBy,
                suggestion.Status,
                suggestion.DecidedAt)).ToList(),
            review.Notes ?? [],
            review.RulesVersion,
            review.LlmProvider,
            review.LlmModel);
    }

    public static ProfileReviewSummaryResponse ToSummary(this ProfileReview review) =>
        new(review.Id, review.CreatedAt, review.Origin, review.OverallScore(), (review.Suggestions ?? []).Count,
            (review.Suggestions ?? []).Count(suggestion => suggestion.Status == ProfileSuggestion.Accepted));
}
