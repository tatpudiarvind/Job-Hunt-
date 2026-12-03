using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArvindJobHunter.Application;

public static class DependencyInjection
{
    /// <param name="discoveryDefaults">The starting values of a job search, read from configuration. None when left out.</param>
    /// <param name="countryGuidance">The country conventions with what configuration changes; the built-in table when left out.</param>
    public static IServiceCollection AddApplication(this IServiceCollection services, JobDiscoveryDefaults? discoveryDefaults = null, CountryGuidance? countryGuidance = null)
    {
        services.AddSingleton((discoveryDefaults ?? JobDiscoveryDefaults.None).Normalized());
        services.AddSingleton(countryGuidance ?? CountryGuidance.BuiltIn);
        services.AddScoped<JobSearchPreferencesService>();
        services.AddScoped<CandidateProfileService>();
        services.AddScoped<AuditService>();
        services.AddScoped<CandidateFactService>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<ResumeEvidenceCheck>();
        services.AddScoped<JobService>();
        // What the sources answered a short while ago is kept for the whole process, so that a repeated search does not ask them again.
        services.AddSingleton<JobSourceMemory>();
        services.AddScoped<JobDiscoveryService>();
        services.AddScoped<ISkillDemandSource>(sp => sp.GetRequiredService<JobDiscoveryService>());
        services.AddScoped<LinkedInProfileReviewService>();
        services.AddScoped<PortfolioReviewService>();
        services.AddSingleton<InterviewPrepService>();
        services.AddScoped<ApplicationService>();
        services.AddScoped<ApplicationPackageService>();
        services.AddScoped<ResumeService>();
        services.AddScoped<AtsService>();
        services.AddScoped<ResumeReviewService>();
        services.AddSingleton<ResumeImportPreviewStore>();
        services.AddScoped<ResumeAnalysisService>();
        services.AddScoped<AutoVerifiedFactMigration>();
        services.AddScoped<EmailDraftService>();
        services.AddScoped<AgentRunService>();
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<ExecuteApprovedActionCommand>(sp,
            sp.GetRequiredService<IRepository<ArvindJobHunter.Domain.Entities.ApplicationPackage>>(),
            sp.GetRequiredService<IRepository<ArvindJobHunter.Domain.Entities.SubmissionPackage>>()));
        services.AddScoped<ApplicationSubmissionService>();
        services.AddScoped<FollowUpDraftService>();
        services.AddScoped<FollowUpProposalService>();
        services.AddScoped<OfferNoteService>();
        services.AddScoped<InterviewPlanService>();
        services.AddScoped<ApplicationTimelineService>();
        services.AddScoped<AnalyticsService>();
        // One for the app: the AI provider's adapter counts every call through it.
        services.AddSingleton<LlmUsageService>();
        services.AddSingleton<ILocalAuthenticationService, LocalAuthenticationService>();
        services.AddSingleton<IExternalActionGuard, ExternalActionGuard>();
        return services;
    }
}
