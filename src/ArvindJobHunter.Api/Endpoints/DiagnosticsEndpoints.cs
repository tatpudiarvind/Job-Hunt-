using System.Globalization;
using ArvindJobHunter.Api.Diagnostics;

namespace ArvindJobHunter.Api.Endpoints;

public static class DiagnosticsEndpoints
{
    public static IEndpointRouteBuilder MapDiagnosticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/diagnostics").WithTags("Diagnostics").RequireAuthorization();

        // The setup check: the data folder, the data files, the Worker, the AI provider's settings and the follow-up
        // task. No call is made to the AI provider, and nothing is sent anywhere.
        group.MapGet("", (DiagnosticsService diagnostics, CancellationToken ct) => diagnostics.CheckAsync(ct));

        // The same, with the settings without secrets and the last lines of the log with secrets taken out, as a file
        // for the user to read and, if they choose, to share.
        group.MapGet("/bundle", async Task<IResult> (DiagnosticsService diagnostics, CancellationToken ct) =>
            Results.File(await diagnostics.BundleAsync(ct), "application/json",
                $"jobhunter-diagnostics-{DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.json"));

        return endpoints;
    }
}
