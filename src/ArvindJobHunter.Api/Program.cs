using System.Threading.RateLimiting;
using ArvindJobHunter.Agents;
using ArvindJobHunter.Agents.Llm;
using ArvindJobHunter.Api;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Api.Endpoints;
using ArvindJobHunter.Application;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Infrastructure;
using ArvindJobHunter.Infrastructure.Google;
using ArvindJobHunter.Infrastructure.Persistence;
using ArvindJobHunter.Infrastructure.Resume;
using ArvindJobHunter.Logging;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// The API serves one person on this computer. A request that names any other host is refused before anything else
// runs, which is what stops a web page from reaching the API through a domain re-pointed at 127.0.0.1 (DNS
// rebinding). appsettings.json sets the same list. This keeps it when the setting is missing or names no host, at
// the start and when the file is edited while the API runs; without it the framework would then answer every host.
// To be reachable under another name, list that name in AllowedHosts.
const string LoopbackHosts = "localhost;127.0.0.1;[::1]";
builder.Services.PostConfigure<HostFilteringOptions>(options =>
{
    if (HostNames(builder.Configuration["AllowedHosts"]).Length == 0) options.AllowedHosts = HostNames(LoopbackHosts);
});

var dataDirectory = Path.GetFullPath(builder.Configuration["Storage:DataDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "data"));
var webBaseUrl = builder.Configuration["Web:BaseUrl"] ?? "http://localhost:4200";
var appSettingsPath = Path.Combine(builder.Environment.ContentRootPath, "appsettings.json");

// Human-readable Markdown log (one file per day) next to the data it describes; Logging:MarkdownFile overrides these defaults.
builder.Logging.AddMarkdownFile(options =>
{
    options.Directory = Path.Combine(dataDirectory, "logs");
    options.FileNamePrefix = "jobhunter-api";
    options.Title = "Job Hunter API";
});

var defaultSettings = new RuntimeSettings
{
    Mode = Enum.TryParse<ExecutionMode>(builder.Configuration["Runtime:Mode"], true, out var mode) ? mode : ExecutionMode.DEMO,
    LlmProvider = builder.Configuration["Runtime:LlmProvider"] ?? "Demo",
    LlmDisplayName = builder.Configuration["Runtime:LlmDisplayName"] ?? builder.Configuration["Runtime:LlmProvider"] ?? "Demo",
    LlmBaseUrl = builder.Configuration["Runtime:LlmBaseUrl"] ?? builder.Configuration["OpenAI:BaseUrl"] ?? "https://api.openai.com/v1/",
    LlmApiKey = builder.Configuration["Runtime:LlmApiKey"] ?? builder.Configuration["OpenAI:ApiKey"] ?? "",
    LlmModel = builder.Configuration["Runtime:LlmModel"] ?? builder.Configuration["OpenAI:Model"] ?? "gpt-4o-mini",
    MasterResumePath = builder.Configuration["Runtime:MasterResumePath"] ?? "",
    QualificationThreshold = int.TryParse(builder.Configuration["Runtime:QualificationThreshold"], out var threshold) ? threshold : 60,
    ApprovalTtlHours = int.TryParse(builder.Configuration["Runtime:ApprovalTtlHours"], out var ttl) ? ttl : 24
};

builder.Services.AddProblemDetails();
// Malformed requests (e.g. a missing required query parameter) are client errors: answer 400, not 500, in every environment.
builder.Services.AddExceptionHandler(options => options.StatusCodeSelector = exception =>
    exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError);
// The roles and countries a search starts from are configuration (Discovery:Defaults), not rules of the application.
// So are changes to the built-in country conventions (CountryGuidance:Countries).
builder.Services.AddApplication(DiscoveryConfiguration.ReadDefaults(builder.Configuration), CountryGuidanceConfiguration.Read(builder.Configuration));
builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(dataDirectory, defaultSettings, appSettingsPath, new GoogleOAuthConfiguration(
    builder.Configuration["Google:ClientId"] ?? "",
    builder.Configuration["Google:ClientSecret"] ?? "",
    builder.Configuration["Google:RedirectUri"] ?? "http://localhost:5228/api/integrations/google/callback"),
new WorkerOptions
{ 
    BaseUrl = builder.Configuration["Worker:BaseUrl"] ?? "",
    SharedSecret = builder.Configuration["Worker:SharedSecret"] ?? ""
},
// Which careers boards the job sources ask is configuration as well (Discovery:Greenhouse:Boards, Discovery:Lever:Accounts).
DiscoveryConfiguration.ReadSources(builder.Configuration));
builder.Services.AddAgents(new OpenAiOptions
{
    ApiKey = builder.Configuration["OpenAI:ApiKey"] ?? builder.Configuration["Runtime:LlmApiKey"] ?? "",
    Model = builder.Configuration["OpenAI:Model"] ?? builder.Configuration["Runtime:LlmModel"] ?? "gpt-4o-mini",
    BaseUrl = builder.Configuration["OpenAI:BaseUrl"] ?? builder.Configuration["Runtime:LlmBaseUrl"] ?? "https://api.openai.com/v1/",
    DisplayName = builder.Configuration["Runtime:LlmDisplayName"] ?? "OpenAI"
},
// How long a call to the AI provider may take, and how often a failure that may pass is tried again (Llm:*).
new LlmCallOptions
{
    MaxRetries = Math.Clamp(builder.Configuration.GetValue("Llm:MaxRetries", 2), 0, 5),
    AttemptTimeout = TimeSpan.FromSeconds(Math.Clamp(builder.Configuration.GetValue("Llm:AttemptTimeoutSeconds", 100), 5, 600)),
    CallTimeout = TimeSpan.FromSeconds(Math.Clamp(builder.Configuration.GetValue("Llm:CallTimeoutSeconds", 120), 5, 1800))
});
// Proposes follow-up drafts for due reminders (FollowUps:ProposeDrafts, FollowUps:CheckEveryMinutes). Drafts only:
// nothing is sent or put up for approval. Its status is what the setup check reports.
builder.Services.AddSingleton<FollowUpTaskStatus>();
builder.Services.AddHostedService<FollowUpProposalHostedService>();
builder.Services.AddSingleton(new ArvindJobHunter.Api.Diagnostics.DiagnosticsOptions(dataDirectory));
builder.Services.AddScoped<ArvindJobHunter.Api.Diagnostics.DiagnosticsService>();
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("ArvindJobHunter")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "keys")));
if (OperatingSystem.IsWindows())
{
    dataProtection.ProtectKeysWithDpapi();
}

