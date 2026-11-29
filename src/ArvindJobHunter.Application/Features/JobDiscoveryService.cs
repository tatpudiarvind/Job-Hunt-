using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

public sealed class JobDiscoveryService(
    IEnumerable<IJobDiscoverySource> sources,
    CandidateProfileService profiles,
    CandidateFactService facts,
    IJobSearchPreferencesProvider preferences,
    JobService jobs,
    AuditService audit,
    ILogger<JobDiscoveryService> logger,
    TimeProvider? clock = null,
    JobDiscoveryDefaults? defaults = null)
{
    /// <summary>A posting that names fewer skills the application knows than this gives no share to measure.</summary>
    public const int MinimumRequiredSkillsDetected = 3;

    private readonly TimeProvider time = clock ?? TimeProvider.System;

    // Which roles and countries a search covers while the user has saved none. They come from configuration; this class names none.
    private readonly JobDiscoveryDefaults starting = (defaults ?? JobDiscoveryDefaults.None).Normalized();

    // Technical terms used to detect what a posting actually requires, so skill coverage can be measured.
    private static readonly string[] TechVocabulary =
    [
        "C#", ".NET", ".NET Core", "ASP.NET", "ASP.NET Core", "Entity Framework", "Blazor", "WPF", "Java", "Spring Boot", "Kotlin", "Scala",
        "Python", "Django", "Flask", "FastAPI", "Golang", "Rust", "C++", "Ruby", "Ruby on Rails", "PHP", "Laravel", "Elixir",
        "JavaScript", "TypeScript", "Node.js", "React", "Angular", "Vue", "Next.js", "SwiftUI", "Objective-C", "Android", "iOS", "Flutter",
        "SQL", "SQL Server", "PostgreSQL", "MySQL", "MongoDB", "Redis", "Elasticsearch", "Cassandra", "DynamoDB", "Snowflake",
        "Kafka", "RabbitMQ", "Azure", "AWS", "GCP", "Docker", "Kubernetes", "Terraform", "Microservices", "REST API", "RESTful", "gRPC", "GraphQL",
        "CI/CD", "Machine Learning", "LLM", "RAG", "OpenAI", "Spark", "Hadoop", "Airflow", "dbt", "Linux"
    ];

    public async Task<JobDiscoveryResult> DiscoverAsync(Guid userId, int maxResults, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetCurrentAsync(cancellationToken);
        var verifiedFacts = await facts.ListVerifiedAsync(cancellationToken);
        var jobSearchPreferences = await preferences.GetAsync(cancellationToken);
        var effective = EffectiveJobSearchPreferences.From(jobSearchPreferences, starting);
        var request = BuildRequest(profile, verifiedFacts, jobSearchPreferences, effective, maxResults);
        var mode = request.SponsorshipMode;
        var minimum = request.MinimumSkillCoveragePercent;
        var notes = new List<string>();

        if (!sources.Any())
        {
            notes.Add("No public career sources are configured in this build.");
            return new JobDiscoveryResult([], 0, 0, 0, [], notes, mode) { MinimumSkillCoveragePercent = minimum };
        }

        // A search that ran on starting values says so, so that it is not taken for the user's own choice.
        if (effective.CountriesAreDefaults)
            notes.Add($"You have not chosen target countries, so the starting values were searched: {Listed(effective.Countries)}. Choose your own in Settings.");
        else if (effective.Countries.Count == 0)
            notes.Add("No target country is set, so postings from every country were considered. Choose countries in Settings.");
        if (effective.RolesAreDefaults)
            notes.Add($"You have not saved a role, so the starting values were used to rank the postings: {Listed(effective.RoleFamilies.Select(family => family.Name).ToList())}. Save your own in Settings.");

        var fetched = new List<DiscoveredJobPosting>();
        foreach (var source in sources)
        {
            try
            {
                fetched.AddRange(await source.SearchAsync(request, cancellationToken));
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException)
            {
                logger.LogWarning(ex, "Job discovery source {Source} failed", source.Name);
                notes.Add($"Source {source.Name} failed: {ex.Message}");
            }
        }

        if (request.Skills.Count == 0)
            notes.Add("You have no verified skill, so no share of skills could be worked out for any posting. Verify your skills on the Profile page.");

        var now = time.GetUtcNow();
        // Where each posting is, read once: from its location, or, when that names no place, from a sentence of its
        // description that says where the role is.
        var located = fetched
            .Select(posting =>
            {
                var where = LocationNormalizer.Locate(posting.Location, posting.Description);
                return (Posting: posting, Where: where, Scope: LocationNormalizer.Match(where, request.TargetRegions, request.IncludeRemoteWithoutArea, request.LocationKeywords));
            })
            .ToList();
        if (effective.CountriesMatchedByNameOnly.Count > 0)
            notes.Add($"{Listed(effective.CountriesMatchedByNameOnly)} {(effective.CountriesMatchedByNameOnly.Count == 1 ? "is" : "are")} not among the countries this app can tell from a city or another name, so only postings whose location has the name as you wrote it were found for {(effective.CountriesMatchedByNameOnly.Count == 1 ? "it" : "them")}.");
        // A remote role that names no place is not a role in every country. It is counted or left out as the user chose, and the result says which.
        var remoteWithoutArea = located.Count(posting => posting.Scope.Kind == LocationMatchKind.RemoteAreaNotStated);
        if (remoteWithoutArea > 0)
            notes.Add(request.IncludeRemoteWithoutArea
                ? $"{remoteWithoutArea} posting(s) are remote and do not say from where. They were treated as in scope, not as being in one of your countries. You can leave such postings out in Settings."
                : $"{remoteWithoutArea} posting(s) were left out because they are remote and do not say from where. You can count such postings in Settings.");
        var withoutPlace = located.Count(posting => posting.Scope.Kind == LocationMatchKind.NoPlace);
        if (withoutPlace > 0)
            notes.Add($"{withoutPlace} posting(s) were left out because this app could not tell where the role is, neither from their location nor from a sentence of their description. A place it does not know can be listed in Settings.");

        var inTargetCountries = located
            .Where(posting => posting.Scope.InScope)
            .Select(posting => new ReadPosting(posting.Posting, SponsorshipClassifier.Classify(posting.Posting.Title, posting.Posting.Description, posting.Posting.Location, posting.Posting.Source, posting.Posting.Url, now, posting.Posting.Company), posting.Where, posting.Scope))
            .ToList();
        var roles = new RoleSet([.. request.PreferredRoles, request.CurrentRole]);
        var rankedAll = inTargetCountries
            .Where(read => mode.Accepts(read.Sponsorship.Status))
            .Select(read => Rank(read, request, roles))
            .ToList();
        if (inTargetCountries.Count > rankedAll.Count)
        {
            // Nothing is left out without saying so, and why.
            notes.Add(mode == SponsorshipFilterMode.STRICT
                ? $"{inTargetCountries.Count - rankedAll.Count} posting(s) in your target countries were left out because they do not say that visa sponsorship is available. Your sponsorship setting is strict; change it in Settings to see them."
                : $"{inTargetCountries.Count - rankedAll.Count} posting(s) in your target countries were left out because they say that visa sponsorship is not available.");
        }

        var measured = rankedAll
            .Select(r => (Ranked: r, Coverage: MeasureSkillCoverage(r.Posting, request.Skills)))
            .OrderByDescending(m => m.Coverage.Percent)
            .ThenByDescending(m => m.Ranked.Score)
            .ThenBy(m => m.Ranked.Posting.Company, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var qualified = measured.Where(m => m.Coverage.Percent >= minimum).ToList();
        var existing = await jobs.ListAsync(cancellationToken);
        // Those with a share that could be worked out come first, closest first; the others follow. A posting that is
        // already one of the user's jobs is not "not imported": it stays where it is, and is not offered again.
        var belowAll = measured.Where(m => m.Coverage.Percent < minimum).OrderByDescending(m => m.Coverage.Measurable).ToList();
        var below = belowAll.Where(m => !existing.Any(job => SamePosting(job, m.Ranked.Posting))).ToList();
        if (below.Count > 0)
        {
            // Nothing is dropped without a word: how many, why, how many of them could not be measured at all, and where to change it.
            // Without a verified skill nothing can be measured, which the note above already says.
            var unmeasured = request.Skills.Count == 0 ? 0 : below.Count(m => !m.Coverage.Measurable);
            notes.Add($"{below.Count} posting(s) in scope were not imported because less than {minimum}% of the skills they name are among your verified skills."
                + (unmeasured > 0 ? $" {unmeasured} of them name{(unmeasured == 1 ? "s" : "")} fewer than {MinimumRequiredSkillsDetected} skills that this app knows, so no share could be worked out." : "")
                + " The closest are listed with this result. Change the minimum skill match in Settings to import such postings.");
        }

        if (belowAll.Count > below.Count)
            notes.Add($"{belowAll.Count - below.Count} of your jobs would not be imported now, because less than {minimum}% of the skills they name are among your verified skills. They stay in your list.");

        var imported = 0;
        var updated = 0;
        var skipped = 0;
        var persisted = new List<Job>();
        var ranked = new List<RankedDiscoveredJob>();
        // The limit of a run is on what the run brings in: postings that are new, or whose text has changed. One that is
        // already stored as it is costs nothing, so the best postings being stored does not keep the next ones out for good.
        var overLimit = 0;

        foreach (var rankedPosting in qualified.Select(m => m.Ranked))
        {
            var posting = rankedPosting.Posting;
            var duplicate = existing.FirstOrDefault(j => SamePosting(j, posting));
            if (imported + updated >= request.MaxResults && (duplicate is null || NeedsRefresh(duplicate, posting)))
            {
                overLimit++;
                continue;
            }

            ranked.Add(rankedPosting);
            if (duplicate is null)
            {
                // The new job's sponsorship evidence is read from the same text when it is created.
                var created = await jobs.CreateAsync(posting.Title, posting.Company, posting.Location, posting.Source, posting.Url, posting.Description, userId, cancellationToken);
                persisted.Add(created);
                imported++;
                existing = [.. existing, created];
                continue;
            }

            if (NeedsRefresh(duplicate, posting))
            {
                // The posting's text replaces the stored text of the job as it is stored now; whatever else was saved
                // on the job since the list was read stays.
                var refreshed = await jobs.UpdateAsync(duplicate.Id, stored => stored with
                {
                    Title = posting.Title,
                    Company = posting.Company,
                    Location = posting.Location,
                    Source = posting.Source,
                    Url = posting.Url,
                    Description = posting.Description,
                    // The changed text is read again. A status the user chose stays.
                    Sponsorship = SponsorshipClassifier.Reread(stored.Sponsorship, posting.Title, posting.Description, posting.Location, posting.Source, posting.Url, now, posting.Company),
                    UpdatedAt = now
                }, cancellationToken);
                // Deleted while the sources were being read: it is not brought back.
                if (refreshed is null) continue;
                persisted.Add(refreshed);
                updated++;
            }
            else
            {
                persisted.Add(duplicate);
                skipped++;
            }
        }

        if (overLimit > 0)
            notes.Add($"{overLimit} more posting(s) matched and were not imported because this run was limited to {request.MaxResults}. Search again to bring them in.");

        await audit.RecordAsync(userId, "JOB_DISCOVERY_COMPLETED", "Job", "search", "SUCCESS",
            $"Fetched={fetched.Count}; Ranked={ranked.Count}; Imported={imported}; Updated={updated}; Skipped={skipped}; Sponsorship={mode}", cancellationToken);
        logger.LogInformation("Job discovery completed: fetched={Fetched}, ranked={Ranked}, imported={Imported}, updated={Updated}, skipped={Skipped}, sponsorship={SponsorshipMode}",
            fetched.Count, ranked.Count, imported, updated, skipped, mode);

        if (qualified.Count == 0)
        {
            notes.Add(request.TargetRegions.Count == 0
                ? "No jobs were found with the current skill, role, and sponsorship filters."
                : $"No jobs were found for the countries searched ({Listed(request.TargetRegions)}) with the current skill, role, and sponsorship filters.");
        }

        return new JobDiscoveryResult(
            persisted.OrderByDescending(j => j.CreatedAt).ToList(),
            imported,
            updated,
            skipped,
            sources.Select(s => s.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
            notes,
            mode)
        {
            MinimumSkillCoveragePercent = minimum,
            BelowSkillThreshold = below.Count,
            Borderline = below.Take(JobDiscoveryResult.MaxBorderline)
                .Select(m => new BorderlinePosting(m.Ranked.Posting.Title, m.Ranked.Posting.Company, m.Ranked.Posting.Location, m.Ranked.Posting.Source, m.Ranked.Posting.Url,
                    m.Coverage.Measurable ? m.Coverage.Percent : null))
                .ToList()
        };
    }

    private static string Listed(IReadOnlyList<string> values) =>
        values.Count <= 6 ? string.Join(", ", values) : $"{string.Join(", ", values.Take(6))} and {values.Count - 6} more";

    /// <summary>A fetched posting together with what it says about sponsorship, where it is, and why that is where the user looks.</summary>
    private sealed record ReadPosting(DiscoveredJobPosting Posting, SponsorshipEvidence Sponsorship, NormalizedLocation Where, LocationMatch Scope);

    private static JobDiscoveryRequest BuildRequest(CandidateProfile? profile, IReadOnlyList<CandidateFact> facts, JobSearchPreferences preferences, EffectiveJobSearchPreferences effective, int maxResults)
    {
        var skills = facts.Where(f => f.FactType == "SKILL").Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var factPreferences = facts.Where(f => f.FactType == "PREFERENCE").Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // With no role family, saved or starting, the current role of the profile is the only role there is.
        var roleNames = effective.RoleFamilies.Count > 0 ? effective.RoleFamilies.Select(family => family.Name).ToList()
            : profile is null || string.IsNullOrWhiteSpace(profile.CurrentRole) ? [] : [profile.CurrentRole];
        // A title is compared with the name and with every alias of each family.
        var roleTerms = effective.RoleFamilies.Count > 0
            ? effective.RoleFamilies.SelectMany(family => family.Terms()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : roleNames;
        var mergedPreferences = factPreferences
            .Concat(roleNames)
            .Concat(string.IsNullOrWhiteSpace(preferences.WorkAuthorization) ? [] : [preferences.WorkAuthorization])
            .Concat(effective.WorkModes)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new JobDiscoveryRequest(
            profile?.CurrentRole,
            skills,
            mergedPreferences,
            roleTerms,
            effective.Countries,
            effective.WorkModes,
            preferences.EffectiveLinkedInProfileUrl,
            preferences.SponsorshipMode,
            Math.Clamp(maxResults, 1, 50),
            effective.PriorityCountries,
            effective.MinimumSkillCoveragePercent,
            effective.IncludeRemoteWithoutArea,
            effective.LocationKeywords);
    }

    private static RankedDiscoveredJob Rank(ReadPosting read, JobDiscoveryRequest request, RoleSet roles)
    {
        var posting = read.Posting;
        var haystack = $"{posting.Title}\n{posting.Description}\n{posting.Tags.Count switch { > 0 => string.Join(' ', posting.Tags), _ => string.Empty }}";
        var matchedSkills = request.Skills.Where(skill => ContainsPhrase(haystack, skill)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var role = roles.Best(posting.Title);
        var locationScore = LocationPoints(read.Scope.Kind);
        var priorityCountry = PriorityCountry(read.Where, request.PriorityRegions);
        var workMode = MatchedWorkMode(posting, request.WorkModes);
        var sponsorshipScore = SponsorshipScore(read.Sponsorship.Status, request.SponsorshipMode);
        var score = Math.Min(100, matchedSkills.Count * 12 + role.Points + PreferenceScore(posting, request.Preferences) + sponsorshipScore + locationScore
            + (priorityCountry is null ? 0 : PriorityCountryPoints) + (workMode is null ? 0 : WorkModePoints));
        var coverage = MeasureSkillCoverage(posting, request.Skills);
        var reasons = new List<string>();
        reasons.Add(coverage.Measurable
            ? $"Skill match: {coverage.Matched} of the {coverage.Asked} skills the posting names are among your verified skills ({coverage.Percent}%)"
            : $"Skill match could not be worked out: the posting names fewer than {MinimumRequiredSkillsDetected} skills that this app knows");
        if (matchedSkills.Count > 0) reasons.Add($"Matched skills: {string.Join(", ", matchedSkills.Take(6))}");
        if (role.Points > 0) reasons.Add(role.Full ? $"The title matches \"{role.Term}\"" : $"The title is close to \"{role.Term}\"");
        // Where the posting is, in the words it was read from. Without a target country the place tells no posting from another.
        if (read.Scope.Kind != LocationMatchKind.NoTargets) reasons.Add(read.Scope.Reason);
        if (priorityCountry is not null) reasons.Add($"In a priority country ({priorityCountry})");
        if (workMode is not null) reasons.Add($"Names a work mode you accept ({workMode})");
        if (sponsorshipScore > 0) reasons.Add(read.Sponsorship.Status == SponsorshipStatus.EXPLICITLY_AVAILABLE
            ? "The posting says that visa sponsorship is available."
            : "The posting says that visa sponsorship is possible or considered.");
        return new RankedDiscoveredJob(posting, score, matchedSkills, reasons);
    }

    private static int PreferenceScore(DiscoveredJobPosting posting, IReadOnlyList<string> preferences)
    {
        if (preferences.Count == 0) return 0;
        var haystack = $"{posting.Location}\n{posting.Description}";
        return Math.Min(15, preferences.Count(preference => ContainsPhrase(haystack, preference)) * 5);
    }

    /// <summary>
    /// What the place adds to a posting's rank. A posting in a target country ranks before one that only names a wider
    /// area, and that before a remote posting that names no place at all.
    /// </summary>
    private static int LocationPoints(LocationMatchKind kind) => kind switch
    {
        LocationMatchKind.Country => 10,
        LocationMatchKind.Area => 7,
        LocationMatchKind.Worldwide or LocationMatchKind.Keyword => 5,
        LocationMatchKind.RemoteAreaNotStated => 3,
        _ => 0
    };
    private const int PriorityCountryPoints = 5;
    private const int WorkModePoints = 8;

    /// <summary>The first priority country the posting is in, or null. A wider area or a remote role without a place is in no country.</summary>
    private static string? PriorityCountry(NormalizedLocation where, IReadOnlyList<string> priorityCountries) =>
        priorityCountries.FirstOrDefault(country => LocationNormalizer.Match(where, [country], includeRemoteWithoutArea: false).Kind == LocationMatchKind.Country);

    // How postings write each work mode.
    private static readonly Dictionary<string, string[]> WorkModeWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Remote"] = ["remote"],
        ["Hybrid"] = ["hybrid"],
        ["Onsite"] = ["onsite", "on-site", "on site", "in-office", "in office"]
    };

    /// <summary>The first of the accepted work modes that the posting names, or null.</summary>
    private static string? MatchedWorkMode(DiscoveredJobPosting posting, IReadOnlyList<string> workModes)
    {
        if (workModes.Count == 0) return null;
        var haystack = $"{posting.Title}\n{posting.Description}\n{posting.Location}";
        return workModes.FirstOrDefault(mode => (WorkModeWords.TryGetValue(mode, out var words) ? words : [mode]).Any(word => ContainsPhrase(haystack, word)));
    }

    /// <summary>What a posting says about sponsorship adds to its rank only while the user's setting considers it.</summary>
    private static int SponsorshipScore(SponsorshipStatus status, SponsorshipFilterMode mode) =>
        mode == SponsorshipFilterMode.OFF ? 0 : status switch
        {
            SponsorshipStatus.EXPLICITLY_AVAILABLE => 10,
            SponsorshipStatus.POSSIBLE_OR_CONSIDERED => 5,
            _ => 0
        };

    /// <summary>
    /// Whether a posting is where the user looks. The location decides; when it names no place, a sentence of the
    /// description that says where the role is. See <see cref="LocationNormalizer"/>.
    /// </summary>
    public static bool IsInTargetCountries(string? location, string? description, IReadOnlyList<string> countries, bool includeRemoteWithoutArea = true, IReadOnlyList<string>? keywords = null) =>
        LocationNormalizer.Match(LocationNormalizer.Locate(location, description), countries, includeRemoteWithoutArea, keywords).InScope;
    /// <summary>
    /// Which technical skills the stored postings in scope ask for, how often, and whether each is on the resume. A
    /// posting is in scope when it is in a target country and the user's sponsorship setting lets it through.
    /// Built from stored jobs only, so it reflects the postings collected so far rather than general market data.
    /// </summary>
    public async Task<SkillDemandReport> SkillDemandAsync(CancellationToken cancellationToken)
    {
        var saved = await preferences.GetAsync(cancellationToken);
        var effective = EffectiveJobSearchPreferences.From(saved, starting);
        var countries = effective.Countries;
        var mode = saved.SponsorshipMode;
        var resumeSkills = (await facts.ListVerifiedAsync(cancellationToken))
            .Where(f => f.FactType == "SKILL").Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // JobService returns each job with its sponsorship read by the current rules.
        var eligible = (await jobs.ListAsync(cancellationToken))
            .Select(job => (Job: job, Scope: LocationNormalizer.Match(LocationNormalizer.Locate(job.Location, job.Description), countries, effective.IncludeRemoteWithoutArea, effective.LocationKeywords)))
            .Where(listed => listed.Scope.InScope && mode.Accepts(listed.Job.Sponsorship!.Status))
            .ToList();

        var perJob = eligible.Select(listed =>
        {
            var job = listed.Job;
            var text = $"{job.Title}\n{job.Description}";
            var asked = TechVocabulary.Concat(resumeSkills).Distinct(StringComparer.OrdinalIgnoreCase).Where(term => ContainsPhrase(text, term)).ToList();
            asked = asked.Where(term => !asked.Any(other => other.Length > term.Length && other.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
            // The target country the job is in. A job that is in scope without being in one (a wider area, remote without a place) is not counted for a country.
            var country = listed.Scope.Kind == LocationMatchKind.Country ? listed.Scope.Target! : "Other";
            var coverage = SkillCoveragePercent(new DiscoveredJobPosting(job.Id.ToString(), job.Title, job.Company, job.Location, job.Source, job.Url, job.Description, []), resumeSkills);
            return (Country: country, Skills: asked, Coverage: coverage);
        }).ToList();

        bool OnResume(string skill) => resumeSkills.Any(s => s.Equals(skill, StringComparison.OrdinalIgnoreCase)
            || s.Contains(skill, StringComparison.OrdinalIgnoreCase) || skill.Contains(s, StringComparison.OrdinalIgnoreCase));

        List<SkillDemand> Rank(IReadOnlyCollection<(string Country, List<string> Skills, int Coverage)> rows) => rows
            .SelectMany(r => r.Skills).GroupBy(s => s, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SkillDemand(g.Key, g.Count(), rows.Count == 0 ? 0 : (int)Math.Round(g.Count() * 100.0 / rows.Count), OnResume(g.Key)))
            .OrderByDescending(d => d.Postings).ThenBy(d => d.Skill, StringComparer.OrdinalIgnoreCase).ToList();

        return new SkillDemandReport(
            eligible.Count,
            perJob.Count(r => r.Coverage >= effective.MinimumSkillCoveragePercent),
            resumeSkills,
            Rank(perJob),
            perJob.GroupBy(r => r.Country).OrderByDescending(g => g.Count())
                .Select(g => new CountrySkillDemand(g.Key, g.Count(), Rank(g.ToList()).Take(10).ToList())).ToList(),
            mode)
        {
            MinimumSkillCoveragePercent = effective.MinimumSkillCoveragePercent
        };
    }

    private static bool SamePosting(Job job, DiscoveredJobPosting posting)
    {
        if (!string.IsNullOrWhiteSpace(job.Url) && !string.IsNullOrWhiteSpace(posting.Url))
        {
            return string.Equals(job.Url, posting.Url, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(job.Title, posting.Title, StringComparison.OrdinalIgnoreCase)
            && string.Equals(job.Company, posting.Company, StringComparison.OrdinalIgnoreCase)
            && string.Equals(job.Location, posting.Location, StringComparison.OrdinalIgnoreCase);
    }

    private static bool NeedsRefresh(Job job, DiscoveredJobPosting posting) =>
        !string.Equals(job.Description, posting.Description, StringComparison.Ordinal)
        || !string.Equals(job.Location, posting.Location, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(job.Source, posting.Source, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(job.Url, posting.Url, StringComparison.OrdinalIgnoreCase);

    private static bool ContainsPhrase(string text, string phrase) => RoleMatcher.ContainsPhrase(text, phrase);

    /// <summary>
    /// How many of the skills a posting names are among the verified skills. Not measurable when there is no verified
    /// skill, or when the posting names fewer than <see cref="MinimumRequiredSkillsDetected"/> skills that the
    /// application knows; the share is then 0, and the caller can say why.
    /// </summary>
    public readonly record struct SkillCoverage(int Percent, int Asked, int Matched, bool Measurable);

    /// <summary>Share (0-100) of the technical skills a posting asks for that also appear among the candidate's verified resume skills.</summary>
    public static int SkillCoveragePercent(DiscoveredJobPosting posting, IReadOnlyList<string> candidateSkills) =>
        MeasureSkillCoverage(posting, candidateSkills).Percent;

    public static SkillCoverage MeasureSkillCoverage(DiscoveredJobPosting posting, IReadOnlyList<string> candidateSkills)
    {
        if (candidateSkills.Count == 0) return new SkillCoverage(0, 0, 0, false);
        var haystack = $"{posting.Title}\n{posting.Description}\n{string.Join(' ', posting.Tags)}";
        var required = TechVocabulary
            .Concat(candidateSkills)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(term => ContainsPhrase(haystack, term))
            .ToList();
        // Collapse terms that are part of a longer detected term (".NET" inside "ASP.NET Core") so they are not double counted.
        required = required
            .Where(term => !required.Any(other => other.Length > term.Length && other.Contains(term, StringComparison.OrdinalIgnoreCase) && !candidateSkills.Contains(term, StringComparer.OrdinalIgnoreCase)))
            .ToList();
        if (required.Count < MinimumRequiredSkillsDetected) return new SkillCoverage(0, required.Count, 0, false);
        var matched = required.Count(term => candidateSkills.Any(skill =>
            string.Equals(skill, term, StringComparison.OrdinalIgnoreCase)
            || skill.Contains(term, StringComparison.OrdinalIgnoreCase)
            || term.Contains(skill, StringComparison.OrdinalIgnoreCase)));
        return new SkillCoverage((int)Math.Round(matched * 100.0 / required.Count), required.Count, matched, true);
    }
}
