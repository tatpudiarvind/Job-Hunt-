using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Api.Endpoints;

/// <summary>
/// The LinkedIn review (plan 4.4). The user supplies the text, by pasting it or by uploading LinkedIn's own export;
/// nothing here signs in to LinkedIn, reads it or changes it.
/// </summary>
public static class ProfileReviewEndpoints
{
    public static IEndpointRouteBuilder MapProfileReviewEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/profile-reviews").WithTags("Profile Reviews").RequireAuthorization();

        group.MapGet("", async (LinkedInProfileReviewService service, CancellationToken ct) =>
            (await service.ListAsync(ct)).Select(review => review.ToSummary()).ToList());

        group.MapGet("/{id:guid}", async Task<IResult> (Guid id, LinkedInProfileReviewService service, CandidateFactService facts, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } review ? Results.Ok(review.ToResponse(await facts.ListAsync(ct))) : Results.NotFound());

        group.MapPost("", async Task<IResult> (LinkedInReviewRequest request, ClaimsPrincipal user, LinkedInProfileReviewService service, CandidateFactService facts, CancellationToken ct) =>
        {
            var text = new LinkedInProfileText(request.Headline, request.About, request.Experience, LinkedInProfileReviewService.SplitSkills(request.Skills), request.Featured);
            var fileName = string.IsNullOrWhiteSpace(request.ExportFileName) ? null : Path.GetFileName(request.ExportFileName.Trim());
            try
            {
                var review = await service.ReviewAsync(text, request.TargetRoles, request.DraftWithAi,
                    fileName is null ? ProfileReview.Pasted : ProfileReview.LinkedInExport, fileName is { Length: > 200 } ? fileName[..200] : fileName, user.UserId(), ct);
                return Results.Ok(review.ToResponse(await facts.ListAsync(ct)));
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = [ex.Message] }, detail: ex.Message);
            }
        });

        // Reads LinkedIn's export in memory and returns the sections for the user to check. Nothing is stored.
        group.MapPost("/linkedin-export", async Task<IResult> (HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType || request.Form.Files.Count != 1)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["Upload exactly one .zip file: the archive LinkedIn sends you."] });
            var file = request.Form.Files[0];
            if (!file.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["LinkedIn's export is a .zip archive. Upload it as LinkedIn sends it."] });
            if (file.Length is <= 0 or > LinkedInExportReader.MaxArchiveBytes)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [$"The archive must be between 1 byte and {LinkedInExportReader.MaxArchiveBytes / (1024 * 1024)} MB."] });

            try
            {
                using var buffer = new MemoryStream();
                await using (var stream = file.OpenReadStream()) await stream.CopyToAsync(buffer, ct);
                buffer.Position = 0;
                var content = LinkedInExportReader.Read(buffer);
                var profile = content.Profile;
                return Results.Ok(new LinkedInExportResponse(Path.GetFileName(file.FileName), profile.Headline, profile.About, profile.Experience,
                    profile.Skills.Count == 0 ? null : string.Join('\n', profile.Skills), profile.Featured, content.Notes));
            }
            catch (LinkedInExportException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [ex.Message] }, detail: ex.Message);
            }
        });

        group.MapPost("/{id:guid}/suggestions/{suggestionId}/decision", async Task<IResult> (Guid id, string suggestionId, ProfileSuggestionDecisionRequest request, ClaimsPrincipal user,
            LinkedInProfileReviewService service, CandidateFactService facts, CancellationToken ct) =>
        {
            try
            {
                return await service.DecideAsync(id, suggestionId, request.Status, user.UserId(), ct) is { } review
                    ? Results.Ok(review.ToResponse(await facts.ListAsync(ct)))
                    : Results.NotFound();
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = [ex.Message] }, detail: ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
            }
        });

        group.MapDelete("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal user, LinkedInProfileReviewService service, CancellationToken ct) =>
            await service.DeleteAsync(id, user.UserId(), ct) ? Results.NoContent() : Results.NotFound());

        return endpoints;
    }
}
