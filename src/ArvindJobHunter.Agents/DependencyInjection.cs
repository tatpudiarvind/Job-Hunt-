using ArvindJobHunter.Agents.Llm;
using ArvindJobHunter.Agents.Tools;
using ArvindJobHunter.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArvindJobHunter.Agents;

public static class DependencyInjection
{
    public static IServiceCollection AddAgents(this IServiceCollection services, OpenAiOptions openAi, LlmCallOptions? llmCalls = null)
    {
        services.AddSingleton(openAi);
        services.AddSingleton(llmCalls ?? new LlmCallOptions());
        services.AddSingleton<ILlmProvider, DemoLlmProvider>();
        // Job postings and resume text go to the address that was saved and nowhere else: a redirect is reported, not followed.
        // The adapter keeps its own time limits (LlmCallOptions), so the client waits as long as the adapter lets it.
        services.AddHttpClient<OpenAiLlmProvider>(http => http.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddSingleton<ILlmProvider>(sp => sp.GetRequiredService<OpenAiLlmProvider>());
        services.AddSingleton<ILlmProviderResolver, LlmProviderResolver>();

        services.AddSingleton<IAgentTool, AnalyzeJobTool>();
        services.AddSingleton<IAgentTool, MatchJobTool>();
        services.AddSingleton<IAgentTool, ReadResumeTool>();
        services.AddSingleton<IAgentTool, CustomizeResumeTool>();
        services.AddSingleton<IAgentTool, GenerateCoverLetterTool>();
        services.AddSingleton<IAgentTool, SendGmailEmailTool>();
        services.AddSingleton<IAgentTool, CreateGmailDraftTool>();
        services.AddSingleton<IAgentTool, SubmitApplicationTool>();
        services.AddSingleton<ToolRegistry>();

        services.AddScoped<AgentOrchestrator>();
        return services;
    }
}
