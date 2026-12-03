using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;

namespace ArvindJobHunter.Api.Endpoints;

public static class ResumeImportEndpoints
{
    public static IEndpointRouteBuilder MapResumeImportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/candidate-profile/import").WithTags("Resume Import").RequireAuthorization();

        // Reads the master resume and reports what it would add. Facts, profile and preferences are not changed.
        // With builtInRulesOnly=true the resume is read on this computer even when a language model is configured.
        group.MapPost("/preview", async Task<IResult> (bool? builtInRulesOnly, ClaimsPrincipal user, IRuntimeSettingsProvider settings, ResumeAnalysisService analysis, AuditService audit, CancellationToken ct) =>
        {
            var current = await settings.GetAsync(ct);
            try
            {
                var preview = await analysis.PreviewAsync(current.MasterResumePath, builtInRulesOnly == true, ct);
                // The audit trail says who read the resume and whether its text left this computer.
                var readBy = preview.LlmProvider is not null ? $"{preview.LlmProvider} {preview.LlmModel}"
                    : preview.LlmAskedWithoutResult ? $"built-in rules, after {current.LlmDisplayName} gave no usable answer (the resume text was sent to it, or an attempt was made)"
                    : builtInRulesOnly == true ? "built-in rules on this computer, without asking an AI provider"
                    : "built-in rules";
                await audit.RecordAsync(user.UserId(), "RESUME_IMPORT_PREVIEWED", "ResumeImport", preview.PreviewId.ToString(), "SUCCESS",
                    $"{preview.DocumentName}: {preview.Items.Count} item(s) proposed, read by {readBy}; nothing saved", ct);
                return Results.Ok(preview);
            }
            catch (ResumeImportUnavailableException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Resume import is not available");
            }
        });

        // Saves only what the request lists. Every fact it stores is unverified.
        group.MapPost("/confirm", async Task<IResult> (ConfirmResumeImportRequest request, ClaimsPrincipal user, ResumeAnalysisService analysis, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await analysis.ConfirmAsync(request, user.UserId(), ct));
            }
            catch (ResumeImportUnavailableException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Resume import is not available");
            }
            catch (ResumeImportSelectionException ex)
            {
                // The detail carries the reason, so a client that shows only the problem summary still explains it.
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["import"] = [ex.Message] }, detail: ex.Message);
            }
        });

        return endpoints;
    }
}
