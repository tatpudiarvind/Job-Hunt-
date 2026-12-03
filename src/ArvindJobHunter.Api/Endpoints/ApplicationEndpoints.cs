using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Api.Endpoints;

public static class ApplicationEndpoints
{
    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/applications").WithTags("Applications").RequireAuthorization();

        group.MapGet("", (ApplicationService service, CancellationToken ct) => service.ListAsync(ct));

        group.MapGet("/{id:guid}", async Task<IResult> (Guid id, ApplicationService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } application ? Results.Ok(application) : Results.NotFound());

        group.MapPost("/{id:guid}/transition", async Task<IResult> (Guid id, TransitionApplicationRequest request, ClaimsPrincipal user, ApplicationService service, CancellationToken ct) =>
        {
            if (!Enum.TryParse<ApplicationStatus>(request.Status, true, out var status))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = [$"Unknown status '{request.Status}'."] });
            }

            try
            {
                return await service.TransitionAsync(id, status, request.Reason ?? "Manual update", user.UserId(), ct) is { } updated ? Results.Ok(updated) : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Invalid transition");
            }
        });

        group.MapGet("/{id:guid}/review", async Task<IResult> (Guid id, ApplicationPackageService packages, CancellationToken ct) =>
            await packages.ReviewAsync(id, ct) is { } review ? Results.Ok(review) : Results.NotFound());

        group.MapGet("/{id:guid}/packages", (Guid id, ApplicationPackageService packages, CancellationToken ct) => packages.HistoryAsync(id, ct));

        group.MapPost("/{id:guid}/packages", async Task<IResult> (Guid id, ClaimsPrincipal user, ApplicationPackageService packages, CancellationToken ct) =>
        {
            try
            {
                return await packages.CreatePackageAsync(id, user.UserId(), ct) is { } package ? Results.Ok(package) : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Application package is not consistent");
            }
        });

        group.MapGet("/statuses", () => Enum.GetNames<ApplicationStatus>());

        // The moves the state machine allows from each status, the stages of the board, and the statuses the app also
        // sets by itself. The board reads the moves from here, so that it keeps no copy of the table.
        group.MapGet("/transitions", () => new ApplicationTransitionsResponse(
            Enum.GetValues<ApplicationStatus>().ToDictionary(status => status.ToString(),
                status => (IReadOnlyList<string>)JobApplication.NextStatuses(status).Select(next => next.ToString()).ToList()),
            ApplicationStage.All.Select(stage => new ApplicationStageResponse(stage.Key, stage.Label, stage.Statuses.Select(status => status.ToString()).ToList())).ToList(),
            ApplicationStage.SetByTheApp.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
            OutcomeReasons.Closing.Select(choice => new ReasonChoiceResponse(choice.Code, choice.Label)).ToList()));

        // Why a closed application closed, as the user says it. It records no move and changes no status.
        group.MapPut("/{id:guid}/closing-reason", async Task<IResult> (Guid id, ClosingReasonRequest request, ClaimsPrincipal user, ApplicationService service, CancellationToken ct) =>
        {
            try
            {
                return await service.SetClosingReasonAsync(id, request.ReasonCode, request.Note, user.UserId(), ct) is { } updated ? Results.Ok(updated) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { [ex.ParamName == "note" ? "note" : "reasonCode"] = [ex.Message.Split(" (Parameter")[0]] });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "The application is not closed");
            }
        });

        group.MapGet("/follow-ups/due", (ApplicationService service, CancellationToken ct) => service.DueFollowUpsAsync(ct));

        // The notes of offers, as the user enters them: nothing is converted or compared with a market.
        group.MapGet("/offers", (OfferNoteService offers, CancellationToken ct) => offers.ListAsync(ct));

        group.MapGet("/{id:guid}/offer", async Task<IResult> (Guid id, OfferNoteService offers, CancellationToken ct) =>
            await offers.GetAsync(id, ct) is { } note ? Results.Ok(note) : Results.NotFound());

        group.MapPut("/{id:guid}/offer", async Task<IResult> (Guid id, OfferNoteRequest request, ClaimsPrincipal user, OfferNoteService offers, CancellationToken ct) =>
        {
            try
            {
                return await offers.SaveAsync(id, request, user.UserId(), ct) is { } note ? Results.Ok(note) : Results.NotFound();
            }
            catch (OfferNoteInvalidException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>(ex.Problems));
            }
        });

        group.MapDelete("/{id:guid}/offer", async Task<IResult> (Guid id, ClaimsPrincipal user, OfferNoteService offers, CancellationToken ct) =>
            await offers.DeleteAsync(id, user.UserId(), ct) ? Results.NoContent() : Results.NotFound());

        // What happened to an application, put together from the records that exist; nothing is stored for it.
        group.MapGet("/{id:guid}/timeline", async Task<IResult> (Guid id, ApplicationTimelineService timeline, CancellationToken ct) =>
            await timeline.GetAsync(id, ct) is { } entries ? Results.Ok(entries) : Results.NotFound());

        group.MapPut("/{id:guid}/follow-up", async Task<IResult> (Guid id, ScheduleFollowUpRequest request, ClaimsPrincipal user, ApplicationService service, CancellationToken ct) =>
        {
            if (request.DueAt <= DateTimeOffset.UtcNow.AddMinutes(-1))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["dueAt"] = ["Follow-up time must be in the future."] });
            }

            return await service.ScheduleFollowUpAsync(id, request.DueAt, request.Note, user.UserId(), ct) is { } updated ? Results.Ok(updated) : Results.NotFound();
        });

        group.MapDelete("/{id:guid}/follow-up", async Task<IResult> (Guid id, ClaimsPrincipal user, ApplicationService service, CancellationToken ct) =>
            await service.ClearFollowUpAsync(id, user.UserId(), ct) is { } updated ? Results.Ok(updated) : Results.NotFound());

        group.MapPost("/{id:guid}/follow-up-email", async Task<IResult> (Guid id, ClaimsPrincipal user, FollowUpDraftService drafts, CancellationToken ct) =>
        {
            try { return await drafts.DraftAsync(id, user.UserId(), ct) is { } draft ? Results.Ok(draft) : Results.NotFound(); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        return endpoints;
    }

    public sealed record ScheduleFollowUpRequest(DateTimeOffset DueAt, string? Note);
}
