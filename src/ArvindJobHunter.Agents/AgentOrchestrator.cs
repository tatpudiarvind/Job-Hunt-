using System.Diagnostics;
using ArvindJobHunter.Agents.Tools;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Domain;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Agents;

public sealed record JobPipelineResult(AgentRun Run, Job Job, ResumeVersion? Resume, EmailDraft? CoverLetter, ApprovalRequest? ResumeApproval)
{
    /// <summary>What was not produced or was left out, and why, in words for the user. Empty when nothing was.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>A drafted email, and what was left out of the model's draft and why.</summary>
public sealed record DraftedEmail(EmailDraft Draft, IReadOnlyList<string> Notes);

/// <summary>An agent workflow failed after its run was recorded. The run, including the failed tool call, is persisted as FAILED.</summary>
public sealed class AgentRunFailedException(Guid runId, string message, Exception innerException) : InvalidOperationException(message, innerException)
{
    public Guid RunId { get; } = runId;
}

/// <summary>
/// The job was deleted while a run was working on it. What the run found is not saved from then on: saving it would
/// bring the deleted job back, or leave an application, a resume version or a letter for a job that is not there.
/// </summary>
public sealed class JobDeletedDuringRunException() : InvalidOperationException(
    "The job was deleted while this run was working on it, so nothing more was saved for it.");

/// <summary>The job has no analysis, so there is nothing to work a score out from. No run is started.</summary>
public sealed class JobNotAnalysedException() : InvalidOperationException(
    "This job has not been analysed yet, so there is nothing to work a score out from. Analyse it first.");

/// <summary>Nothing about the candidate is verified, so nothing may be written about them. No run is started and no model is called.</summary>
public sealed class NoVerifiedFactsException() : InvalidOperationException(
    "No fact about you is verified yet, and an email is written only from verified facts. Verify the ones you want to use on the Profile page, then try again.");

/// <summary>
/// Owns sequencing and state for agent workflows. Agents/tools only propose structured outputs;
/// the orchestrator persists them and requests approvals. It never executes side effects.
/// </summary>
public sealed class AgentOrchestrator(
    ToolRegistry tools,
    ILlmProviderResolver llmResolver,
    IRuntimeSettingsProvider settings,
    JobService jobs,
    ApplicationService applications,
    CandidateFactService facts,
    CandidateProfileService profiles,
    ResumeService resumes,
    EmailDraftService emails,
    AgentRunService runs,
    AuditService audit,
    ILogger<AgentOrchestrator> logger,
    IJobSearchPreferencesProvider? searchPreferences = null,
    JobDiscoveryDefaults? discoveryDefaults = null)
{
    public async Task<JobPipelineResult> AnalyzeAndMatchAsync(Guid jobId, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken) ?? throw new KeyNotFoundException("Job not found.");
        var session = await StartAsync("JobAnalysisAgent", "AnalyzeAndMatch", job, userId, cancellationToken);
        try
        {
            job = await AnalyzeAndMatchCoreAsync(job, session, userId, cancellationToken);
            session.Run = session.Run.Complete();
            return new JobPipelineResult(session.Run, job, null, null, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            session.Run = session.Run.Fail("Cancelled: the request was aborted before the run completed.");
            throw;
        }
        catch (Exception ex)
        {
            session.Run = session.Run.Fail(ex.Message);
            throw new AgentRunFailedException(session.Run.Id, ex.Message, ex);
        }
        finally
        {
            await FinishAsync(session, userId);
        }
    }

    /// <summary>
    /// Works the fit out again from the analysis that is stored, with the job, the verified skills and the search
    /// preferences as they are now. No model is asked: reading the posting is the work of a model, the score is
    /// fixed rules. This is how a score follows a change that was made after the job was analysed.
    /// </summary>
    public async Task<JobPipelineResult> UpdateScoreAsync(Guid jobId, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken) ?? throw new KeyNotFoundException("Job not found.");
        if (job.Analysis is not { } stored) throw new JobNotAnalysedException();
        var session = await StartAsync("JobAnalysisAgent", "UpdateScore", job, userId, cancellationToken);
        try
        {
            job = await MatchCoreAsync(job, stored, analysedNow: false, session, userId, cancellationToken);
            session.Run = session.Run.Complete();
            return new JobPipelineResult(session.Run, job, null, null, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            session.Run = session.Run.Fail("Cancelled: the request was aborted before the run completed.");
            throw;
        }
        catch (Exception ex)
        {
            session.Run = session.Run.Fail(ex.Message);
            throw new AgentRunFailedException(session.Run.Id, ex.Message, ex);
        }
        finally
        {
            await FinishAsync(session, userId);
        }
    }

    public async Task<JobPipelineResult> PrepareApplicationAsync(Guid jobId, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken) ?? throw new KeyNotFoundException("Job not found.");
        var session = await StartAsync("ApplicationPreparationAgent", "PrepareApplication", job, userId, cancellationToken);
        ResumeVersion? resume = null;
        EmailDraft? letter = null;
        var notes = new List<string>();
        try
        {
            job = await EnsureMatchedAsync(job, session, userId, cancellationToken);

            var verified = await facts.ListVerifiedAsync(cancellationToken);
            var profile = await profiles.GetCurrentAsync(cancellationToken);

            var countryCode = job.ResolveCountryCode();
            var masterPath = session.Settings.MasterResumeFor(countryCode);
            var resumeDoc = await InvokeAsync<ReadResumeInput, ResumeDocument>(session, "ReadResumeTool", new ReadResumeInput(masterPath), cancellationToken);
            if (!resumeDoc.Succeeded || resumeDoc.Value is null)
            {
                // The file is there and could not be read: it is damaged, protected, or open in another program.
                // Carrying on with an empty document would tell the user that no master resume is set.
                notes.Add($"No resume change was proposed. The master resume could not be read: {resumeDoc.Error}");
                logger.LogWarning("Agent run {RunId}: the master resume for job {JobId} could not be read ({Reason})", session.Run.Id, job.Id, resumeDoc.Error);
            }
            else
            {
                var changes = await InvokeAsync<CustomizeResumeInput, ResumeChangeProposal>(session, "CustomizeResumeTool",
                    new CustomizeResumeInput(job, job.Match!, resumeDoc.Value, verified), cancellationToken);
                // A resume version exists only for changes that passed the checks. When none did, there is nothing to
                // review, and the user is told why instead. Approval is asked for once the user has accepted changes.
                if (changes.Succeeded && changes.Value is { Changes.Count: > 0 } proposal)
                {
                    // The model took its time. A job that was deleted meanwhile gets no resume version.
                    await ThrowIfDeletedAsync(job.Id, cancellationToken);
                    resume = await resumes.ProposeAsync(job.Id, proposal.Changes, userId, cancellationToken, countryCode);
                    if (proposal.LeftOut > 0) notes.Add(changes.Summary);
                }
                else
                {
                    notes.Add(changes.Succeeded ? changes.Summary : $"No resume change was proposed. {changes.Error}");
                    logger.LogInformation("Agent run {RunId}: no resume changes proposed for job {JobId} ({Reason})", session.Run.Id, job.Id, changes.Error ?? changes.Summary);
                }
            }

            var email = await InvokeAsync<GenerateEmailInput, GeneratedEmail>(session, "GenerateCoverLetterTool",
                new GenerateEmailInput(job, job.Match!, profile?.Name ?? "Candidate", "COVER_LETTER", null, verified, profile?.CurrentRole), cancellationToken);
            // Again after the model's second answer: no letter for a job that is gone, and no application made anew
            // for it. Deleting a job deletes its application, and this would bring one back with nothing to belong to.
            await ThrowIfDeletedAsync(job.Id, cancellationToken);
            if (email.Succeeded && email.Value is not null)
            {
                letter = await emails.CreateAsync(job.Id, "COVER_LETTER", "", email.Value.Subject, email.Value.Body, userId, cancellationToken);
                if (email.Value.LeftOut is { Count: > 0 } leftOut) notes.Add(LeftOutNote("The cover letter", leftOut));
            }
            else
            {
                notes.Add($"No cover letter was drafted. {email.Error}");
            }

            var application = await applications.EnsureForJobAsync(job.Id, cancellationToken);
            if (resume is not null) application = application.WithResume(resume.Id);
            if (letter is not null) application = application.WithCoverLetter(letter.Id);
            await applications.SaveAsync(application, cancellationToken);
            // Preparing again starts over only when it has something new to show. When nothing was proposed this
            // time, an application that already has a resume stays where it is instead of stepping back.
            if (resume is not null || application.Status == ApplicationStatus.MATCHED)
            {
                application = await applications.TryAdvanceAsync(application, ApplicationStatus.SHORTLISTED, "Application preparation started.", userId, cancellationToken);
            }

            // The history says that resume changes were proposed only when they were. They wait for the user's
            // decisions; approval is asked for from the job page once some are accepted.
            if (resume is not null)
            {
                await applications.TryAdvanceAsync(application, ApplicationStatus.RESUME_PREPARED, "Resume changes proposed.", userId, cancellationToken);
            }

            session.Run = session.Run.Complete();
            // No approval yet: the user accepts or rejects each change first, then asks for approval of the accepted ones.
            return new JobPipelineResult(session.Run, job, resume, letter, null) { Notes = notes };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            session.Run = session.Run.Fail("Cancelled: the request was aborted before the run completed.");
            throw;
        }
        catch (Exception ex)
        {
            session.Run = session.Run.Fail(ex.Message);
            throw new AgentRunFailedException(session.Run.Id, ex.Message, ex);
        }
        finally
        {
            await FinishAsync(session, userId);
        }
    }

