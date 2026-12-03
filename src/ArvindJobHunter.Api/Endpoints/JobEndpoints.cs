using System.Security.Claims;
using ArvindJobHunter.Agents;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain.Entities;

namespace ArvindJobHunter.Api.Endpoints;

public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/jobs").WithTags("Jobs").RequireAuthorization();

        // Every job is returned, with what it says about sponsorship. Which ones to show is the page's filter, so that
        // a job the user added is never missing from the list. "all" was needed before that and is still accepted.
        group.MapGet("", async (bool? all, JobService service, CancellationToken ct) => await service.ListAsync(ct));

        group.MapGet("/skill-demand", (JobDiscoveryService discovery, CancellationToken ct) => discovery.SkillDemandAsync(ct));

        group.MapGet("/{id:guid}", async Task<IResult> (Guid id, JobService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } job ? Results.Ok(job) : Results.NotFound());

        group.MapPost("", async Task<IResult> (CreateJobRequest request, ClaimsPrincipal user, JobService service, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Company) || string.IsNullOrWhiteSpace(request.Description))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["job"] = ["Title, company, and description are required."] });
            }

            // The address is shown as a link, so nothing but a web address is taken for one.
            if (!string.IsNullOrWhiteSpace(request.Url) && !JobUrl.IsWebAddress(request.Url))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["url"] = [Job.InvalidUrlMessage] });
            }

            // A posting is one job. The one that is there already is named, so that the page can lead to it.
            if (await service.FindByAddressAsync(request.Url, ct) is { } same)
            {
                return Results.Problem(
                    $"You already have this posting as a job: {same.Title} at {same.Company}.",
                    statusCode: StatusCodes.Status409Conflict,
                    title: "This posting is one of your jobs already",
                    extensions: new Dictionary<string, object?> { ["existingJobId"] = same.Id });
            }

            var job = await service.CreateAsync(request.Title, request.Company, request.Location, request.Source, request.Url, request.Description, user.UserId(), ct);
            return Results.Created($"/api/jobs/{job.Id}", job);
        });

        group.MapPost("/import-preview", async Task<IResult> (ImportJobUrlRequest request, IJobPostingFetcher fetcher, CancellationToken ct) =>
        {
            if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["url"] = ["Enter a valid absolute URL."] });
            }

            try
            {
                return Results.Ok(await fetcher.FetchAsync(uri, ct));
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException)
            {
                return Results.BadRequest(new { error = $"Could not fetch the posting: {ex.Message}" });
            }
        });

        group.MapPost("/discover", async Task<IResult> (DiscoverJobsRequest? request, ClaimsPrincipal user, JobDiscoveryService service, CancellationToken ct) =>
        {
            try
            {
                var result = await service.DiscoverAsync(user.UserId(), request?.MaxResults ?? 20, ct, request?.AskAgain == true);
                return Results.Ok(result);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["maxResults"] = [ex.Message] });
            }
        });

        group.MapPost("/{id:guid}/analyze", async Task<IResult> (Guid id, ClaimsPrincipal user, AgentOrchestrator orchestrator, CancellationToken ct) =>
        {
            try
            {
                var result = await orchestrator.AnalyzeAndMatchAsync(id, user.UserId(), ct);
                return Results.Ok(new { result.Job, result.Run });
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (AgentRunFailedException ex) { return AgentFailed(ex); }
        });

        // Works the fit out again from the analysis that is stored, by fixed rules. No model is asked and nothing is sent.
        group.MapPost("/{id:guid}/score", async Task<IResult> (Guid id, ClaimsPrincipal user, AgentOrchestrator orchestrator, CancellationToken ct) =>
        {
            try
            {
                var result = await orchestrator.UpdateScoreAsync(id, user.UserId(), ct);
                return Results.Ok(new { result.Job, result.Run });
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (JobNotAnalysedException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Not analysed yet"); }
            catch (AgentRunFailedException ex) { return AgentFailed(ex); }
        });

        group.MapPost("/{id:guid}/prepare", async Task<IResult> (Guid id, ClaimsPrincipal user, AgentOrchestrator orchestrator, CancellationToken ct) =>
        {
            try
            {
                var result = await orchestrator.PrepareApplicationAsync(id, user.UserId(), ct);
                return Results.Ok(result);
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (AgentRunFailedException ex) { return AgentFailed(ex); }
        });

        group.MapPost("/{id:guid}/recruiter-email", async Task<IResult> (Guid id, RecruiterEmailRequest request, ClaimsPrincipal user, AgentOrchestrator orchestrator, JobService jobs,
            Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken ct) =>
        {
            try
            {
                var recipient = request.Recipient;
                if (string.IsNullOrWhiteSpace(recipient))
                {
                    var job = await jobs.GetAsync(id, ct);
                    if (job is null) return Results.NotFound();
                    if (job.Recruiter is not { IsUsable: true } contact)
                        return Results.ValidationProblem(new Dictionary<string, string[]> { ["recipient"] = ["No recruiter contact is recorded for this job. Add one you found yourself, or enter a recipient."] });
                    recipient = contact.Email!;
                }

                // The draft as before, and what was left out of the model's draft and why.
                var drafted = await orchestrator.DraftRecruiterEmailAsync(id, recipient, user.UserId(), ct);
                var body = System.Text.Json.JsonSerializer.SerializeToNode(drafted.Draft, json.Value.SerializerOptions)!.AsObject();
                body["notes"] = new System.Text.Json.Nodes.JsonArray(drafted.Notes.Select(note => (System.Text.Json.Nodes.JsonNode?)note).ToArray());
                return Results.Json(body, json.Value.SerializerOptions);
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (NoVerifiedFactsException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "No verified facts"); }
            catch (AgentRunFailedException ex) { return AgentFailed(ex); }
        });

        // An estimate by fixed rules of how much of the posting's wording the master resume, or a tailored version, covers.
        // Reads the resume on this computer; nothing is written and nothing is sent anywhere.
        group.MapGet("/{id:guid}/ats-estimate", async Task<IResult> (Guid id, Guid? resumeVersionId, AtsService ats, CancellationToken ct) =>
        {
            try { return Results.Ok(await ats.EstimateAsync(id, resumeVersionId, ct)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (ResumeUnavailableException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "No estimate"); }
        });

        group.MapPut("/{id:guid}/recruiter-contact", async Task<IResult> (Guid id, RecruiterContactRequest request, ClaimsPrincipal user, JobService service, CancellationToken ct) =>
        {
            if (!Enum.TryParse<RecruiterContactStatus>(request.Status, true, out var status))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = [$"Unknown status '{request.Status}'."] });
            try
            {
                return await service.SetRecruiterContactAsync(id, status, request.Name, request.Email, request.Source, user.UserId(), ct) is { } job ? Results.Ok(job) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { [ex.ParamName ?? "contact"] = [ex.Message.Split(" (Parameter")[0]] });
            }
        });

        group.MapGet("/{id:guid}/interview-prep", async Task<IResult> (Guid id, JobService service, InterviewPrepService prep, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } job ? Results.Ok(prep.Build(job)) : Results.NotFound());

        // Questions the posting may lead to, each with an outline made only of verified facts or marked as a gap; the
        // user's notes on them, and the user's interviews. Building sends nothing anywhere unless wordWithAi is set.
        group.MapGet("/{id:guid}/interview-plan", async Task<IResult> (Guid id, InterviewPlanService plans, CancellationToken ct) =>
            await plans.GetAsync(id, ct) is { } plan ? Results.Ok(plan) : Results.NotFound());

        group.MapPost("/{id:guid}/interview-plan", async Task<IResult> (Guid id, BuildInterviewPlanRequest? request, ClaimsPrincipal user, InterviewPlanService plans, CancellationToken ct) =>
        {
            try
            {
                return await plans.BuildAsync(id, request?.WordWithAi ?? false, user.UserId(), ct) is { } plan ? Results.Ok(plan) : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "The job was not analysed");
            }
        });

        group.MapPut("/{id:guid}/interview-plan/questions/{questionId}/notes", async Task<IResult> (Guid id, string questionId, InterviewQuestionNotesRequest request, ClaimsPrincipal user,
            InterviewPlanService plans, CancellationToken ct) =>
        {
            try
            {
                return await plans.SaveNotesAsync(id, questionId, request.Notes, user.UserId(), ct) is { } plan ? Results.Ok(plan) : Results.NotFound();
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["notes"] = [ex.Message.Split(" (Parameter")[0]] });
            }
        });

        group.MapPost("/{id:guid}/interview-plan/interviews", (Guid id, InterviewRequest request, ClaimsPrincipal user, InterviewPlanService plans, CancellationToken ct) =>
            SaveInterviewAsync(plans, id, null, request, user, ct));

        group.MapPut("/{id:guid}/interview-plan/interviews/{interviewId:guid}", (Guid id, Guid interviewId, InterviewRequest request, ClaimsPrincipal user, InterviewPlanService plans, CancellationToken ct) =>
            SaveInterviewAsync(plans, id, interviewId, request, user, ct));

        group.MapDelete("/{id:guid}/interview-plan/interviews/{interviewId:guid}", async Task<IResult> (Guid id, Guid interviewId, ClaimsPrincipal user, InterviewPlanService plans, CancellationToken ct) =>
            await plans.DeleteInterviewAsync(id, interviewId, user.UserId(), ct) is { } plan ? Results.Ok(plan) : Results.NotFound());

        group.MapPut("/{id:guid}/country", async Task<IResult> (Guid id, SetJobCountryRequest request, ClaimsPrincipal user, JobService service, CancellationToken ct) =>
            await service.SetCountryAsync(id, request.CountryCode, user.UserId(), ct) is { } job ? Results.Ok(job) : Results.NotFound());

        // The user's own reading of what the posting says about sponsorship. Without a status, the posting's own words count again.
        group.MapPut("/{id:guid}/sponsorship", async Task<IResult> (Guid id, SetSponsorshipRequest request, ClaimsPrincipal user, JobService service, CancellationToken ct) =>
        {
            SponsorshipStatus? status = null;
            // Only a request without a status goes back to what the posting says. An empty one is a mistake, not a wish.
            if (request.Status is not null)
            {
                // A name only: a number would also parse, and the two names of earlier versions cannot be chosen.
                var name = request.Status.Trim();
                if (!Enum.GetNames<SponsorshipStatus>().Contains(name, StringComparer.OrdinalIgnoreCase)
                    || !Enum.TryParse<SponsorshipStatus>(name, true, out var chosen) || !chosen.IsCurrent())
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = [$"Unknown status '{request.Status}'. Use EXPLICITLY_AVAILABLE, POSSIBLE_OR_CONSIDERED, EXPLICITLY_NOT_AVAILABLE, NOT_MENTIONED or UNKNOWN, or leave it out to go back to what the posting says."] });
                status = chosen;
            }

            if (request.Note is { Length: > SponsorshipEvidence.MaxNoteLength })
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = [$"A note has at most {SponsorshipEvidence.MaxNoteLength} characters."] });
            // A note says how the user knows their status. Without a status there is nothing for it to belong to, and it would be dropped.
            if (status is null && !string.IsNullOrWhiteSpace(request.Note))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = ["A note belongs to a status of your own. Send a status with it, or leave the note out."] });

            return await service.SetSponsorshipAsync(id, status, request.Note, user.UserId(), ct) is { } job ? Results.Ok(job) : Results.NotFound();
        });

        group.MapGet("/{id:guid}/country-profile", async Task<IResult> (Guid id, JobService service, CountryGuidance guidance, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } job ? Results.Ok(guidance.Get(job.ResolveCountryCode())) : Results.NotFound());

        // A reason is the user's to give or not: without a body the job is dismissed with none, as before.
        group.MapPost("/{id:guid}/dismiss", async Task<IResult> (Guid id, DismissJobRequest? request, ClaimsPrincipal user, JobService service, CancellationToken ct) =>
        {
            try
            {
                return await service.DismissAsync(id, user.UserId(), ct, request?.ReasonCode, request?.Note) is { } job ? Results.Ok(job) : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { [ex.ParamName == "note" ? "note" : "reasonCode"] = [ex.Message.Split(" (Parameter")[0]] });
            }
        });

        group.MapGet("/dismissal-reasons", () => OutcomeReasons.Dismissal.Select(choice => new ReasonChoiceResponse(choice.Code, choice.Label)).ToList());

        group.MapDelete("/{id:guid}", async Task<IResult> (Guid id, ClaimsPrincipal user, JobService service, CancellationToken ct) =>
            await service.DeleteAsync(id, user.UserId(), ct) ? Results.NoContent() : Results.NotFound());

        return endpoints;
    }

    private static async Task<IResult> SaveInterviewAsync(InterviewPlanService plans, Guid jobId, Guid? interviewId, InterviewRequest request, ClaimsPrincipal user, CancellationToken ct)
    {
        try
        {
            return await plans.SaveInterviewAsync(jobId, interviewId, request, user.UserId(), ct) is { } plan ? Results.Ok(plan) : Results.NotFound();
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ArgumentException ex)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { [ex.ParamName ?? "interview"] = [ex.Message.Split(" (Parameter")[0]] });
        }
    }

    /// <summary>The LLM or a tool failed (bad API key, timeout, unusable output). The failed run is recorded under Activity.</summary>
    private static IResult AgentFailed(AgentRunFailedException ex) =>
        // Not a failure of the model or of a tool: the job went away under the run.
        ex.InnerException is JobDeletedDuringRunException
            ? Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound, title: "Job not found",
                extensions: new Dictionary<string, object?> { ["runId"] = ex.RunId })
            : Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway, title: "Agent run failed",
                extensions: new Dictionary<string, object?> { ["runId"] = ex.RunId });

    public sealed record RecruiterEmailRequest(string? Recipient);
    public sealed record RecruiterContactRequest(string Status, string? Name, string? Email, string? Source);
    public sealed record ImportJobUrlRequest(string Url);
    /// <summary><c>AskAgain</c> asks every source anew, also one that answered the same search a short while ago.</summary>
    public sealed record DiscoverJobsRequest(int? MaxResults, bool? AskAgain = null);
}
