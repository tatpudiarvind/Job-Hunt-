using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;

namespace ArvindJobHunter.Api.Endpoints;

/// <summary>
/// The review of public GitHub repositories (plan 4.5). A skill it proposes becomes a fact only through the add route,
/// and that fact is unverified: the user verifies it on the Profile page like any other.
/// </summary>
public static class PortfolioReviewEndpoints
{
    public static IEndpointRouteBuilder MapPortfolioReviewEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/portfolio-reviews").WithTags("Portfolio Reviews").RequireAuthorization();

        group.MapGet("", async (PortfolioReviewService service, CancellationToken ct) =>
            (await service.ListAsync(ct)).Select(review => review.ToSummary()).ToList());

        group.MapGet("/{id:guid}", async Task<IResult> (Guid id, PortfolioReviewService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } review ? Results.Ok(review.ToResponse()) : Results.NotFound());

        group.MapPost("", async Task<IResult> (PortfolioReviewRequest request, ClaimsPrincipal user, PortfolioReviewService service, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok((await service.ReviewAsync(request.Username, request.Repositories, user.UserId(), ct)).ToResponse());
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["github"] = [ex.Message] }, detail: ex.Message);
            }
        });

        // The only way a proposed skill becomes a fact: unverified, with the repositories that show it as its sources.
        group.MapPost("/{id:guid}/skills/{proposalId}/add", async Task<IResult> (Guid id, string proposalId, ClaimsPrincipal user, PortfolioReviewService service, CancellationToken ct) =>
        {
            try
            {
                return await service.AddSkillAsync(id, proposalId, user.UserId(), ct) is { } added
                    ? Results.Ok(new { review = added.Review.ToResponse(), fact = added.Fact.ToResponse() })
                    : Results.NotFound();
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
            }
        });

        group.MapDelete("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal user, PortfolioReviewService service, CancellationToken ct) =>
            await service.DeleteAsync(id, user.UserId(), ct) ? Results.NoContent() : Results.NotFound());

        return endpoints;
    }
}