    /// <summary>Drafts an email to a recruiter. <see cref="DraftedEmail.Notes"/> names the sentences of the draft that were left out, and why.</summary>
    public async Task<DraftedEmail> DraftRecruiterEmailAsync(Guid jobId, string recipient, Guid userId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken) ?? throw new KeyNotFoundException("Job not found.");
        if ((await facts.ListVerifiedAsync(cancellationToken)).Count == 0) throw new NoVerifiedFactsException();
        var session = await StartAsync("EmailAgent", "DraftRecruiterEmail", job, userId, cancellationToken);
        try
        {
            job = await EnsureMatchedAsync(job, session, userId, cancellationToken);
            var verified = await facts.ListVerifiedAsync(cancellationToken);
            var profile = await profiles.GetCurrentAsync(cancellationToken);
            var email = await InvokeAsync<GenerateEmailInput, GeneratedEmail>(session, "GenerateCoverLetterTool",
                new GenerateEmailInput(job, job.Match!, profile?.Name ?? "Candidate", "RECRUITER", recipient, verified, profile?.CurrentRole), cancellationToken);
            if (!email.Succeeded || email.Value is null) throw new InvalidOperationException($"Email generation failed: {email.Error ?? "no output"}");
            await ThrowIfDeletedAsync(job.Id, cancellationToken);
            var draft = await emails.CreateAsync(job.Id, "RECRUITER", recipient, email.Value.Subject, email.Value.Body, userId, cancellationToken);
            session.Run = session.Run.Complete();
            return new DraftedEmail(draft, email.Value.LeftOut is { Count: > 0 } leftOut ? [LeftOutNote("The email", leftOut)] : []);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            session.Run = session.Run.Fail("Cancelled: the request was aborted before the run completed.");
            throw;
        }
        catch (Exception ex)
        {
            session.Run = session.Run.Fail(ex.Message);
            throw new AgentRunFailedException(session.Run.Id, ex.Message, ex);
        }
        finally
        {
            await FinishAsync(session, userId);
        }
    }

    /// <summary>
    /// Stops a run whose job is no longer stored, before it writes something for that job. A model call takes seconds,
    /// and the user can delete the job in that time; what is checked here is read again right before each write.
    /// </summary>
    private async Task ThrowIfDeletedAsync(Guid jobId, CancellationToken cancellationToken)
    {
        if (await jobs.GetAsync(jobId, cancellationToken) is null) throw new JobDeletedDuringRunException();
    }

    private static string LeftOutNote(string what, IReadOnlyList<string> leftOut) =>
        $"{what} leaves out {leftOut.Count} sentence(s) of the draft that stated what no verified fact states: {GenerateCoverLetterTool.Quote(leftOut)} " +
        "If one is true, add the fact on the Profile page, verify it, and draft again.";

    private async Task<AgentSession> StartAsync(string agent, string workflow, Job job, Guid userId, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var llm = await llmResolver.ResolveAsync(cancellationToken);
        var run = AgentRun.Start(agent, workflow, job.Id, current.Mode, userId, llm.Name);
        await runs.SaveAsync(run, cancellationToken);
        logger.LogInformation("Agent run {RunId} started: {Agent}/{Workflow} for job {JobId} \"{JobTitle}\" at {Company} (LLM {LlmProvider}, {Mode} mode)",
            run.Id, agent, workflow, job.Id, job.Title, job.Company, llm.Name, current.Mode);
        return new AgentSession(new ToolContext(userId, current.Mode, llm, run), current);
    }

    /// <summary>Always persists and audits the final run state, even when the request was cancelled.</summary>
    private async Task FinishAsync(AgentSession session, Guid userId)
    {
        if (session.Run.Status == AgentRunStatus.RUNNING) session.Run = session.Run.Fail("The run ended without completing.");
        var run = session.Run;
        logger.Log(run.Status == AgentRunStatus.COMPLETED ? LogLevel.Information : LogLevel.Warning,
            "Agent run {RunId} {Status} after {ElapsedMs} ms with {ToolCalls} tool call(s){Error}",
            run.Id, run.Status, session.Elapsed.ElapsedMilliseconds, run.ToolCalls.Count, run.Error is null ? "" : $": {run.Error}");
        await runs.SaveAsync(run, CancellationToken.None);
        await audit.RecordAsync(userId, "AGENT_RUN_" + run.Status, "AgentRun", run.Id.ToString(), run.Status.ToString(), run.Error, CancellationToken.None);
    }

    private async Task<ToolResult<TOutput>> InvokeAsync<TInput, TOutput>(AgentSession session, string toolName, TInput input, CancellationToken cancellationToken)
    {
        var (result, run) = await ToolInvoker.InvokeAsync(tools.Get<TInput, TOutput>(toolName), input, session.Context, cancellationToken, logger);
        session.Run = run;
        return result;
    }

    /// <summary>
    /// A stored match is a snapshot of the skills that were verified when the job was matched. It is out of date
    /// <list type="bullet">
    /// <item>once a skill it names is no longer verified (the user withdrew it, or it was set back for review):
    /// used as it stands, it would carry that claim into a resume change, a cover letter or an email;</item>
    /// <item>once a skill was verified after the job was matched: used as it stands, it would leave that skill out,
    /// and a user who verified facts because "Prepare application" asked for it would get nothing for it.</item>
    /// </list>
    /// </summary>
    private async Task<bool> MatchIsOutOfDateAsync(Job job, CancellationToken cancellationToken)
    {
        if (job.Match is not { } match) return true;
        var verifiedSkills = (await facts.ListVerifiedAsync(cancellationToken)).Where(f => f.FactType == "SKILL").ToList();
        var names = verifiedSkills.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return match.MatchedSkills.Any(skill => !names.Contains(skill)) || verifiedSkills.Any(f => f.VerifiedAt > match.MatchedAt);
    }

    /// <summary>
    /// A job that was never analysed is analysed and matched. A job whose match is out of date is matched again from
    /// the analysis that is stored, which asks no model and sends nothing.
    /// </summary>
    private async Task<Job> EnsureMatchedAsync(Job job, AgentSession session, Guid userId, CancellationToken cancellationToken)
    {
        if (job.Analysis is not { } stored) return await AnalyzeAndMatchCoreAsync(job, session, userId, cancellationToken);
        return await MatchIsOutOfDateAsync(job, cancellationToken) ? await MatchCoreAsync(job, stored, analysedNow: false, session, userId, cancellationToken) : job;
    }

    private async Task<Job> AnalyzeAndMatchCoreAsync(Job job, AgentSession session, Guid userId, CancellationToken cancellationToken)
    {
        var analysis = await InvokeAsync<AnalyzeJobInput, JobAnalysis>(session, "AnalyzeJobTool", new AnalyzeJobInput(job), cancellationToken);
        if (!analysis.Succeeded || analysis.Value is null) throw new InvalidOperationException($"Job analysis failed: {analysis.Error ?? "no output"}");
        return await MatchCoreAsync(job, analysis.Value, analysedNow: true, session, userId, cancellationToken);
    }

    private async Task<Job> MatchCoreAsync(Job job, JobAnalysis analysis, bool analysedNow, AgentSession session, Guid userId, CancellationToken cancellationToken)
    {
        var statusAtStart = job.Status;
        // A model may have taken its time. The fit is worked out by fixed rules from the job as it is stored now, so
        // that a sponsorship status the user set meanwhile counts, with the facts and the preferences as they are now.
        var latest = await jobs.GetAsync(job.Id, cancellationToken) ?? throw new JobDeletedDuringRunException();
        var verified = await facts.ListVerifiedAsync(cancellationToken);
        var saved = (searchPreferences is null ? new JobSearchPreferences() : await searchPreferences.GetAsync(cancellationToken)).Normalized();
        var profile = await profiles.GetCurrentAsync(cancellationToken);
        var effective = EffectiveJobSearchPreferences.From(saved, discoveryDefaults);
        var match = await InvokeAsync<MatchJobInput, JobMatch>(session, "MatchJobTool",
            new MatchJobInput(latest.WithAnalysis(analysis), analysis, verified, effective, saved.SponsorshipMode, profile?.CurrentRole, DateTimeOffset.UtcNow),
            cancellationToken);
        if (!match.Succeeded || match.Value is null) throw new InvalidOperationException($"Job matching failed: {match.Error ?? "no output"}");
        var scored = match.Value;
        // The role the title matched, as the user's roles stand now; kept on the job so that it can be counted by role.
        var family = RoleFamilyMatch.FamilyOf(scored, effective.RoleFamilies);
        // The analysis and the match are written onto the job as it is stored now, so that what was saved meanwhile
        // (a sponsorship status the user set, a recruiter contact, a country) is kept, and a job that was deleted
        // meanwhile is not brought back. A job the user dismissed meanwhile stays dismissed, and a new score alone
        // brings no dismissed job back: only analysing it does, and then the reason it was dismissed for goes.
        // From which score a job counts as qualified is the user's setting; the configuration gives the starting value.
        var threshold = JobFitScoring.QualifyingScore(saved.MinimumFitScore, session.Settings.QualificationThreshold);
        job = await jobs.UpdateAsync(job.Id, stored =>
        {
            var matched = stored.WithAnalysis(analysis).WithMatch(scored, threshold) with { RoleFamily = family };
            var staysDismissed = stored.Status == JobStatus.DISMISSED && (!analysedNow || statusAtStart != JobStatus.DISMISSED);
            return staysDismissed ? matched with { Status = JobStatus.DISMISSED } : matched with { Dismissal = null };
        }, cancellationToken) ?? throw new JobDeletedDuringRunException();
        logger.LogInformation("Job {JobId} scored {Score}/100 against threshold {Threshold} → {Status} (matched: {Matched}; missing: {Missing})",
            job.Id, scored.Score, threshold, job.Status,
            string.Join(", ", scored.MatchedSkills), scored.MissingSkills.Count == 0 ? "none" : string.Join(", ", scored.MissingSkills));

        var application = await applications.EnsureForJobAsync(job.Id, cancellationToken);
        await applications.TryAdvanceAsync(application, ApplicationStatus.MATCHED, $"Match score {scored.Score}.", userId, cancellationToken);
        return job;
    }

    /// <summary>Mutable holder so every tool call is kept on the run, even when a later step throws.</summary>
    private sealed class AgentSession(ToolContext context, RuntimeSettings settings)
    {
        public AgentRun Run { get; set; } = context.Run;
        public RuntimeSettings Settings { get; } = settings;
        public ToolContext Context => context with { Run = Run };
        public Stopwatch Elapsed { get; } = Stopwatch.StartNew();
    }
}