builder.Services.AddAuthentication(LocalTokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, LocalTokenAuthenticationHandler>(LocalTokenAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("client-logs", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
    options.OnRejected = (context, _) =>
    {
        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ArvindJobHunter.Api.RateLimiting")
            .LogWarning("Rate limit exceeded for {Method} {Path} from {RemoteIp}", context.HttpContext.Request.Method, context.HttpContext.Request.Path, context.HttpContext.Connection.RemoteIpAddress);
        return ValueTask.CompletedTask;
    };
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(webBaseUrl)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders(Correlation.HeaderName)));

var app = builder.Build();
app.LogUnhandledExceptions("ArvindJobHunter.Api");

// Said at every start, and again when the setting is changed while the API runs.
var hostFiltering = app.Services.GetRequiredService<IOptionsMonitor<HostFilteringOptions>>();
WarnWhenEveryHostIsAnswered(hostFiltering.CurrentValue);
hostFiltering.OnChange(WarnWhenEveryHostIsAnswered);

// First, so every request (including ones turned into 500s by the exception handler) gets one log line and a correlation id.
app.UseMarkdownRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
// Before the rate limiter, so that a request from a page on another site is not counted against the owner.
app.UseOwnWebAppOnly(webBaseUrl);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Anonymous, and says only that the API answers. The setup check (GET /api/diagnostics) is for the signed-in user.
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapAuthEndpoints();
app.MapCandidateProfileEndpoints();
app.MapCandidateFactEndpoints();
app.MapProfileReviewEndpoints();
app.MapPortfolioReviewEndpoints();
app.MapResumeImportEndpoints();
app.MapJobEndpoints();
app.MapApprovalEndpoints();
app.MapApplicationEndpoints();
app.MapAnalyticsEndpoints();
app.MapLlmUsageEndpoints();
app.MapDiagnosticsEndpoints();
app.MapSubmissionEndpoints(dataDirectory);
app.MapResumeEndpoints();
app.MapEmailEndpoints();
app.MapReadModelEndpoints(dataDirectory);
app.MapClientLogEndpoints();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

await ResetFactsVerifiedWithoutTheUserAsync(app.Services);
await LogStartupSummaryAsync(app.Services, dataDirectory);

app.Run();

// Earlier versions marked every fact read from a resume as verified without asking. Those facts are put back to
// unverified before the first request is served; facts the user verified or typed in are left alone.
// A failure here does not stop the application: a document fact whose verification names no user is not used in any
// case (CandidateFact.IsTrusted), so the only loss is that the stored data is tidied up at a later start.
static async Task ResetFactsVerifiedWithoutTheUserAsync(IServiceProvider services)
{
    await using var scope = services.CreateAsyncScope();
    try
    {
        await scope.ServiceProvider.GetRequiredService<AutoVerifiedFactMigration>().RunAsync(LocalUser.Id, CancellationToken.None);
    }
    catch (Exception ex)
    {
        services.GetRequiredService<ILoggerFactory>().CreateLogger("ArvindJobHunter.Api.Startup")
            .LogError(ex, "The candidate facts could not be checked for verification the user never gave. Such facts stay unused and show as needing review; the check runs again at the next start");
    }
}

static async Task LogStartupSummaryAsync(IServiceProvider services, string dataDirectory)
{
    var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("ArvindJobHunter.Api.Startup");
    var environment = services.GetRequiredService<IHostEnvironment>();
    var settings = await services.GetRequiredService<IRuntimeSettingsProvider>().GetAsync(CancellationToken.None);
    var google = await services.GetRequiredService<IGoogleOAuthSettingsProvider>().GetAsync(CancellationToken.None);
    var worker = services.GetRequiredService<WorkerOptions>();

    logger.LogInformation("Job Hunter API ready in {Environment}. Data directory: {DataDirectory}. Markdown logs: {LogDirectory}",
        environment.EnvironmentName, dataDirectory, services.GetMarkdownLogger()?.LogDirectory ?? "(disabled)");
    logger.LogInformation("Runtime settings: {Settings}{MasterResumeState}", JsonRuntimeSettingsProvider.Describe(settings),
        string.IsNullOrWhiteSpace(settings.MasterResumePath) || File.Exists(settings.MasterResumePath) ? "" : " (master resume file not found!)");
    logger.LogInformation("Integrations: Google OAuth {GoogleState}; resume worker {WorkerState}",
        string.IsNullOrWhiteSpace(google.ClientId) || string.IsNullOrWhiteSpace(google.ClientSecret) ? "not configured" : "configured",
        worker.Enabled ? $"enabled at {worker.BaseUrl}" : "disabled (Open XML runs in-process)");
    if (settings.Mode == ExecutionMode.LIVE)
    {
        logger.LogWarning("LIVE mode is active: executing an approved action writes real resume files and uses Gmail");
    }

    var countries = services.GetRequiredService<CountryGuidance>();
    if (countries.Configured.Count > 0)
        logger.LogInformation("Country conventions changed by configuration: {Countries}", string.Join(", ", countries.Configured.Order(StringComparer.Ordinal)));
    if (countries.Unknown.Count > 0)
        logger.LogWarning("CountryGuidance:Countries names what is not a country the app has conventions for, so nothing there is used: {Names}", string.Join(", ", countries.Unknown));
}

// The entries of an AllowedHosts value: names separated by semicolons.
static string[] HostNames(string? value) => (value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

// Each of these three entries stands for every host, so one of them switches the check off.
void WarnWhenEveryHostIsAnswered(HostFilteringOptions options)
{
    if (options.AllowedHosts is { } hosts && hosts.Any(host => host.Trim() is "*" or "0.0.0.0" or "[::]"))
    {
        app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ArvindJobHunter.Api.Startup")
            .LogWarning("AllowedHosts is \"{AllowedHosts}\", which stands for every host: the API answers requests that name any host, so a web page can reach it through a domain re-pointed at this computer. Use {LoopbackHosts} unless the API must be reachable under another name",
                string.Join(';', hosts), LoopbackHosts);
    }
}

public partial class Program;
