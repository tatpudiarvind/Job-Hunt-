using System.Security.Cryptography;
using System.Text;

namespace ArvindJobHunter.Domain.Entities;

/// <summary>
/// The calls to an AI provider in one month, for one model and one prompt: how many, how each ended, and the tokens the
/// provider counted. Kept on this computer only (llm-usage.json). No text of a prompt or an answer is kept here.
/// </summary>
/// <param name="Month">The month, as yyyy-MM in the time of this computer.</param>
/// <param name="Provider">The provider's name as shown in Settings.</param>
/// <param name="Prompt">The prompt and its version, such as job-analysis@1.</param>
/// <param name="Answered">Calls answered in the shape asked for.</param>
/// <param name="Unusable">Calls answered, but not in the shape asked for; nothing of the answer was used.</param>
/// <param name="Failed">Calls that got no answer: an error, a refusal, a redirect, or no answer in time.</param>
/// <param name="Retries">Attempts made again after a failure that may pass, over all the calls.</param>
public sealed record LlmUsage(
    Guid Id,
    string Month,
    string Provider,
    string Model,
    string Prompt,
    int Calls,
    int Answered,
    int Unusable,
    int Failed,
    int Retries,
    long PromptTokens,
    long CompletionTokens,
    DateTimeOffset LastCallAt)
{
    /// <summary>The key of a month, provider, model and prompt, the same on every computer, so that a restored backup adds up.</summary>
    public static Guid KeyOf(string month, string provider, string model, string prompt)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{month}\n{provider}\n{model}\n{prompt}".ToLowerInvariant()));
        return new Guid(hash.AsSpan(0, 16));
    }
}
