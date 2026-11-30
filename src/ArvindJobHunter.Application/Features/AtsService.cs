using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>Why an estimate or a review cannot be given now: the job is not analyzed, or no master resume can be read.</summary>
public sealed class ResumeUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The <see cref="AtsEstimate"/> of a job's master resume, or of a resume version with its accepted changes applied in
/// memory (<see cref="TailoredText"/>). The master is only read; nothing is written and nothing is sent anywhere.
/// </summary>
public sealed class AtsService(
    IRepository<Job> jobs,
    IRepository<ResumeVersion> resumes,
    IRuntimeSettingsProvider settings,
    IResumeDocumentService documents,
    CandidateFactService facts,
    ILogger<AtsService> logger,
    IResumeLayoutInspector? layouts = null,
    TimeProvider? clock = null,
    CountryGuidance? guidance = null)
{
    /// <exception cref="KeyNotFoundException">No such job, or the job has no such resume version.</exception>
    /// <exception cref="ResumeUnavailableException">The job is not analyzed, or its master resume cannot be read.</exception>
    public async Task<AtsEstimate> EstimateAsync(Guid jobId, Guid? resumeVersionId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken) ?? throw new KeyNotFoundException("Job not found.");
        RequireAnalysis(job);
        ResumeVersion? version = null;
        if (resumeVersionId is { } id)
        {
            version = (await resumes.GetAsync(id, cancellationToken))?.WithChangeIds();
            if (version is null || version.JobId != job.Id) throw new KeyNotFoundException("This job has no such resume version.");
        }

        var path = version?.MasterPath ?? (await settings.GetAsync(cancellationToken)).MasterResumeFor(job.ResolveCountryCode());
        var master = await ReadMasterAsync(path, cancellationToken);
        var tailored = version is null ? null : TailoredText.Apply(master.Paragraphs, version.AcceptedChanges());
        return await EstimateAsync(job, version, path, master, tailored, cancellationToken);
    }

    /// <summary>The estimate of the master (<paramref name="tailored"/> null) or of the tailored text, for a job that is analyzed.</summary>
    internal async Task<AtsEstimate> EstimateAsync(Job job, ResumeVersion? version, string path, ResumeDocument master, TailoredText.Result? tailored,
        CancellationToken cancellationToken)
    {
        RequireAnalysis(job);
        IReadOnlyList<(string Text, string? Style)> paragraphs = tailored is null
            ? master.Paragraphs.Select(p => (p.DisplayText ?? p.Text, p.Style)).ToList()
            : tailored.Paragraphs.Select(p => (p.Text, p.Style)).ToList();
        // A tailored copy is always a Word document, also when the master is a PDF.
        var file = tailored is null ? Path.GetFileName(path) : Path.ChangeExtension(Path.GetFileName(path), ".docx");
        var input = new AtsEstimator.Input(AtsKeywordMap.From(job.Analysis), paragraphs, await facts.ListVerifiedAsync(cancellationToken),
            (guidance ?? CountryGuidance.BuiltIn).Get(version?.CountryCode ?? job.ResolveCountryCode()), Layout(path), file);
        return AtsEstimator.Estimate(input, tailored is null ? AtsEstimate.Master : AtsEstimate.Tailored, tailored is null ? null : version?.Id,
            (clock ?? TimeProvider.System).GetUtcNow());
    }

    /// <exception cref="ResumeUnavailableException">No master resume at this path, or it cannot be read.</exception>
    internal async Task<ResumeDocument> ReadMasterAsync(string? path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new ResumeUnavailableException("No master resume is on file for this job. Upload one in Settings.");
        try
        {
            return await documents.ReadAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The master resume {File} could not be read for an estimate", Path.GetFileName(path));
            throw new ResumeUnavailableException("The master resume could not be read. It may be damaged, protected or open in another program.", ex);
        }
    }

    private static void RequireAnalysis(Job job)
    {
        if (job.Analysis is null)
            throw new ResumeUnavailableException("Analyze the job first: the estimate compares your resume with the skills the analysis read in the posting.");
    }

    private ResumeLayout? Layout(string path)
    {
        if (layouts is null) return null;
        try
        {
            return layouts.Inspect(path);
        }
        catch (Exception ex)
        {
            // The checks that need the layout say that they were not made; the rest of the estimate stands.
            logger.LogWarning(ex, "The layout of {File} could not be read", Path.GetFileName(path));
            return null;
        }
    }
}
