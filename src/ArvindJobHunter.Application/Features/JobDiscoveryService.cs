using System.Text.RegularExpressions;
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

    // Words that say how/where work happens without naming a country; a location made only of these is checked against the description instead.
    private static readonly Regex GenericLocationWords = new(@"\b(remote|hybrid|on-?site|onsite|office|anywhere|worldwide|global|flexible|multiple|locations?|or|and|in)\b|[^\p{L}]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string[]> CountryKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["United Kingdom"] = ["united kingdom", "uk", "england", "scotland", "wales", "northern ireland", "london", "manchester", "birmingham", "bristol", "leeds", "edinburgh", "glasgow", "cambridge", "oxford"],
        ["Germany"] = ["germany", "deutschland", "berlin", "munich", "münchen", "hamburg", "frankfurt", "cologne", "köln", "stuttgart", "düsseldorf", "dusseldorf", "leipzig", "dresden", "karlsruhe", "nuremberg"],
        ["Netherlands"] = ["netherlands", "holland", "amsterdam", "rotterdam", "utrecht", "eindhoven", "the hague", "den haag"],
        ["Ireland"] = ["ireland", "dublin", "cork", "galway", "limerick"],
        ["France"] = ["france", "paris", "lyon", "toulouse", "nantes", "lille", "bordeaux", "marseille"],
        ["Belgium"] = ["belgium", "brussels", "antwerp", "ghent", "leuven"],
        ["Luxembourg"] = ["luxembourg"],
        ["Switzerland"] = ["switzerland", "schweiz", "zurich", "zürich", "geneva", "basel", "bern", "lausanne"],
        ["Sweden"] = ["sweden", "stockholm", "gothenburg", "malmo", "malmö"],
        ["Norway"] = ["norway", "oslo", "bergen", "trondheim"],
        ["Denmark"] = ["denmark", "copenhagen", "aarhus"],
        ["Finland"] = ["finland", "helsinki", "espoo", "tampere"],
        ["Iceland"] = ["iceland", "reykjavik"],
        ["Austria"] = ["austria", "vienna", "wien", "linz", "graz"],
        ["Spain"] = ["spain", "madrid", "barcelona", "valencia", "malaga", "málaga", "seville"],
        ["Portugal"] = ["portugal", "lisbon", "lisboa", "porto", "braga"],
        ["Italy"] = ["italy", "milan", "milano", "rome", "turin", "bologna"],
        ["Malta"] = ["malta", "valletta"],
        ["Greece"] = ["greece", "athens", "thessaloniki"],
        ["Cyprus"] = ["cyprus", "limassol", "nicosia"],
        ["Poland"] = ["poland", "warsaw", "krakow", "kraków", "wroclaw", "wrocław", "gdansk", "poznan"],
        ["Czech Republic"] = ["czech republic", "czechia", "prague", "brno"],
        ["Slovakia"] = ["slovakia", "bratislava", "kosice"],
        ["Hungary"] = ["hungary", "budapest"],
        ["Romania"] = ["romania", "bucharest", "cluj", "timisoara", "iasi"],
        ["Bulgaria"] = ["bulgaria", "sofia", "plovdiv"],
        ["Croatia"] = ["croatia", "zagreb", "split"],
        ["Slovenia"] = ["slovenia", "ljubljana"],
        ["Serbia"] = ["serbia", "belgrade", "novi sad"],
        ["Estonia"] = ["estonia", "tallinn", "tartu"],
        ["Latvia"] = ["latvia", "riga"],
        ["Lithuania"] = ["lithuania", "vilnius", "kaunas"],
        ["Other European Countries"] = ["europe", "european union", "emea", "eea", "remote - europe", "remote europe"],
        ["Singapore"] = ["singapore"],
        ["United Arab Emirates"] = ["united arab emirates", "uae", "dubai", "abu dhabi", "sharjah"]
    };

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
        var inTargetCountries = fetched
            .Where(posting => IsInTargetCountries(posting.Location, posting.Description, request.TargetRegions))
            .Select(posting => new ReadPosting(posting, SponsorshipClassifier.Classify(posting.Title, posting.Description, posting.Location, posting.Source, posting.Url, now)))
            .ToList();
        var rankedAll = inTargetCountries
            .Where(read => mode.Accepts(read.Sponsorship.Status))
            .Select(read => Rank(read, request))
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
        // Those with a share that could be worked out come first, closest first; the others follow.
        var below = measured.Where(m => m.Coverage.Percent < minimum).OrderByDescending(m => m.Coverage.Measurable).ToList();
        var ranked = qualified.Take(request.MaxResults).Select(m => m.Ranked).ToList();
        if (below.Count > 0)
        {
            // Nothing is dropped without a word: how many, why, how many of them could not be measured at all, and where to change it.
            // Without a verified skill nothing can be measured, which the note above already says.
            var unmeasured = request.Skills.Count == 0 ? 0 : below.Count(m => !m.Coverage.Measurable);
            notes.Add($"{below.Count} posting(s) in scope were not imported because less than {minimum}% of the skills they name are among your verified skills."
                + (unmeasured > 0 ? $" {unmeasured} of them name{(unmeasured == 1 ? "s" : "")} fewer than {MinimumRequiredSkillsDetected} skills that this app knows, so no share could be worked out." : "")
                + " The closest are listed with this result. Change the minimum skill match in Settings to import such postings.");
        }

        if (qualified.Count > ranked.Count)
        {
            notes.Add($"{qualified.Count - ranked.Count} more posting(s) matched and were not imported because this run was limited to {request.MaxResults}.");
        }

        var existing = await jobs.ListAsync(cancellationToken);
        var imported = 0;
        var updated = 0;
        var skipped = 0;
        var persisted = new List<Job>();

        foreach (var rankedPosting in ranked)
        {
            var posting = rankedPosting.Posting;
            var duplicate = existing.FirstOrDefault(j => SamePosting(j, posting));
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
                    Sponsorship = SponsorshipClassifier.Reread(stored.Sponsorship, posting.Title, posting.Description, posting.Location, posting.Source, posting.Url, now),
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

        await audit.RecordAsync(userId, "JOB_DISCOVERY_COMPLETED", "Job", "search", "SUCCESS",
            $"Fetched={fetched.Count}; Ranked={ranked.Count}; Imported={imported}; Updated={updated}; Skipped={skipped}; Sponsorship={mode}", cancellationToken);
        logger.LogInformation("Job discovery completed: fetched={Fetched}, ranked={Ranked}, imported={Imported}, updated={Updated}, skipped={Skipped}, sponsorship={SponsorshipMode}",
            fetched.Count, ranked.Count, imported, updated, skipped, mode);

        if (ranked.Count == 0)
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

    /// <summary>A fetched posting together with what it says about sponsorship.</summary>
    private sealed record ReadPosting(DiscoveredJobPosting Posting, SponsorshipEvidence Sponsorship);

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
            effective.MinimumSkillCoveragePercent);
    }

    private static RankedDiscoveredJob Rank(ReadPosting read, JobDiscoveryRequest request)
    {
        var posting = read.Posting;
        var haystack = $"{posting.Title}\n{posting.Description}\n{posting.Tags.Count switch { > 0 => string.Join(' ', posting.Tags), _ => string.Empty }}";
        var matchedSkills = request.Skills.Where(skill => ContainsPhrase(haystack, skill)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var role = BestRole(posting.Title, request.CurrentRole, request.PreferredRoles);
        var locationScore = CountryScore(posting, request.TargetRegions);
        var priorityCountry = PriorityCountry(posting, request.PriorityRegions);
        var workMode = MatchedWorkMode(posting, request.WorkModes);
        var sponsorshipScore = SponsorshipScore(read.Sponsorship.Status, request.SponsorshipMode);
        var score = Math.Min(100, matchedSkills.Count * 12 + role.Score + PreferenceScore(posting, request.Preferences) + sponsorshipScore + locationScore
            + (priorityCountry is null ? 0 : PriorityCountryPoints) + (workMode is null ? 0 : WorkModePoints));
        var coverage = MeasureSkillCoverage(posting, request.Skills);
        var reasons = new List<string>();
        reasons.Add(coverage.Measurable
            ? $"Skill match: {coverage.Matched} of the {coverage.Asked} skills the posting names are among your verified skills ({coverage.Percent}%)"
            : $"Skill match could not be worked out: the posting names fewer than {MinimumRequiredSkillsDetected} skills that this app knows");
        if (matchedSkills.Count > 0) reasons.Add($"Matched skills: {string.Join(", ", matchedSkills.Take(6))}");
        if (role.Score > 0) reasons.Add($"The title is close to \"{role.Term}\"");
        if (locationScore > 0 && request.TargetRegions.Count > 0) reasons.Add("In one of your target countries");
        if (priorityCountry is not null) reasons.Add($"In a priority country ({priorityCountry})");
        if (workMode is not null) reasons.Add($"Names a work mode you accept ({workMode})");
        if (sponsorshipScore > 0) reasons.Add(read.Sponsorship.Status == SponsorshipStatus.EXPLICITLY_AVAILABLE
            ? "The posting says that visa sponsorship is available."
            : "The posting says that visa sponsorship is possible or considered.");
        return new RankedDiscoveredJob(posting, score, matchedSkills, reasons);
    }

    private static int RoleScore(string title, string? currentRole)
    {
        if (string.IsNullOrWhiteSpace(currentRole)) return 0;
        var titleTokens = Tokenize(title);
        var roleTokens = Tokenize(currentRole);
        var overlap = roleTokens.Count == 0 ? 0 : roleTokens.Count(token => titleTokens.Contains(token));
        return overlap switch
        {
            >= 3 => 25,
            2 => 18,
            1 => 10,
            _ => 0
        };
    }

    /// <summary>The role, among the current one and every name and alias of the role families, that the title is closest to.</summary>
    private static (int Score, string? Term) BestRole(string title, string? currentRole, IReadOnlyList<string> roleTerms)
    {
        var best = (Score: 0, Term: (string?)null);
        foreach (var term in roleTerms.Concat(string.IsNullOrWhiteSpace(currentRole) ? [] : [currentRole]))
        {
            var score = RoleScore(title, term);
            if (score > best.Score) best = (score, term);
        }

        return best;
    }

    private static int PreferenceScore(DiscoveredJobPosting posting, IReadOnlyList<string> preferences)
    {
        if (preferences.Count == 0) return 0;
        var haystack = $"{posting.Location}\n{posting.Description}";
        return Math.Min(15, preferences.Count(preference => ContainsPhrase(haystack, preference)) * 5);
    }

    private static int CountryScore(DiscoveredJobPosting posting, IReadOnlyList<string> countries) =>
        IsInTargetCountries(posting.Location, posting.Description, countries) ? 10 : 0;

    private const int PriorityCountryPoints = 5;
    private const int WorkModePoints = 8;

    /// <summary>The first priority country the posting is in, or null.</summary>
    private static string? PriorityCountry(DiscoveredJobPosting posting, IReadOnlyList<string> priorityCountries) =>
        priorityCountries.FirstOrDefault(country => IsInTargetCountries(posting.Location, posting.Description, [country]));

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
    /// The posting's location decides the country. The description is only consulted when the location names no place
    /// ("Remote", blank), because descriptions often mention headquarters elsewhere ("headquartered in Munich" on a Texas role).
    /// </summary>
    public static bool IsInTargetCountries(string? location, string? description, IReadOnlyList<string> countries)
    {
        if (countries.Count == 0) return true;
        var where = location ?? string.Empty;
        var haystack = GenericLocationWords.Replace(where, string.Empty).Length == 0 ? $"{where}\n{description}" : where;
        return countries.Any(country => CountryKeywordsFor(country).Any(keyword => ContainsPhrase(haystack, keyword)));
    }

    private static IEnumerable<string> CountryKeywordsFor(string country) =>
        CountryKeywords.TryGetValue(country, out var values) ? values : [country];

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
            .Where(job => IsInTargetCountries(job.Location, job.Description, countries) && mode.Accepts(job.Sponsorship!.Status))
            .ToList();

        var perJob = eligible.Select(job =>
        {
            var text = $"{job.Title}\n{job.Description}";
            var asked = TechVocabulary.Concat(resumeSkills).Distinct(StringComparer.OrdinalIgnoreCase).Where(term => ContainsPhrase(text, term)).ToList();
            asked = asked.Where(term => !asked.Any(other => other.Length > term.Length && other.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
            var country = countries.FirstOrDefault(c => IsInTargetCountries(job.Location, job.Description, [c])) ?? "Other";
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

    private static bool ContainsPhrase(string text, string phrase) =>
        !string.IsNullOrWhiteSpace(phrase)
        && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(phrase.Trim())}(?![\p{{L}}\p{{N}}+#])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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

    private static HashSet<string> Tokenize(string value) =>
        Regex.Split(value.ToLowerInvariant(), "[^a-z0-9+#.]+")
            .Where(token => token.Length > 1)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
