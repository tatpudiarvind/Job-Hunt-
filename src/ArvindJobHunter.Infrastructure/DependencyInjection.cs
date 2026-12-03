using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using ArvindJobHunter.Infrastructure.Google;
using ArvindJobHunter.Infrastructure.Jobs;
using ArvindJobHunter.Infrastructure.Persistence;
using ArvindJobHunter.Infrastructure.Resume;
using ArvindJobHunter.ResumeAutomation.Word;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Infrastructure;

public static class DependencyInjection
{
    private const string StoreLogCategory = "ArvindJobHunter.Infrastructure.Persistence.JsonFileStore";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string dataDirectory,
        RuntimeSettings defaultSettings,
        string appSettingsPath,
        GoogleOAuthConfiguration googleOptions,
        WorkerOptions? workerOptions = null,
        JobSourceOptions? jobSources = null)
    {
        services.AddSingleton<IJsonStore<List<AuditEvent>>>(sp => new JsonFileStore<List<AuditEvent>>(dataDirectory, "audit.json", null, StoreLogger(sp)));
        services.AddSingleton<IAuditStore, JsonAuditStore>();

        AddStore<CandidateProfileDocument>(services, dataDirectory, "candidate.json");
        AddStore<LocalAccountRecord>(services, dataDirectory, "account.json");
        AddStore<GoogleTokenDocument>(services, dataDirectory, "google-token.json");
        AddStore<GoogleOAuthSettingsDocument>(services, dataDirectory, "google-oauth.json");
        AddStore<SecretStoreDocument>(services, dataDirectory, "secrets.json");
        AddStore<RuntimeSettings>(services, dataDirectory, "settings.json");
        AddStore<JobSearchPreferences>(services, dataDirectory, "job-search-preferences.json");
        AddListRepository<CandidateFact>(services, dataDirectory, JsonCandidateFactBackup.FactsFileName, f => f.Id);
        services.AddSingleton<ICandidateFactBackup>(new JsonCandidateFactBackup(dataDirectory));
        AddListRepository<Job>(services, dataDirectory, "jobs.json", j => j.Id);
        AddListRepository<JobApplication>(services, dataDirectory, "applications.json", a => a.Id);
        AddListRepository<ApprovalRequest>(services, dataDirectory, "approvals.json", a => a.Id);
        AddListRepository<AgentRun>(services, dataDirectory, "agent-runs.json", r => r.Id);
        AddListRepository<ResumeVersion>(services, dataDirectory, "resumes.json", r => r.Id);
        AddListRepository<EmailDraft>(services, dataDirectory, "emails.json", e => e.Id);
        AddListRepository<ExecutionReceipt>(services, dataDirectory, "receipts.json", r => r.Id);
        AddListRepository<ApplicationPackage>(services, dataDirectory, "application-packages.json", p => p.Id);
        AddListRepository<SubmissionPackage>(services, dataDirectory, "submissions.json", s => s.Id);
        AddListRepository<ProfileReview>(services, dataDirectory, "profile-reviews.json", r => r.Id);
        AddListRepository<PortfolioReview>(services, dataDirectory, "portfolio-reviews.json", r => r.Id);
        // One note for each application, so the application's id is the key.
        AddListRepository<OfferNote>(services, dataDirectory, "offers.json", o => o.ApplicationId);
        // One plan for each job, so the job's id is the key.
        AddListRepository<InterviewPlan>(services, dataDirectory, "interview-plans.json", p => p.JobId);
        // Calls to the AI provider by month, model and prompt; the key is worked out from those (LlmUsage.KeyOf).
        AddListRepository<LlmUsage>(services, dataDirectory, "llm-usage.json", u => u.Id);

        services.AddSingleton<ICandidateProfileRepository, CandidateProfileRepository>();
        services.AddSingleton<ICacheInvalidatable>(sp => (ICacheInvalidatable)sp.GetRequiredService<ICandidateProfileRepository>());
        services.AddSingleton<ICacheInvalidatable>(sp => (ICacheInvalidatable)sp.GetRequiredService<IAuditStore>());
        services.AddSingleton<ICacheInvalidatable>(sp => (ICacheInvalidatable)sp.GetRequiredService<IRuntimeSettingsProvider>());
        services.AddSingleton(sp => new DataPortabilityService(dataDirectory, sp.GetRequiredService<ILogger<DataPortabilityService>>()));
        services.AddSingleton<ISecretStore>(sp => new DataProtectionSecretStore(
            sp.GetRequiredService<IJsonStore<SecretStoreDocument>>(),
            sp.GetRequiredService<IDataProtectionProvider>(),
            sp.GetRequiredService<ILogger<DataProtectionSecretStore>>()));
        services.AddSingleton<IRuntimeSettingsProvider>(sp => new JsonRuntimeSettingsProvider(
            sp.GetRequiredService<IJsonStore<RuntimeSettings>>(),
            sp.GetRequiredService<ISecretStore>(),
            defaultSettings,
            sp.GetRequiredService<ILogger<JsonRuntimeSettingsProvider>>()));
        services.AddSingleton<IJobSearchPreferencesProvider>(sp => new JsonJobSearchPreferencesProvider(
            sp.GetRequiredService<IJsonStore<JobSearchPreferences>>()));
        services.AddSingleton<ICacheInvalidatable>(sp => (ICacheInvalidatable)sp.GetRequiredService<IJobSearchPreferencesProvider>());
        workerOptions ??= new WorkerOptions();
        // Redirects are followed by the fetcher itself so that every hop is checked against private/loopback targets,
        // and the connect callback re-checks the address actually dialled (DNS rebinding).
        services.AddHttpClient<IJobPostingFetcher, HttpJobPostingFetcher>(http => http.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                ConnectCallback = HttpJobPostingFetcher.ConnectToPublicAddressAsync
            });
        // Which boards the job sources ask is configuration. Without it they ask none, and say so.
        var sourceOptions = (jobSources ?? new JobSourceOptions()).Normalized();
        services.AddSingleton(sourceOptions);
        // A source follows a redirect itself, and only on the host it asked (JobSourceHttp). The time limit of the
        // client ends when the headers have arrived; the source keeps its own for the whole answer.
        static SocketsHttpHandler SourceHandler() => new() { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All };
        services.AddHttpClient<GreenhouseJobDiscoverySource>(http => http.Timeout = sourceOptions.RequestTimeout).ConfigurePrimaryHttpMessageHandler(SourceHandler);
        services.AddHttpClient<LeverJobDiscoverySource>(http => http.Timeout = sourceOptions.RequestTimeout).ConfigurePrimaryHttpMessageHandler(SourceHandler);
        services.AddSingleton<IJobDiscoverySource>(sp => sp.GetRequiredService<GreenhouseJobDiscoverySource>());
        services.AddSingleton<IJobDiscoverySource>(sp => sp.GetRequiredService<LeverJobDiscoverySource>());
        services.AddHttpClient<ArbeitnowJobDiscoverySource>(http => http.Timeout = sourceOptions.RequestTimeout).ConfigurePrimaryHttpMessageHandler(SourceHandler);
        // GitHub's public API, for the portfolio review. No token: only public data is read.
        services.AddHttpClient<IPortfolioSource, ArvindJobHunter.Infrastructure.Portfolio.GitHubPublicSource>(http => http.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(SourceHandler);
        services.AddSingleton<IJobDiscoverySource>(sp => sp.GetRequiredService<ArbeitnowJobDiscoverySource>());
        services.AddSingleton(workerOptions);
        services.AddSingleton<OpenXmlResumeDocumentService>();
        services.AddSingleton<ITemplateFidelityChecker, OpenXmlTemplateFidelityChecker>();
        services.AddSingleton<IResumeLayoutInspector, ArvindJobHunter.ResumeAutomation.Word.OpenXmlResumeLayoutInspector>();
        services.AddSingleton<ICoverLetterDocumentWriter, OpenXmlCoverLetterWriter>();
        services.AddSingleton<IDocumentExporter>(sp => new OfficeDocumentExporter(sp.GetRequiredService<ILogger<OfficeDocumentExporter>>()));
        if (workerOptions.Enabled)
        {
            services.AddHttpClient("ResumeWorker", http =>
            {
                http.BaseAddress = new Uri(workerOptions.BaseUrl);
                http.DefaultRequestHeaders.Add("X-Worker-Secret", workerOptions.SharedSecret);
                http.Timeout = TimeSpan.FromSeconds(30);
            });
            // Filling multi-step forms like a person takes a while; submit waits for the confirmation page.
            services.AddHttpClient<IBrowserApplyClient, ArvindJobHunter.Infrastructure.Browser.WorkerBrowserApplyClient>(http =>
            {
                http.BaseAddress = new Uri(workerOptions.BaseUrl);
                http.DefaultRequestHeaders.Add("X-Worker-Secret", workerOptions.SharedSecret);
                http.Timeout = TimeSpan.FromMinutes(5);
            });
            services.AddSingleton<IResumeDocumentService>(sp => new WorkerResumeDocumentService(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient("ResumeWorker"),
                workerOptions,
                sp.GetRequiredService<OpenXmlResumeDocumentService>(),
                sp.GetRequiredService<ILogger<WorkerResumeDocumentService>>()));
        }
        else
        {
            services.AddSingleton<IResumeDocumentService>(sp => sp.GetRequiredService<OpenXmlResumeDocumentService>());
        }

        services.AddSingleton<IGoogleOAuthSettingsProvider>(sp => new JsonGoogleOAuthSettingsProvider(
            sp.GetRequiredService<IJsonStore<GoogleOAuthSettingsDocument>>(),
            sp.GetRequiredService<ISecretStore>(),
            appSettingsPath,
            googleOptions,
            sp.GetRequiredService<ILogger<JsonGoogleOAuthSettingsProvider>>()));
        services.AddHttpClient("GoogleOAuth");
        services.AddSingleton<IGoogleOAuthService>(sp => new GoogleOAuthService(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("ArvindJobHunter.GoogleOAuth.v1"),
            sp.GetRequiredService<IJsonStore<GoogleTokenDocument>>(),
            sp.GetRequiredService<IGoogleOAuthSettingsProvider>(),
            sp.GetRequiredService<ILogger<GoogleOAuthService>>()));
        services.AddHttpClient<IGmailClient, GmailClient>();
        return services;
    }

    private static ILogger StoreLogger(IServiceProvider sp) => sp.GetRequiredService<ILoggerFactory>().CreateLogger(StoreLogCategory);

    private static void AddStore<T>(IServiceCollection services, string dataDirectory, string fileName)
        where T : class, new() =>
        services.AddSingleton<IJsonStore<T>>(sp => new JsonFileStore<T>(dataDirectory, fileName, Notifier(sp), StoreLogger(sp)));

    private static void AddListRepository<T>(IServiceCollection services, string dataDirectory, string fileName, Func<T, Guid> idSelector)
        where T : class
    {
        services.AddSingleton<IJsonStore<List<T>>>(sp => new JsonFileStore<List<T>>(dataDirectory, fileName, Notifier(sp), StoreLogger(sp)));
        services.AddSingleton<IRepository<T>>(sp => new JsonListRepository<T>(sp.GetRequiredService<IJsonStore<List<T>>>(), idSelector));
        services.AddSingleton<ICacheInvalidatable>(sp => (ICacheInvalidatable)sp.GetRequiredService<IRepository<T>>());
    }

    private static RecoveryNotifier Notifier(IServiceProvider sp) =>
        (fileName, quarantinePath, restored, ct) => sp.GetRequiredService<IAuditStore>().AddAsync(
            AuditEvent.Create(LocalUser.Id, "PERSISTENCE_RECOVERY", "JsonFile", fileName, restored ? "RESTORED_FROM_BACKUP" : "RESET_TO_EMPTY", $"Corrupt file quarantined at {quarantinePath}"), ct);

    private sealed class CandidateProfileRepository(IJsonStore<CandidateProfileDocument> store) : ICandidateProfileRepository, ICacheInvalidatable
    {
        private readonly SemaphoreSlim gate = new(1, 1);
        private CandidateProfile? cachedProfile;

        public void Invalidate() { gate.Wait(); try { cachedProfile = null; } finally { gate.Release(); } }

        public async Task<CandidateProfile?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            await EnsureLoadedAsync(cancellationToken);
            return cachedProfile?.Id == id ? cachedProfile : null;
        }

        public async Task SaveAsync(CandidateProfile profile, CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                cachedProfile = profile;
                await store.SaveAsync(CandidateProfileDocument.From(profile), cancellationToken);
            }
            finally { gate.Release(); }
        }

        private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
        {
            if (cachedProfile is not null) return;
            await gate.WaitAsync(cancellationToken);
            try
            {
                if (cachedProfile is null)
                {
                    var document = await store.LoadAsync(cancellationToken);
                    cachedProfile = document.Id is null ? null : document.ToDomain();
                }
            }
            finally { gate.Release(); }
        }
    }
}
