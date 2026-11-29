using System.Net;
using System.Text.Json;
using ArvindJobHunter.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Infrastructure.Jobs;

/// <summary>Why a board, an account or a page of a source gave no postings. The message completes "Board contoso ..." and can be shown.</summary>
public sealed class JobSourceException(string reason, Exception? inner = null, HttpStatusCode? status = null) : Exception(reason, inner)
{
    /// <summary>The status the provider answered with, when it answered.</summary>
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// What one board gave: the postings worth reading further, how many postings it listed, and the names of all of
/// them, so that it can be told which of the postings found earlier it no longer lists.
/// </summary>
public sealed record BoardAnswer(IReadOnlyList<DiscoveredJobPosting> Kept, int Read, JobSourceListing Listing);

/// <summary>
/// What the job sources have in common when they ask a provider: the answer is JSON, it is read up to a fixed size
/// and within a fixed time, and a redirect is followed only while it stays on the host that was asked. Whatever goes
/// wrong is a <see cref="JobSourceException"/> with a reason that can be shown; only the caller's cancellation is not.
/// <para>
/// The client must not follow redirects by itself (<c>AllowAutoRedirect = false</c>); it is registered that way.
/// </para>
/// </summary>
public static class JobSourceHttp
{
    public const int MaxRedirects = 3;

    public static async Task<JsonDocument> GetJsonAsync(HttpClient http, Uri address, JobSourceOptions options, CancellationToken cancellationToken)
    {
        var asked = address;
        var megabytes = Math.Max(1, options.MaxResponseBytes / (1024 * 1024));
        var tooLarge = $"gave an answer larger than {megabytes} MB, which was not read (Discovery:Limits:MaxResponseMegabytes)";
        // One limit for the request and the whole of its answer. The client's own time limit ends with the headers.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(options.RequestTimeout);
        try
        {
            for (var hop = 0; ; hop++)
            {
                using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    var target = response.Headers.Location ?? throw new JobSourceException($"answered {(int)response.StatusCode} without saying where to", null, response.StatusCode);
                    if (!target.IsAbsoluteUri) target = new Uri(address, target);
                    // A provider that sends the request on to another host is not followed there.
                    if (target.Scheme != Uri.UriSchemeHttps || !string.Equals(target.Host, asked.Host, StringComparison.OrdinalIgnoreCase))
                        throw new JobSourceException($"redirected to another address ({target.Host}), which was not followed", null, response.StatusCode);
                    if (hop >= MaxRedirects) throw new JobSourceException("redirected too many times", null, response.StatusCode);
                    address = target;
                    continue;
                }

                if (response.StatusCode == HttpStatusCode.NotFound) throw new JobSourceException("was not found (404)", null, response.StatusCode);
                if (!response.IsSuccessStatusCode) throw new JobSourceException($"answered {(int)response.StatusCode}", null, response.StatusCode);
                if (response.Content.Headers.ContentLength > options.MaxResponseBytes) throw new JobSourceException(tooLarge);

                await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, limit.Token)) > 0)
                {
                    if (buffer.Length + read > options.MaxResponseBytes) throw new JobSourceException(tooLarge);
                    buffer.Write(chunk, 0, read);
                }

                try
                {
                    return JsonDocument.Parse(buffer.ToArray());
                }
                catch (JsonException ex)
                {
                    throw new JobSourceException("gave an answer that is not JSON", ex);
                }
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // A time limit, the one above or the client's own. Not the caller's cancellation, which is passed on.
            throw new JobSourceException($"did not answer within {options.RequestTimeoutSeconds} seconds", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new JobSourceException("could not be reached", ex);
        }
        catch (IOException ex)
        {
            throw new JobSourceException("broke off while answering", ex);
        }
    }

    /// <summary>
    /// Asks each target (a board, an account), at most <see cref="JobSourceOptions.MaxConcurrentRequests"/> at a time,
    /// and puts together what they gave, in the order of the targets. A target that cannot be read is a problem of
    /// the result. Without a target the source has nothing to ask, and says <paramref name="whenNone"/>.
    /// </summary>
    public static async Task<JobSourceResult> ReadAllAsync<T>(
        IReadOnlyList<T> targets,
        Func<T, string> describe,
        Func<T, CancellationToken, Task<BoardAnswer>> read,
        JobSourceOptions options,
        ILogger logger,
        string whenNone,
        CancellationToken cancellationToken)
    {
        if (targets.Count == 0) return new JobSourceResult([], [new JobSourceProblem("Nothing to ask:", whenNone)], 0, 0, 0);

        var answers = new BoardAnswer?[targets.Count];
        var problems = new JobSourceProblem?[targets.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, targets.Count), new ParallelOptions { MaxDegreeOfParallelism = options.MaxConcurrentRequests, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                try
                {
                    answers[index] = await read(targets[index], token);
                }
                catch (JobSourceException ex)
                {
                    problems[index] = new JobSourceProblem(describe(targets[index]), ex.Message);
                    logger.LogWarning(ex.InnerException, "Job discovery: {Target} {Reason}", describe(targets[index]), ex.Message);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // An answer in a form the source does not expect. It is one board's problem, not the end of the run.
                    problems[index] = new JobSourceProblem(describe(targets[index]), "gave an answer that could not be read");
                    logger.LogError(ex, "Job discovery: {Target} gave an answer that could not be read", describe(targets[index]));
                }
            });

        return new JobSourceResult(
            answers.Where(answer => answer is not null).SelectMany(answer => answer!.Kept).ToList(),
            problems.Where(problem => problem is not null).Select(problem => problem!).ToList(),
            targets.Count,
            answers.Count(answer => answer is not null),
            answers.Sum(answer => answer?.Read ?? 0))
        {
            // A board that answered was read to its end. One that did not says nothing about its postings.
            Listings = answers.Where(answer => answer is not null).Select(answer => answer!.Listing).ToList()
        };
    }

    /// <summary>The name a posting has at a source that has many boards: the board, then the posting's own name on it.</summary>
    public static string PostingName(string board, string id) => $"{board}/{id}";

    /// <summary>
    /// The address when it is a whole http or https address, without blanks around it; null for anything else. What a
    /// provider gives as the address of a posting is stored and shown as a link, so nothing else is taken for one.
    /// </summary>
    public static string? WebAddress(string? value)
    {
        var trimmed = value?.Trim();
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps) ? trimmed : null;
    }

    /// <summary>The text of a property, or null when it is missing or is not text.</summary>
    public static string? Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}