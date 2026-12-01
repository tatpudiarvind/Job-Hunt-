using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

public sealed class ResumeService(
    IRepository<ResumeVersion> repository,
    ApprovalService approvals,
    IRuntimeSettingsProvider settings,
    IResumeDocumentService documents,
    AuditService audit,
    ResumeEvidenceCheck evidence,
    ApplicationService applications,
    ILogger<ResumeService> logger,
    ITemplateFidelityChecker? fidelity = null,
    CountryGuidance? guidance = null,
    IJobSearchPreferencesProvider? preferences = null)
{
    private CountryGuidance Countries => guidance ?? CountryGuidance.BuiltIn;

    // Read with an id for each change: a version stored before changes had ids gets them the same way each time.
    public async Task<IReadOnlyList<ResumeVersion>> ListAsync(CancellationToken cancellationToken) =>
        (await repository.ListAsync(cancellationToken)).OrderByDescending(r => r.CreatedAt).Select(r => r.WithChangeIds()).ToList();

    public async Task<ResumeVersion?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await repository.GetAsync(id, cancellationToken))?.WithChangeIds();

    public async Task<ResumeVersion> ProposeAsync(Guid jobId, IReadOnlyList<ResumeChange> changes, Guid userId, CancellationToken cancellationToken, string? countryCode = null)
    {
        var current = await settings.GetAsync(cancellationToken);
        var code = CountryProfiles.Normalize(countryCode);
        if (code is not null)
        {
            var spelling = Countries.Get(code).Spelling;
            changes = changes.Select(c => CountryResumeAdvisor.ToSpelling(c, spelling)).ToList();
        }
        var template = code is not null && current.CountryResumePaths.ContainsKey(code) ? ResumeTemplateChoice.CountryTemplate : ResumeTemplateChoice.KeepMasterTemplate;
        var version = ResumeVersion.Propose(jobId, current.MasterResumeFor(code), changes, code) with { Template = template };
        await repository.UpsertAsync(version, cancellationToken);
        logger.LogInformation("Resume version {VersionId} proposed for job {JobId} with {ChangeCount} change(s)", version.Id, jobId, changes.Count);
        await audit.RecordAsync(userId, "RESUME_PROPOSED", "ResumeVersion", version.Id.ToString(), "PROPOSED", $"{changes.Count} change(s)", cancellationToken);
        return version;
    }

    /// <summary>
    /// Puts the accepted changes of a resume version up for approval. Refused, with the reason, when no change is
    /// accepted, or when the evidence they name is not verified now or does not state what they say; that can happen
    /// when approval is asked for again some time after the changes were proposed.
    /// </summary>
    /// <exception cref="ApprovalViolationException">No change is accepted, or an accepted change does not rest on what is verified now.</exception>
    public async Task<ApprovalRequest?> RequestApprovalAsync(Guid versionId, Guid userId, CancellationToken cancellationToken)
    {
        var version = await GetAsync(versionId, cancellationToken);
        if (version is null)
        {
            logger.LogWarning("Resume approval requested for version {VersionId}, but the version was not found", versionId);
            return null;
        }

        var accepted = version.AcceptedChanges();
        if (accepted.Count == 0)
            throw new ApprovalViolationException("No change is accepted yet. Accept the changes you want in your resume, then ask for approval.");

        if (await evidence.ProblemAsync(version, cancellationToken) is { } problem)
        {
            logger.LogWarning("Resume approval for version {VersionId} was not requested: {Reason}", versionId, problem);
            throw new ApprovalViolationException(problem);
        }

        var summary = $"Apply {accepted.Count} resume change(s) for job {version.JobId}";
        var rejected = version.Changes.Count(c => c.Decision == ResumeChange.Rejected);
        var undecided = version.Changes.Count(c => c.Decision == ResumeChange.Proposed);
        if (rejected + undecided > 0) summary += $". Left out: {rejected} rejected and {undecided} undecided change(s)";
        // What the approval covers, so that the Approvals page shows it.
        summary += "\n\nChanges:\n" + string.Join("\n", accepted.Select(c => $"- {c.Id} {c.Section}: “{Shorten(c.OldText)}” → “{Shorten(c.NewText)}”"));
        if (MasterResumeLayout.WarningFor(version.MasterPath) is { } layoutWarning) summary += $"\n\nWarning: {layoutWarning}";
        else if (await CheckFidelityAsync(version, cancellationToken) is { TemplatePreserved: false } report)
            summary += "\n\nTemplate check:\n- " + string.Join("\n- ", report.Issues);
        if (version.CountryCode is not null && await CountryIssuesAsync(version, cancellationToken) is { Count: > 0 } countryIssues)
            summary += $"\n\n{Countries.Get(version.CountryCode).Name} conventions:\n- " + string.Join("\n- ", countryIssues);
        var payload = version.PayloadForApproval();
        var approval = await approvals.RequestAsync(
            ApprovalActionType.APPLY_RESUME_CHANGES, nameof(ResumeVersion), version.Id, payload,
            summary, userId, cancellationToken);
        // Saved onto the version as it is stored now. A decision made meanwhile, in another window, changed what is
        // accepted: the approval would cover changes the user no longer accepts, so it is withdrawn instead.
        var linked = false;
        await repository.UpdateAsync(version.Id, stored =>
        {
            if (stored.PayloadForApproval() != payload) return stored;
            linked = true;
            return stored.WithChangeIds().WithApproval(approval.Id);
        }, cancellationToken);
        if (!linked)
        {
            await approvals.InvalidateForTargetAsync(version.Id, "The accepted resume changes changed while approval was being asked for.", userId, cancellationToken);
            throw new ApprovalViolationException("The accepted changes changed while approval was being asked for. Look at them again, then ask for approval.");
        }

        if (await applications.GetByJobAsync(version.JobId, cancellationToken) is { } application)
            await applications.TryAdvanceAsync(application, ApplicationStatus.AWAITING_APPROVAL, "Awaiting approval of resume changes.", userId, cancellationToken);
        logger.LogInformation("Approval {ApprovalId} requested for {Accepted} accepted change(s) of resume version {VersionId}", approval.Id, accepted.Count, versionId);
        return approval;
    }

    /// <summary>
    /// Records the user's decision on one change of a resume version: ACCEPTED, REJECTED, or PROPOSED to undecide.
    /// A change is accepted only while the facts it names are verified and it states nothing they do not. When the
    /// accepted changes change, an approval asked for earlier no longer covers them and is withdrawn.
    /// </summary>
    /// <exception cref="ArgumentException">Not one of the three decisions.</exception>
    /// <exception cref="KeyNotFoundException">The version has no such change.</exception>
    /// <exception cref="InvalidOperationException">The tailored resume was already written.</exception>
    /// <exception cref="ApprovalViolationException">The change cannot be accepted: its evidence is not what is verified now.</exception>
    public async Task<ResumeVersion?> DecideAsync(Guid versionId, string changeId, string? decision, Guid userId, CancellationToken cancellationToken)
    {
        var version = await GetAsync(versionId, cancellationToken);
        if (version is null) return null;
        var status = (decision ?? "").Trim().ToUpperInvariant();
        if (status is not (ResumeChange.Accepted or ResumeChange.Rejected or ResumeChange.Proposed))
            throw new ArgumentException($"A change is {ResumeChange.Accepted}, {ResumeChange.Rejected} or {ResumeChange.Proposed}.");
        var change = version.Changes.FirstOrDefault(c => c.Id == changeId) ?? throw new KeyNotFoundException($"This resume version has no change {changeId}.");
        if (version.Status == ResumeVersionStatus.GENERATED)
            throw new InvalidOperationException("This tailored resume was already written. Choose “Prepare application” again to change it.");
        if ((change.Decision ?? ResumeChange.Accepted) == status) return version;
        if (status == ResumeChange.Accepted && await evidence.ProblemAsync(version, change, cancellationToken) is { } problem)
            throw new ApprovalViolationException(problem);

        // Recorded onto the version as it is stored now, so that a decision or an approval saved meanwhile stays.
        var now = DateTimeOffset.UtcNow;
        ResumeVersion? before = null, updated = null;
        await repository.UpdateAsync(versionId, stored =>
        {
            before = stored.WithChangeIds();
            if (before.Status == ResumeVersionStatus.GENERATED) return stored;
            updated = before.WithDecision(changeId, status, now);
            return updated;
        }, cancellationToken);
        if (before is null) return null;
        if (updated is null)
            throw new InvalidOperationException("This tailored resume was already written. Choose “Prepare application” again to change it.");
        if (updated.PayloadForApproval() != before.PayloadForApproval())
        {
            await approvals.InvalidateForTargetAsync(version.Id, "The accepted resume changes changed after approval was asked for.", userId, cancellationToken);
            await BackToPreparingAsync(version, "The accepted resume changes changed; approval is asked for again.", userId, cancellationToken);
        }

        var action = status switch { ResumeChange.Accepted => "RESUME_CHANGE_ACCEPTED", ResumeChange.Rejected => "RESUME_CHANGE_REJECTED", _ => "RESUME_CHANGE_REOPENED" };
        await audit.RecordAsync(userId, action, nameof(ResumeVersion), version.Id.ToString(), "SUCCESS", $"{changeId} ({change.Section})", cancellationToken);
        logger.LogInformation("Resume version {VersionId}: change {ChangeId} is {Decision}", version.Id, changeId, status);
        return updated;
    }

    /// <summary>
    /// An application awaiting the approval of these resume changes, or holding it, goes back to RESUME_PREPARED: the
    /// approval covered other changes. Anywhere else in the pipeline it stays where it is, and so it does when it goes
    /// ahead with another version of the resume.
    /// </summary>
    private async Task BackToPreparingAsync(ResumeVersion version, string reason, Guid userId, CancellationToken cancellationToken)
    {
        if (await applications.GetByJobAsync(version.JobId, cancellationToken) is { Status: ApplicationStatus.AWAITING_APPROVAL or ApplicationStatus.APPROVED } application
            && application.UsesResume(version.Id))
            await applications.TryAdvanceAsync(application, ApplicationStatus.RESUME_PREPARED, reason, userId, cancellationToken);
    }

    public async Task<ResumePreviewResponse?> PreviewAsync(Guid id, CancellationToken cancellationToken)
    {
        var version = await GetAsync(id, cancellationToken);
        if (version is null) return null;

        var previewPath = version.OutputPath;
        var generatedPreview = false;
        if (string.IsNullOrWhiteSpace(previewPath) || !File.Exists(previewPath))
        {
            if (string.IsNullOrWhiteSpace(version.MasterPath) || !File.Exists(version.MasterPath))
            {
                throw new FileNotFoundException("Master resume not found.", version.MasterPath);
            }

            var previewDirectory = Path.Combine(Path.GetTempPath(), "JobHunter", "resume-previews");
            Directory.CreateDirectory(previewDirectory);
            previewPath = Path.Combine(previewDirectory, $"{version.Id:N}-{Guid.NewGuid():N}.docx");
            await documents.ApplyChangesAsync(version.MasterPath, previewPath, version.AcceptedChanges(), cancellationToken);
            generatedPreview = true;
        }

        try
        {
            var previewDocument = await documents.ReadAsync(previewPath, cancellationToken);
            var report = TryCompare(version.MasterPath, previewPath);
            return new ResumePreviewResponse(
                version.Id,
                version.JobId,
                version.Status.ToString(),
                previewDocument.Paragraphs.Select(p => new ResumePreviewParagraph(p.Index, p.Text, p.Style)).ToList(),
                DateTimeOffset.UtcNow,
                report is null ? null : new TemplateFidelityResponse(report.TemplatePreserved, report.Issues, report.MasterPageEstimate, report.TailoredPageEstimate));
        }
        finally
        {
            if (generatedPreview)
            {
                try { File.Delete(previewPath); } catch { }
            }
        }
    }

    private TemplateFidelityReport? TryCompare(string masterPath, string tailoredPath)
    {
        if (fidelity is null) return null;
        try { return fidelity.Compare(masterPath, tailoredPath); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Template check failed for {Tailored}", tailoredPath);
            return null;
        }
    }

    /// <summary>Builds a temporary tailored copy (never the master) to compare it with the template.</summary>
    private async Task<TemplateFidelityReport?> CheckFidelityAsync(ResumeVersion version, CancellationToken cancellationToken)
    {
        if (fidelity is null || string.IsNullOrWhiteSpace(version.MasterPath) || !File.Exists(version.MasterPath)) return null;
        var directory = Path.Combine(Path.GetTempPath(), "JobHunter", "resume-previews");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{version.Id:N}-check-{Guid.NewGuid():N}.docx");
        try
        {
            await documents.ApplyChangesAsync(version.MasterPath, path, version.AcceptedChanges(), cancellationToken);
            return TryCompare(version.MasterPath, path);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException)
        {
            logger.LogWarning(ex, "Template check skipped for resume version {VersionId}", version.Id);
            return null;
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    /// <summary>Country rule check on the master text with the proposed changes applied in memory.</summary>
    public async Task<IReadOnlyList<string>> CountryIssuesAsync(ResumeVersion version, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(version.MasterPath) || !File.Exists(version.MasterPath)) return [];
        try
        {
            var document = await documents.ReadAsync(version.MasterPath, cancellationToken);
            var paragraphs = document.Paragraphs.Select(p =>
                version.AcceptedChanges().Aggregate(p.Text, (text, c) => c.OldText.Length > 0 && text.Contains(c.OldText, StringComparison.Ordinal) ? text.Replace(c.OldText, c.NewText, StringComparison.Ordinal) : text)).ToList();
            // A personal detail the user chose to include is not reported.
            var chosen = preferences is null ? [] : (await preferences.GetAsync(cancellationToken)).ResumePersonalDetails;
            return CountryResumeAdvisor.Check(paragraphs, Countries.Get(version.CountryCode), chosen);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException)
        {
            logger.LogWarning(ex, "Country check skipped for resume version {VersionId}", version.Id);
            return [];
        }
    }

    /// <summary>Switches the template; any earlier approval no longer matches and is invalidated.</summary>
    public async Task<ResumeVersion?> SetTemplateAsync(Guid id, ResumeTemplateChoice template, Guid userId, CancellationToken cancellationToken)
    {
        var version = await repository.GetAsync(id, cancellationToken);
        if (version is null) return null;
        if (version.Status == ResumeVersionStatus.GENERATED)
            throw new InvalidOperationException("This resume was already generated; prepare the application again to change its template.");
        var current = await settings.GetAsync(cancellationToken);
        string path;
        if (template == ResumeTemplateChoice.CountryTemplate)
        {
            if (version.CountryCode is null || !current.CountryResumePaths.ContainsKey(version.CountryCode))
                throw new InvalidOperationException($"No resume template is uploaded for {(version.CountryCode is null ? "this job's country" : Countries.Get(version.CountryCode).Name)}. Upload one in Settings.");
            path = current.MasterResumeFor(version.CountryCode);
        }
        else path = current.MasterResumePath;

        var updated = version.WithTemplate(template, path);
        await repository.UpsertAsync(updated, cancellationToken);
        await approvals.InvalidateForTargetAsync(version.Id, $"Template changed to {template}.", userId, cancellationToken);
        await BackToPreparingAsync(version, "The resume template changed; approval is asked for again.", userId, cancellationToken);
        await audit.RecordAsync(userId, "RESUME_TEMPLATE_CHANGED", "ResumeVersion", id.ToString(), "SUCCESS", $"{template}: {Path.GetFileName(path)}", cancellationToken);
        return updated;
    }

    public async Task SaveAsync(ResumeVersion version, CancellationToken cancellationToken)
    {
        await repository.UpsertAsync(version, cancellationToken);
        logger.LogInformation("Resume version {VersionId} saved for job {JobId}", version.Id, version.JobId);
    }

    private static string Shorten(string? text)
    {
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 120 ? line[..119] + "…" : line;
    }
}
