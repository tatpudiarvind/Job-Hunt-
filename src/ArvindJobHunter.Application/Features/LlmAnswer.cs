using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ArvindJobHunter.Application.Abstractions;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// Reads the answer of an AI provider as the shape the caller asked for: the JSON object in the text, with every part
/// the caller requires there and not null, and each part of its kind. A required part is a constructor parameter of
/// the answer's type without a default value. An answer that is not so is refused with the reason
/// (<see cref="LlmAnswerException"/>); nothing is filled in for what is missing.
/// </summary>
public static partial class LlmAnswer
{
    private static readonly JsonSerializerOptions Strict = new()
    {
        // The parts are named as the prompts name them (requiredSkills), also in the reason an answer is refused for.
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        // Real models sometimes write a number as a string ("85") or with decimals (85.0).
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    /// <exception cref="LlmAnswerException">The answer is not of the shape of <typeparamref name="T"/>.</exception>
    public static T Read<T>(string? content, PromptId? prompt = null) => (T)Read(content, typeof(T), prompt);

    /// <exception cref="LlmAnswerException">The answer is not of the shape of <paramref name="type"/>.</exception>
    public static object Read(string? content, Type type, PromptId? prompt = null)
    {
        var text = content ?? "";
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) throw new LlmAnswerException(prompt, text.Trim().Length == 0 ? "it was empty." : "it held no JSON object.");
        try
        {
            return JsonSerializer.Deserialize(text[start..(end + 1)], type, Strict) ?? throw new LlmAnswerException(prompt, "it was null.");
        }
        catch (JsonException ex)
        {
            throw new LlmAnswerException(prompt, Reason(ex));
        }
    }

    /// <summary>
    /// Asks the provider for an answer of the shape of <typeparamref name="T"/>, and reads it. The provider is told the
    /// shape, so that it can count an answer of another one.
    /// </summary>
    /// <exception cref="LlmAnswerException">The answer is not of the shape of <typeparamref name="T"/>.</exception>
    public static async Task<(T Value, LlmResponse Response)> AskAsync<T>(this ILlmProvider llm, LlmRequest request, CancellationToken cancellationToken)
    {
        var response = await llm.CompleteAsync(request with { Answer = typeof(T) }, cancellationToken);
        return (Read<T>(response.Content, request.Prompt), response);
    }

    /// <summary>What is wrong, in words: the parts missing, the part that is null, or the part of another kind.</summary>
    private static string Reason(JsonException ex)
    {
        if (Missing().Match(ex.Message) is { Success: true } missing)
            return $"it has no {string.Join(", ", missing.Groups[1].Value.Split(',').Select(name => name.Trim().Trim('\'')))}.";
        var part = ex.Path is { Length: > 1 } path ? path.TrimStart('$', '.') : NullPart().Match(ex.Message) is { Success: true } named ? CamelCase(named.Groups[1].Value) : null;
        if (ex.Message.Contains("null value", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("allow null", StringComparison.OrdinalIgnoreCase))
            return part is null ? "a part it must have is null." : $"its {part} is null.";
        if (ex.Message.Contains("could not be converted", StringComparison.OrdinalIgnoreCase))
            return part is null ? "it is not an object of the kind asked for." : $"its {part} is not of the kind asked for.";
        return "it is not valid JSON.";
    }

    private static string CamelCase(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    [GeneratedRegex(@"missing required properties including: (.+?)\.?$", RegexOptions.Multiline)]
    private static partial Regex Missing();

    [GeneratedRegex(@"(?:parameter|property or field) '([^']+)'")]
    private static partial Regex NullPart();
}
