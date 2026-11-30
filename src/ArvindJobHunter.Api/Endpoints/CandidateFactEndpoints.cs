using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;

namespace ArvindJobHunter.Api.Endpoints;

public static class CandidateFactEndpoints
{
    /// <summary>The longest name or value an edit may store: the length of the longest line a resume import stores as one fact.</summary>
    private const int MaxFactTextLength = 1000;

    public static IEndpointRouteBuilder MapCandidateFactEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/candidate-profile/facts").WithTags("Candidate Facts").RequireAuthorization();

        group.MapGet("", async (CandidateFactService service, CancellationToken ct) =>
            (await service.ListAsync(ct)).Select(fact => fact.ToResponse()).ToList());

        group.MapPost("", async Task<IResult> (CreateFactRequest request, ClaimsPrincipal user, CandidateFactService service, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.FactType) || string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Value))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fact"] = ["Fact type, name, and value are required."] });
            }

            return Results.Ok((await service.AddAsync(request.FactType, request.Name, request.Value, request.SourceReference, user.UserId(), ct)).ToResponse());
        });

        // Rewording a fact never verifies it: the new wording is unverified until the user verifies it.
        group.MapPut("/{id:guid}", async Task<IResult> (Guid id, UpdateFactRequest request, ClaimsPrincipal user, CandidateFactService service, CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Name)) errors["name"] = ["Name is required."];
            else if (request.Name.Trim().Length > MaxFactTextLength) errors["name"] = [$"Name must be at most {MaxFactTextLength} characters."];
            if (string.IsNullOrWhiteSpace(request.Value)) errors["value"] = ["Value is required."];
            else if (request.Value.Trim().Length > MaxFactTextLength) errors["value"] = [$"Value must be at most {MaxFactTextLength} characters."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            return await service.EditAsync(id, request.Name, request.Value, user.UserId(), ct) is { } fact ? Results.Ok(fact.ToResponse()) : Results.NotFound();
        });

        // The only two routes that change whether a fact is trusted. Both act for the signed-in user and are audited.
        group.MapPost("/{id:guid}/verify", async Task<IResult> (Guid id, ClaimsPrincipal user, CandidateFactService service, CancellationToken ct) =>
            await service.SetVerificationAsync(id, true, user.UserId(), ct) is { } fact ? Results.Ok(fact.ToResponse()) : Results.NotFound());

        group.MapPost("/{id:guid}/invalidate", async Task<IResult> (Guid id, ClaimsPrincipal user, CandidateFactService service, CancellationToken ct) =>
            await service.SetVerificationAsync(id, false, user.UserId(), ct) is { } fact ? Results.Ok(fact.ToResponse()) : Results.NotFound());

        group.MapDelete("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal user, CandidateFactService service, CancellationToken ct) =>
            await service.DeleteAsync(id, user.UserId(), ct) ? Results.NoContent() : Results.NotFound());

        group.MapGet("/similar", async (CandidateFactService service, CancellationToken ct) =>
            (await service.ListSimilarAsync(ct)).Select(pair => new SimilarFactsResponse(pair.First.Id, pair.Second.Id)).ToList());

        // The fact in the route keeps its wording and its verification: merging never verifies anything.
        group.MapPost("/{id:guid}/merge", async Task<IResult> (Guid id, MergeFactsRequest request, ClaimsPrincipal user, CandidateFactService service, CancellationToken ct) =>
        {
            try
            {
                return await service.MergeAsync(id, request.MergeFactId, user.UserId(), ct) is { } fact ? Results.Ok(fact.ToResponse()) : Results.NotFound();
            }
            catch (FactMergeException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["mergeFactId"] = [ex.Message] }, detail: ex.Message);
            }
        });

        return endpoints;
    }
}
