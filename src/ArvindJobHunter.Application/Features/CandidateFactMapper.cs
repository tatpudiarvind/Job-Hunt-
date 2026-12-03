using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Application.Features;

public static class CandidateFactMapper
{
    /// <summary>
    /// The API reports whether a fact is in use (<see cref="CandidateFact.IsTrusted"/>), so a document fact that is
    /// marked verified without a user shows as unverified and needing review, exactly as the application treats it.
    /// </summary>
    public static CandidateFactResponse ToResponse(this CandidateFact fact)
    {
        var trusted = fact.IsTrusted();
        return new CandidateFactResponse(
            fact.Id,
            fact.FactType,
            fact.Name,
            fact.Value,
            fact.SourceType,
            fact.SourceReference,
            trusted,
            trusted ? fact.VerifiedAt : null,
            fact.CreatedAt,
            fact.UpdatedAt,
            fact.NeedsReview(),
            fact.Provenance.Select(ToResponse).ToList());
    }

    public static FactProvenanceResponse ToResponse(this FactProvenance source) => new(
        source.DocumentName,
        source.DocumentHash,
        source.Section,
        source.Paragraph,
        source.Excerpt,
        source.Method,
        source.LlmProvider,
        source.LlmModel,
        source.ImportedAt,
        source.LlmPrompt);
}
