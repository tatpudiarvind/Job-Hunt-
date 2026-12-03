using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;

namespace ArvindJobHunter.Api.Endpoints;

public static class ResumeAndEmailEndpoints
{
    public static IEndpointRouteBuilder MapResumeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/resumes").WithTags("Resumes").RequireAuthorization();

        group.MapGet("", (ResumeService service, CancellationToken ct) => service.ListAsync(ct));

        group.MapGet("/{id:guid}", async Task<IResult> (Guid id, ResumeService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } version ? Results.Ok(version) : Results.NotFound());

        group.MapGet("/{id:guid}/preview", async Task<IResult> (Guid id, ResumeService service, CancellationToken ct) =>
        {
            try
            {
                return await service.PreviewAsync(id, ct) is { } preview ? Results.Ok(preview) : Results.NotFound();
            }
            catch (FileNotFoundException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }
        });

        group.MapPost("/{id:guid}/request-approval", async Task<IResult> (Guid id, ClaimsPrincipal user, ResumeService service, CancellationToken ct) =>
        {
            try { return await service.RequestApprovalAsync(id, user.UserId(), ct) is { } approval ? Results.Ok(approval) : Results.NotFound(); }
            catch (ApprovalViolationException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Approval not requested"); }
        });

        // The user's decision on one proposed change. Only accepted changes are put up for approval and written.
        group.MapPost("/{id:guid}/changes/{changeId}/decision", async Task<IResult> (Guid id, string changeId, ResumeChangeDecisionRequest request, ClaimsPrincipal user,
            ResumeService service, CancellationToken ct) =>
        {
            try { return await service.DecideAsync(id, changeId, request.Status, user.UserId(), ct) is { } version ? Results.Ok(version) : Results.NotFound(); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = [ex.Message] }, detail: ex.Message); }
            catch (ApprovalViolationException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Change not accepted"); }
            catch (InvalidOperationException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict); }
        });

        group.MapPut("/{id:guid}/template", async Task<IResult> (Guid id, SetResumeTemplateRequest request, ClaimsPrincipal user, ResumeService service, CancellationToken ct) =>
        {
            if (!Enum.TryParse<ArvindJobHunter.Domain.Entities.ResumeTemplateChoice>(request.Template, true, out var template))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["template"] = ["Use KeepMasterTemplate or CountryTemplate."] });
            try { return await service.SetTemplateAsync(id, template, user.UserId(), ct) is { } version ? Results.Ok(version) : Results.NotFound(); }
            catch (InvalidOperationException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict); }
        });

        // The master and the tailored copy side by side, with the outcome of each change and the estimate before and after.
        group.MapGet("/{id:guid}/review", async Task<IResult> (Guid id, ResumeReviewService service, CancellationToken ct) =>
        {
            try { return await service.ReviewAsync(id, ct) is { } review ? Results.Ok(review) : Results.NotFound(); }
            catch (ResumeUnavailableException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "No review"); }
        });

        return endpoints;
    }

    public static IEndpointRouteBuilder MapEmailEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/emails").WithTags("Emails").RequireAuthorization();

        group.MapGet("", (EmailDraftService service, CancellationToken ct) => service.ListAsync(ct));

        group.MapGet("/{id:guid}", async Task<IResult> (Guid id, EmailDraftService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } draft ? Results.Ok(draft) : Results.NotFound());

        group.MapPost("", async Task<IResult> (CreateEmailDraftRequest request, ClaimsPrincipal user, EmailDraftService service, CancellationToken ct) =>
        {
            try
            {
                var draft = await service.CreateAsync(request.JobId, request.Kind, request.To, request.Subject, request.Body, user.UserId(), ct);
                return Results.Created($"/api/emails/{draft.Id}", draft);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        group.MapPost("/{id:guid}/request-document-approval", async Task<IResult> (Guid id, Guid? resumeVersionId, ClaimsPrincipal user, EmailDraftService service, ResumeService resumes, ArvindJobHunter.Application.Abstractions.IRuntimeSettingsProvider settings, CancellationToken ct) =>
        {
            var template = resumeVersionId is { } rid && await resumes.GetAsync(rid, ct) is { } resume ? resume.OutputPath ?? resume.MasterPath : (await settings.GetAsync(ct)).MasterResumePath;
            try { return await service.RequestDocumentApprovalAsync(id, string.IsNullOrWhiteSpace(template) ? null : template, user.UserId(), ct) is { } approval ? Results.Ok(approval) : Results.NotFound(); }
            catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["kind"] = [ex.Message] }); }
        });

        group.MapPut("/{id:guid}", async Task<IResult> (Guid id, UpdateEmailDraftRequest request, ClaimsPrincipal user, EmailDraftService service, CancellationToken ct) =>
            await service.EditAsync(id, request.To, request.Subject, request.Body, user.UserId(), ct) is { } draft ? Results.Ok(draft) : Results.NotFound());

        group.MapPost("/{id:guid}/request-approval", async Task<IResult> (Guid id, bool send, ClaimsPrincipal user, EmailDraftService service, CancellationToken ct) =>
        {
            try
            {
                return await service.RequestApprovalAsync(id, send, user.UserId(), ct) is { } approval ? Results.Ok(approval) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["to"] = [ex.Message] });
            }
        });

        group.MapDelete("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal user, EmailDraftService service, CancellationToken ct) =>
            await service.DeleteAsync(id, user.UserId(), ct) ? Results.NoContent() : Results.NotFound());

        return endpoints;
    }
}
