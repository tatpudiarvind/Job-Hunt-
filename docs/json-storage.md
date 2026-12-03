# JSON Storage

## Layout

`Storage:DataDirectory` is `data` in `appsettings.json` and is resolved against the API's working directory, which is `src/ArvindJobHunter.Api/data` when the API is started with `dotnet run`. The store creates it as needed.

The data files are `account.json`, `candidate.json`, `candidate-facts.json`, `jobs.json`, `applications.json`, `application-packages.json`, `submissions.json`, `approvals.json`, `receipts.json`, `resumes.json`, `emails.json`, `agent-runs.json`, `audit.json`, `settings.json`, `job-search-preferences.json`, `profile-reviews.json`, `portfolio-reviews.json`, `offers.json`, `interview-plans.json`, `llm-usage.json`, `google-oauth.json`, `google-token.json` and `secrets.json`. The same directory holds the folders `keys/` (the Data Protection key ring), `logs/`, `resumes/` (uploaded master resumes and the resume library) and `backups/`. `backups/` holds copies taken before a data import (`pre-import-<time>`) and the facts file as it was before automatically verified facts were reset (`pre-fact-review-<time>`, see "Candidate facts" below).

Each document is a UTF-8 JSON envelope:

```json
{
  "schemaVersion": 1,
  "lastUpdated": "2026-09-22T12:00:00+00:00",
  "data": {}
}
```

## Write protocol

A per-file `SemaphoreSlim` serializes writes inside this process. The store serializes an envelope to `<file>.tmp`, flushes it, deserializes it for validation, copies the current file to `<file>.bak` (one backup per file), and moves the temporary file over the destination. The copy and the move are retried for a short time when another program holds the file. Repositories keep their data in memory after the first load; JSON is not reread per request.

## Recovery

An unreadable file is renamed to `*.corrupt.<UTC timestamp>.json`. The `.bak` copy is then tried. If it is missing or unreadable, the store returns an empty state. Either way a `PERSISTENCE_RECOVERY` audit event is recorded, except when the unreadable file is `audit.json` itself. A file with a newer schema version than this build supports is rejected with an error. There is no general migration mechanism yet; the current schema version is 1.

## Candidate facts

`candidate-facts.json` holds one entry per fact. Two properties were added without changing the schema version; files written before them load unchanged, because both are optional:

| Property | Meaning |
|---|---|
| `verifiedBy` | The id of the user who marked the fact verified. `null` for unverified facts and in files written by earlier versions. |
| `provenance` | The documents the fact was found in, oldest first, at most 10. Each entry has `documentName`, `documentHash` (SHA-256 of the file), `section`, `paragraph` (counted from zero; the text line for a PDF), `excerpt` (at most 300 characters), `method` (`HEURISTIC` or `LLM`), `llmProvider`, `llmModel`, `importedAt` and, since Phase 6, `llmPrompt` (the prompt the AI provider was asked with and its version, such as `resume-import@1`; `null` for the built-in rules and for imports of earlier versions). Empty for facts typed in by hand and for facts imported by earlier versions. |

**Which facts are used.** A fact is used for matching, tailoring, emails and form answers only when it is marked verified and, if it was read from a document, also names the user who verified it. A fact that a file marks verified without a user was verified by nobody: it is not used, and the pages show it as unverified and needing review. This is decided each time facts are read, so it holds for any file, including one restored from an export.

**Check at start.** Each time the API starts, and after a data import, it makes the file agree with that rule. It looks for facts that were read from a document, are marked verified, and name no user in `verifiedBy`. Earlier versions created such facts by verifying everything they read from a resume. For each one it takes the latest audit event that records a decision about the fact's verification (`FACT_VERIFIED`, `FACT_INVALIDATED`, `FACT_VALUE_REPLACED` or `FACT_VERIFICATION_RESET`):

