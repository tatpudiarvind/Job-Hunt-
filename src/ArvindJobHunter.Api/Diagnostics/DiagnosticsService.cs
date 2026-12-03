using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ArvindJobHunter.Agents.Llm;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Infrastructure.Persistence;
using ArvindJobHunter.Infrastructure.Resume;
using ArvindJobHunter.Logging;

namespace ArvindJobHunter.Api.Diagnostics;

/// <summary>The result of one check: <c>OK</c>, <c>WARN</c>, <c>FAIL</c>, or <c>OFF</c> for a part that is not set up and need not be.</summary>
public sealed record DiagnosticCheck(string Key, string Title, string Status, string Detail);

public sealed record DiagnosticsReport(DateTimeOffset CheckedAt, string AppVersion, string Runtime, string OperatingSystem, IReadOnlyList<DiagnosticCheck> Checks);

/// <param name="DataDirectory">The data folder of this installation.</param>
/// <param name="LowSpaceBytes">Below this much free space the data folder is reported as running low.</param>
/// <param name="TooLittleSpaceBytes">Below this much free space it fails.</param>
public sealed record DiagnosticsOptions(string DataDirectory, long LowSpaceBytes = 1L << 30, long TooLittleSpaceBytes = 200L << 20);

/// <summary>
/// Checks the parts of this installation for the signed-in user: the data folder, the data files, the Worker, the AI
/// provider's settings (no call is made) and the follow-up task. Saves a bundle of the checks, the settings without
/// secrets and the last lines of the log with secrets taken out. Nothing is sent anywhere.
/// </summary>
public sealed class DiagnosticsService(
    DiagnosticsOptions options,
    IRuntimeSettingsProvider settings,
    WorkerOptions worker,
    IHttpClientFactory http,
    FollowUpTaskStatus followUps,
    IGoogleOAuthSettingsProvider google,
    OpenAiOptions openAi,
    TimeProvider? clock = null)
{
    public const string Ok = "OK";
    public const string Warn = "WARN";
    public const string Fail = "FAIL";
    public const string Off = "OFF";

    /// <summary>The most lines of the log a bundle holds.</summary>
    public const int LogLines = 200;

    private static readonly string[] SecretFiles = ["account.json", "secrets.json", "google-token.json"];
    private static readonly JsonSerializerOptions BundleJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    public async Task<DiagnosticsReport> CheckAsync(CancellationToken cancellationToken) => new(
        Now,
        typeof(DiagnosticsService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
        RuntimeInformation.FrameworkDescription,
        RuntimeInformation.OSDescription,
        [
            await DataDirectoryAsync(),
            await DataFilesAsync(cancellationToken),
            await WorkerAsync(cancellationToken),
            await AiProviderAsync(cancellationToken),
            FollowUps()
        ]);

    /// <summary>
    /// The checks, the settings without secrets, and the last <see cref="LogLines"/> lines of the latest log, with every
    /// secret this installation knows and every secret the log rules recognise taken out, and the user's folder named
    /// %USERPROFILE%. Written for the user to read before they share it.
    /// </summary>
    public async Task<byte[]> BundleAsync(CancellationToken cancellationToken)
    {
        var report = await CheckAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        var (logFile, logLines) = await LogTailAsync(cancellationToken);
        var bundle = new
        {
            app = "ArvindJobHunter",
            createdAt = Now,
            note = "Made on request by the setup check in Settings. Nothing in it was sent anywhere. Read it before you share it.",
            report,
            settings = new
            {
                mode = current.Mode.ToString(),
                llmProvider = current.LlmProvider,
                llmDisplayName = current.LlmDisplayName,
                llmBaseUrl = LlmEndpoint.ForDisplay(current.LlmBaseUrl),
                llmModel = current.LlmModel,
                llmApiKeySet = !string.IsNullOrWhiteSpace(current.LlmApiKey),
                masterResumeSet = !string.IsNullOrWhiteSpace(current.MasterResumePath),
                countryResumes = current.CountryResumePaths.Count,
                llmPrices = current.LlmPrices.Count,
                workerConfigured = worker.Enabled
            },
            log = new { file = logFile, lines = logLines.Select(LogRedactor.Redact).ToList() }
        };

        var text = JsonSerializer.Serialize(bundle, BundleJson);
        foreach (var secret in await KnownSecretsAsync(current, cancellationToken))
        {
            text = text.Replace(secret, "[secret]", StringComparison.Ordinal);
            var encoded = JsonEncodedText.Encode(secret).ToString();
            if (encoded != secret) text = text.Replace(encoded, "[secret]", StringComparison.Ordinal);
        }

        return Encoding.UTF8.GetBytes(MaskUserFolder(text));
    }

    private async Task<DiagnosticCheck> DataDirectoryAsync()
    {
        const string title = "Data folder";
        var folder = options.DataDirectory;
        if (!Directory.Exists(folder)) return new DiagnosticCheck("DATA_FOLDER", title, Fail, $"{folder} does not exist. The app keeps everything there.");
        var probe = Path.Combine(folder, $".setup-check-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(probe, "setup check");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DiagnosticCheck("DATA_FOLDER", title, Fail, $"Nothing can be written to {folder}: {ex.Message}");
        }

        long free;
        try
        {
            free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return new DiagnosticCheck("DATA_FOLDER", title, Warn, $"{folder} can be written to; its free space could not be read: {ex.Message}");
        }

        var space = $"{Size(free)} free";
        return free < options.TooLittleSpaceBytes ? new DiagnosticCheck("DATA_FOLDER", title, Fail, $"{folder} has only {space}. Saving may fail; free some space.")
            : free < options.LowSpaceBytes ? new DiagnosticCheck("DATA_FOLDER", title, Warn, $"{folder} can be written to, but has only {space}.")
            : new DiagnosticCheck("DATA_FOLDER", title, Ok, $"{folder} can be written to; {space}.");
    }

    private async Task<DiagnosticCheck> DataFilesAsync(CancellationToken cancellationToken)
    {
        const string title = "Data files";
        if (!Directory.Exists(options.DataDirectory)) return new DiagnosticCheck("DATA_FILES", title, Fail, "There is no data folder to read them from.");
        var (read, damaged) = (0, new List<string>());
        foreach (var name in DataPortabilityService.ExportableFiles.Concat(SecretFiles).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal))
        {
            var path = Path.Combine(options.DataDirectory, name);
            if (!File.Exists(path)) continue;
            try
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var _ = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                read++;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                damaged.Add(name);
            }
        }

        // A file found damaged is set aside under a name of its own, and the app goes on with its backup or with none.
        var setAside = Directory.EnumerateFiles(options.DataDirectory, "*.corrupt.*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToList();
        if (damaged.Count > 0)
            return new DiagnosticCheck("DATA_FILES", title, Fail,
                $"{read} file(s) read; {string.Join(", ", damaged)} cannot be read as JSON. When the app next reads such a file it sets it aside and goes on with its backup, or with none.");
        if (setAside.Count > 0)
            return new DiagnosticCheck("DATA_FILES", title, Warn,
                $"{read} file(s) read. Found damaged earlier and set aside: {string.Join(", ", setAside.Take(5))}{(setAside.Count > 5 ? $" and {setAside.Count - 5} more" : "")}. The audit log on the Activity page says when.");
        return new DiagnosticCheck("DATA_FILES", title, Ok, read == 0 ? "No data file yet: the app writes them as you use it." : $"{read} file(s) read; none is damaged.");
    }

    private async Task<DiagnosticCheck> WorkerAsync(CancellationToken cancellationToken)
    {
        const string title = "Worker";
        if (!worker.Enabled)
            return new DiagnosticCheck("WORKER", title, Off, "Not set up (Worker:BaseUrl and Worker:SharedSecret). The API writes resume documents itself; filling application forms in a browser is not available.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var response = await http.CreateClient("ResumeWorker").GetAsync("health", timeout.Token);
            return response.IsSuccessStatusCode
                ? new DiagnosticCheck("WORKER", title, Ok, $"Answers at {worker.BaseUrl}.")
                : new DiagnosticCheck("WORKER", title, Fail, $"{worker.BaseUrl} answered {(int)response.StatusCode} {response.ReasonPhrase}. Check that Worker:SharedSecret is the same for the API and the Worker.");
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new DiagnosticCheck("WORKER", title, Fail,
                $"{worker.BaseUrl} does not answer{(ex is OperationCanceledException ? " within 3 seconds" : $": {ex.Message.TrimEnd().TrimEnd('.')}")}. Start the Worker; jobhunter.ps1 starts it.");
        }
    }

    private async Task<DiagnosticCheck> AiProviderAsync(CancellationToken cancellationToken)
    {
        const string title = "AI provider";
        var current = await settings.GetAsync(cancellationToken);
        if (string.Equals(current.LlmProvider, LlmProviders.Demo, StringComparison.OrdinalIgnoreCase))
            return new DiagnosticCheck("AI_PROVIDER", title, Ok, "The offline Demo provider: it reads with fixed rules, and nothing is sent anywhere.");
        if (!OpenAiLlmProvider.Handles(current.LlmProvider))
            return new DiagnosticCheck("AI_PROVIDER", title, Warn, $"\"{current.LlmProvider}\" is no provider this version knows, so the offline Demo provider is used. Choose one in Settings.");
        var name = string.IsNullOrWhiteSpace(current.LlmDisplayName) ? current.LlmProvider : current.LlmDisplayName;
        if (string.IsNullOrWhiteSpace(current.LlmApiKey))
            return new DiagnosticCheck("AI_PROVIDER", title, Fail, $"{name} is chosen but has no API key, so every call fails before anything is sent. Enter the key in Settings.");
        if (LlmEndpoint.Problem(current.LlmBaseUrl) is { } problem)
            return new DiagnosticCheck("AI_PROVIDER", title, Fail, $"{name}: {problem} Nothing is sent until it is corrected in Settings.");
        var where = $"{name}, model {current.LlmModel}, at {LlmEndpoint.ForDisplay(current.LlmBaseUrl)}. The check makes no call.";
        return LlmEndpoint.Warning(current.LlmBaseUrl) is { } warning
            ? new DiagnosticCheck("AI_PROVIDER", title, Warn, $"{where} {warning}")
            : new DiagnosticCheck("AI_PROVIDER", title, Ok, where);
    }

    private DiagnosticCheck FollowUps()
    {
        const string title = "Follow-up check";
        var schedule = $"it runs every {followUps.Every.TotalMinutes.ToString(CultureInfo.InvariantCulture)} minutes";
        return (followUps.Enabled, followUps.LastRunAt, followUps.LastError) switch
        {
            (null, _, _) => new DiagnosticCheck("FOLLOW_UPS", title, Warn, "It has not started yet; it starts with the API."),
            (false, _, _) => new DiagnosticCheck("FOLLOW_UPS", title, Off, "Turned off (FollowUps:ProposeDrafts): no follow-up draft is proposed for a due reminder."),
            (true, null, _) => new DiagnosticCheck("FOLLOW_UPS", title, Ok, $"No check has finished yet; {schedule}."),
            (true, { } at, { } error) => new DiagnosticCheck("FOLLOW_UPS", title, Warn,
                $"The last check, at {Stamp(at)}, failed: {error} The next one tries again; {schedule}."),
            (true, { } at, null) when Now - at > followUps.Every * 2 + TimeSpan.FromMinutes(5) => new DiagnosticCheck("FOLLOW_UPS", title, Warn,
                $"The last check finished at {Stamp(at)}, although {schedule}."),
            (true, { } at, null) => new DiagnosticCheck("FOLLOW_UPS", title, Ok, $"The last check finished at {Stamp(at)}; {schedule}.")
        };
    }

    /// <summary>The last lines of the latest log file of the API, and its name; none when there is no log.</summary>
    private async Task<(string? File, IReadOnlyList<string> Lines)> LogTailAsync(CancellationToken cancellationToken)
    {
        var logs = Path.Combine(options.DataDirectory, "logs");
        if (!Directory.Exists(logs)) return (null, []);
        var latest = new DirectoryInfo(logs).EnumerateFiles("jobhunter-api*.md").OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault();
        if (latest is null) return (null, []);
        try
        {
            // The logger has the file open, so it is read beside it.
            await using var stream = new FileStream(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var tail = new Queue<string>(LogLines);
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (tail.Count == LogLines) tail.Dequeue();
                tail.Enqueue(line);
            }

            return (latest.Name, tail.ToList());
        }
        catch (IOException ex)
        {
            return (latest.Name, [$"The log could not be read: {ex.Message}"]);
        }
    }

    /// <summary>Every secret this installation holds that a bundle could repeat; a value too short to be told from ordinary text is left out.</summary>
    private async Task<IReadOnlyList<string>> KnownSecretsAsync(RuntimeSettings current, CancellationToken cancellationToken)
    {
        var secrets = new List<string?> { current.LlmApiKey, openAi.ApiKey, worker.SharedSecret };
        try
        {
            secrets.Add((await google.GetAsync(cancellationToken)).ClientSecret);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException)
        {
            // Without the Google settings their secret cannot be in the bundle either: nothing read them.
        }

        return secrets.OfType<string>().Select(secret => secret.Trim()).Where(secret => secret.Length >= 6).Distinct(StringComparer.Ordinal)
            .OrderByDescending(secret => secret.Length).ToList();
    }

    private static string MaskUserFolder(string text)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home)) return text;
        return text.Replace(JsonEncodedText.Encode(home).ToString(), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase)
            .Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }

    private static string Stamp(DateTimeOffset at) => at.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Size(long bytes) => bytes >= 1L << 30
        ? $"{(bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture)} GB"
        : $"{(bytes / (double)(1L << 20)).ToString("0", CultureInfo.InvariantCulture)} MB";
}
