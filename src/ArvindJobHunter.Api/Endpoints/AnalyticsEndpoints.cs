using ArvindJobHunter.Application.Features;

namespace ArvindJobHunter.Api.Endpoints;

public static class AnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapAnalyticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/analytics").WithTags("Analytics").RequireAuthorization();

        // Counted from the records on each request; nothing is stored for it and nothing leaves the machine.
        // The range is by the time a job was found: from, included, to, not included; the last 90 days by default.
        group.MapGet("", async Task<IResult> (DateTimeOffset? from, DateTimeOffset? to, AnalyticsService analytics, CancellationToken ct) =>
        {
            try { return Results.Ok(await analytics.GetAsync(from, to, ct)); }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["to"] = [ex.Message.Split(" (Parameter")[0]] });
            }
        });

        return endpoints;
    }
}