- if that event is `FACT_VERIFIED`, the user verified the fact and has not withdrawn it since; the fact stays verified and `verifiedBy` is filled in from the event;
- otherwise, or when there is no such event, the fact is set to unverified and a `FACT_VERIFICATION_RESET` audit event is written.

Before the first change the file is copied to `backups/pre-fact-review-<time>/candidate-facts.json`, and one `AUTO_VERIFIED_FACTS_RESET` event records the totals and the copy's path. If the facts file was unreadable and the store read `candidate-facts.json.bak` instead (see "Recovery"), that file is the one copied. Facts typed in by hand (`sourceType` `MANUAL`), unverified facts and `candidate.json` are never changed. A second run finds nothing to do. The copy is a record of the earlier state; putting it back does not undo the reset, because the next start applies the same check to it.

If the check fails, for example because the copy cannot be written, the error is logged and the API starts all the same. The facts in question stay unused, and the check runs again at the next start.

## Candidate profile

`candidate.json` holds the name, current role and current company. Four properties were added in Phase 3 without changing the schema version; a file written earlier has none of them and loads unchanged:

| Property | Meaning |
|---|---|
| `createdAt`, `updatedAt` | When the profile was created and when a field last changed. Absent (and `null` in the API) for a profile an earlier version wrote: those versions recorded no times, and none is made up. `updatedAt` is set at the next change. |
| `revision` | How many times the profile changed since this version recorded changes. `0` for a profile an earlier version wrote. |
| `history` | The field changes, oldest first, at most 50. Each has `at`, `revision`, `field` (`NAME`, `CURRENT_ROLE` or `CURRENT_COMPANY`), `from`, `to`, `source` (`MANUAL` when the user typed it on the Profile page, `RESUME_IMPORT` when the user accepted it from a resume) and `sourceReference` (the resume's file name). |

Saving the values that are already stored changes nothing and writes nothing. Every change is also written to the audit trail with the values before and after: `PROFILE_UPDATED` or `PROFILE_UPDATED_FROM_IMPORT`.

## Profile reviews

`profile-reviews.json` (new in Phase 3) holds the LinkedIn reviews, at most the 20 most recent. Each has the sections the user supplied, the target roles, the score of each section with its findings, the version of the scoring rules, notes, the AI provider and model that drafted suggestions (or none), since Phase 6 the prompt and its version they were drafted with (`llmPrompt`, such as `linkedin-suggestions@1`; absent in earlier reviews), and the suggestions. A suggestion has its section, `kind` (`STATEMENT` resting on the verified facts in `supportingFactIds`, or `QUESTION`), the text the section had, the suggested text, `draftedBy` (`RULES` or `LLM`), `status` (`PROPOSED`, `ACCEPTED` when the user used it, or `DISMISSED`) and `decidedAt`. LinkedIn's export itself is never stored. The file is part of a backup.

`portfolio-reviews.json` (new in Phase 3) holds the GitHub reviews, at most the 10 most recent: the account, each repository's scorecard (each check with the path or text that shows it, the score and what is missing), the order to pin them in, notes, and the skills proposed with their evidence. A check's `passed` is `true`, `false`, or `null` when GitHub did not answer for the part of the repository it needs; the score counts only the checks that were made. A proposed skill has `status` `PROPOSED`, `ADDED` (with `factId`, the unverified fact the user added), `VERIFIED` or `ON_PROFILE` (already a fact). A fact added from a review has the source type `GITHUB`; its provenance names `github.com/owner/name` as the document, the file as the section, and what shows the skill as the excerpt. The file is part of a backup.

## Jobs

`jobs.json` holds one entry per job. These properties were added without changing the schema version. All are optional, so files written before them load unchanged:

| Property | Meaning |
|---|---|
| `sponsorship` | Besides `status`, `matchedPhrase`, `source` and `checkedAt`, which it had before: `snippet` (the sentence the status rests on), `sourceUrl`, `classifierVersion` (the version of the rules that read it), `relocationSnippet`, `conflictingSnippet`, and `correction` when the user set the status: `status` is then the user's, and `correction` keeps what was read from the posting (`readFromPosting`), who set it and when (`correctedBy`, `correctedAt`) and the user's `note`. |
| `match.fit` | The breakdown of the fit score: `rulesVersion`, `evaluatedWeight`, `warnings` and one entry per part (`key`, `label`, `weight`, `points`, `detail`, `matched`, `missing`). `points` is `null` for a part that could not be evaluated. Absent for a score of an earlier version. |
| `externalId` | The name of the posting at its source: `board/id` for Greenhouse and Lever, the posting's slug for Arbeitnow. |
| `postedAt` | The date the source gives for the posting. |
| `lastSeenAt` | When a search last found the posting listed at its source. |
| `lastCheckedAt` | When a search last read the posting's whole board. A job whose `lastCheckedAt` is later than its `lastSeenAt` is shown as no longer listed. |
| `dismissal` | Phase 6. Why the user dismissed the job, when they said: `code` (one of the dismissal reasons, `GET /api/jobs/dismissal-reasons`), `note` (at most 500 characters, or `null`) and `at`. `null` for a job dismissed without a reason, for a job not dismissed, and for every job of an earlier version. Analysing a dismissed job takes it up again and removes it. |
| `roleFamily` | Phase 6. The role of the user's job search preferences that the title matched when a search imported the posting or the job was last analysed, as the role was named then. `null` when no role matched, and for jobs of an earlier version until they are analysed again. |

**Sponsorship statuses and earlier builds.** Builds from before Phase 2 know three statuses: `UNKNOWN`, `MENTIONED` and `EXCLUDED`, and cannot read an entry with any other name in `status`. So `status` always holds one of these three, and a status that has no such name is written beside it as `reading` (`Infrastructure/Persistence/JsonStorage.cs`). This build reads `reading` where there is one, and `status` where there is none. A job read by earlier rules is read again when it is listed; its entry changes only when the job is next saved.

**Saving with an earlier build.** An earlier build that saves `jobs.json` drops what it does not know: of `sponsorship` everything but `status`, `matchedPhrase`, `source` and `checkedAt` (so also a user's own status), the breakdown, and the four properties of the posting at its source. This build then reads the status again from the posting's text, shows no breakdown until the score is updated, and knows nothing of the posting at its source until a search finds it again.

## Job search preferences

`job-search-preferences.json` holds one entry. The properties of earlier versions are kept and still written: `preferredRoles` holds the role names, and `workMode` holds the work mode while exactly one is chosen. Added, all optional: `roleFamilies` (each role with its aliases), `priorityCountries`, `workModes`, `sponsorshipMode` (`STRICT`, `RELAXED` or `OFF`; a file without it means `RELAXED`), `minimumSkillCoveragePercent`, `minimumFitScore`, `includeRemoteWithoutArea`, `locationKeywords`, `disabledSources` and `resumePersonalDetails` (the personal details the user chose to have on a resume: `photo`, `dateOfBirth`, `nationality`, `maritalStatus`; none while the file has none). A file of an earlier version has its roles read as roles without aliases. Roles, target and priority countries and the minimum skill match that the file does not set take the starting values of the configuration (`Discovery:Defaults`), and the minimum fit score takes `Runtime:QualificationThreshold`, each time they are used; nothing writes these values into the file.

## Resume versions

`resumes.json` holds the proposed resume versions. Since Phase 4 each change has an `id` (`c1`, `c2`… in its order), a `decision` (`PROPOSED`, `ACCEPTED` or `REJECTED`), `decidedAt` and `startsSentence` (whether the text it replaces begins a sentence, a line or a bullet, which the claim check needs; a change without it is checked as text inside a sentence, the stricter reading). Only accepted changes are put up for approval and written. A version stored by an earlier version has neither: its changes are read with ids worked out the same way each time, and count as accepted, because the approval of their time covered every change; the payload of an approval is written as before, so such an approval keeps its hash. An earlier build that reads a file of this version passes over the decisions, and so counts a rejected change as part of the version: it would put up for approval, and write, the changes this version left out. Before going back to an earlier build, download an export; there, check the changes of an approval before approving it.

## Applications, offers and interview plans

`applications.json` gains one optional property in Phase 5: `followUpProposedFor`, the due time of the follow-up reminder that the app proposed a draft for. The app proposes a draft once for each due time; a reminder moved to another time gets one new draft. A file of an earlier version has none, so a reminder that is already due gets a draft at the first check. An earlier build passes over the property; if it saves an application, it drops it, and the app proposes a draft again for that reminder if it is due.

Phase 6 adds `closingReason`, the reason the user gave for an application that was rejected, withdrawn or closed: `code` (one of the closing reasons listed by `GET /api/applications/transitions`), `note` (at most 500 characters, or `null`) and `at`. It is `null` until the user gives one, and set only through `PUT /api/applications/{id}/closing-reason`, which refuses an application that is not closed. Moving a rejected or withdrawn application on to `CLOSED` keeps its reason; no move leads out of the closed statuses.

`offers.json` (new in Phase 5) holds the offer notes, one for each application, keyed by `applicationId`: `jobId`, `basePay` (a number, as entered), `currency` (three capital letters), `payPeriod` (`YEAR`, `MONTH`, `DAY` or `HOUR`), `bonus`, `equity`, `location`, `workMode` (`REMOTE`, `HYBRID` or `ONSITE`), `startDate` and `respondBy` (days, `yyyy-MM-dd`), `benefits`, `notes`, `createdAt` and `updatedAt`. Every property but the keys and the times may be `null`. Nothing in it is converted or compared with anything.

`interview-plans.json` (new in Phase 5) holds the interview plans, one for each job, keyed by `jobId`: `rulesVersion` (0 while no question was built), `builtAt`, `updatedAt`, `wordedBy` and `wordedByModel` (the AI provider that worded outlines at the last build, if any), `wordedWithPrompt` (Phase 6: the prompt and its version it worded them with, such as `interview-outlines@1`; absent in earlier plans), `buildNotes`, the `questions` and the `interviews`. A question has `id` (stable from one build to the next), `kind` (`SKILL`, `RESPONSIBILITY` or `SENIORITY`), `text`, `restsOn` (what in the posting it comes from), `outline`, `userNotes` and `noLongerInPosting`; the file also holds `isGap`, which is worked out from the outline and not read back. An outline point has `text`, `factIds` (the verified facts it is made of), `factVersions` (for each of those facts, in the same order, a short SHA-256 fingerprint of its type, name and value when the point was made) and `source` (`RULES` or `AI`). An interview has `id`, `kind` (`SCREENING`, `TECHNICAL`, `HR`, `ONSITE` or `OTHER`), `at`, `notes` and `createdAt`. A point is shown only while each fact it cites is verified and still says what its fingerprint records: a fact that was withdrawn, or reworded and verified again, supports it no longer. Such a point stays in the file until the next build, which drops it from the questions kept for their notes and builds the others afresh. A point without `factVersions` is not shown.

Deleting a job deletes its application, the offer notes of that application and the job's interview plan. Both new files are part of a backup.

## AI usage and prompts

`llm-usage.json` (new in Phase 6) counts the calls to an AI provider, one entry for each month, provider, model and prompt: `month` (`yyyy-MM`, in the time of this computer), `provider`, `model`, `prompt` (such as `job-analysis@1`), `calls`, `answered` (in the shape asked for), `unusable` (answered, but not in that shape; nothing of the answer was used), `failed` (no answer: an error, a refusal, a redirect, or no answer in time), `retries` (attempts made again, over all the calls), `promptTokens` and `completionTokens` (as the provider counted them; a provider that counts none adds 0) and `lastCallAt`. The `id` is worked out from the month, provider, model and prompt, so the entries of a restored backup are the same entries. No text of a prompt or an answer is stored here, and calls of the built-in Demo provider are not counted. The file is part of a backup.

`settings.json` gains `llmPrices`: the prices the user entered, each with `provider`, `model`, `inputPerMillion`, `outputPerMillion` (per million tokens) and `currency`. A cost is worked out only from these; the app has no price list of its own. A file without it has none.

`agent-runs.json`: a tool call (`toolCalls[]`) gains `prompt`, the prompt and its version the tool asked the AI provider with. It is recorded when the provider answered, whether or not the answer could be used; it is `null` when no model was asked, when the call failed, and in runs of earlier versions.

The prompts and their versions are listed in `PromptCatalog` (`Application/Abstractions/ILlmProvider.cs`); a prompt's version goes up whenever its words change, the shape of the answer it asks for included (see [llm-provider.md](llm-provider.md)).

**Phase 6 and earlier builds.** All the properties above, `dismissal`, `roleFamily`, `closingReason` and `llmPrompt` are optional, so files written before them load unchanged, with none. An earlier build passes over them; if it saves the file, it drops them: a reason the user gave is then lost, and the role family of a job comes back at its next analysis. An earlier build neither reads nor writes `llm-usage.json`, and does not export it.

## Account

`account.json` holds the one local account: the user name, the password as a PBKDF2-SHA512 hash (210,000 iterations) with its salt, and three properties added for the recovery code: `recoveryCodeSalt`, `recoveryCodeHash` and `recoveryCodeIssuedAt`. The code itself is never stored. All three are optional, so a file written by an earlier version loads unchanged; such an account has no recovery code until the user creates one in Settings or changes the password. The file is never part of an export. Like every data file it has one backup copy, `account.json.bak`, which holds the account as it was before the last change.

## Backup and restore

`GET /api/data/export` returns a .zip of these files: `agent-runs.json`, `application-packages.json`, `applications.json`, `approvals.json`, `audit.json`, `candidate-facts.json`, `candidate.json`, `emails.json`, `google-oauth.json`, `interview-plans.json`, `job-search-preferences.json`, `jobs.json`, `llm-usage.json`, `offers.json`, `portfolio-reviews.json`, `profile-reviews.json`, `receipts.json`, `resumes.json`, `settings.json` and `submissions.json`, plus a `manifest.json`.

Never exported: `account.json`, `google-token.json`, `secrets.json` and the `keys/` folder. The LLM API key inside `settings.json` is blanked in the export. `google-oauth.json` holds the client id and the redirect address; the client secret is in `secrets.json`. The documents under `resumes/`, the logs and the backups are not part of the export either. A test fails when the application writes a data file that is neither exported nor one of the three secret files (`Api.Tests · DataHandlingApiTests`).

`POST /api/data/import` accepts only those file names at the top level of the archive, checks that each is a JSON envelope, copies the files it is about to replace to `backups/pre-import-<time>/`, replaces them, and reloads the in-memory copies. Two things on this computer are kept. An API key that is saved here is kept, because an export has none to put in its place. And the applications in `submissions.json` that were submitted today (UTC) are kept, in place of what the archive says about them or in addition to it: each site's daily cap counts them, and an older backup would otherwise give the day's submissions back. The facts are then checked as described under "Candidate facts".

A restore trusts its archive as the user's own data. Verifications, approvals and the file paths recorded in it (master resume, resume library, tailored resumes, screenshots) are taken as they are, and a path is opened when its page is shown. Restore only an export made by this application for this user.

## Limits

This is single-user, local persistence. It does not support cross-process concurrent writers or transactional changes across multiple files. A database migration remains appropriate when multi-user access, high write volume, query complexity, or distributed execution becomes necessary.
