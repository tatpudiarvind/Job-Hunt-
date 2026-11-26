# JSON Storage

## Layout

`Storage:DataDirectory` is `data` in `appsettings.json` and is resolved against the API's working directory, which is `src/ArvindJobHunter.Api/data` when the API is started with `dotnet run`. The store creates it as needed.

The data files are `account.json`, `candidate.json`, `candidate-facts.json`, `jobs.json`, `applications.json`, `application-packages.json`, `submissions.json`, `approvals.json`, `receipts.json`, `resumes.json`, `emails.json`, `agent-runs.json`, `audit.json`, `settings.json`, `job-search-preferences.json`, `google-oauth.json`, `google-token.json` and `secrets.json`. The same directory holds the folders `keys/` (the Data Protection key ring), `logs/`, `resumes/` (uploaded master resumes and the resume library) and `backups/`. `backups/` holds copies taken before a data import (`pre-import-<time>`) and the facts file as it was before automatically verified facts were reset (`pre-fact-review-<time>`, see "Candidate facts" below).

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
| `provenance` | The documents the fact was found in, oldest first, at most 10. Each entry has `documentName`, `documentHash` (SHA-256 of the file), `section`, `paragraph` (counted from zero; the text line for a PDF), `excerpt` (at most 300 characters), `method` (`HEURISTIC` or `LLM`), `llmProvider`, `llmModel` and `importedAt`. Empty for facts typed in by hand and for facts imported by earlier versions. |

**Which facts are used.** A fact is used for matching, tailoring, emails and form answers only when it is marked verified and, if it was read from a document, also names the user who verified it. A fact that a file marks verified without a user was verified by nobody: it is not used, and the pages show it as unverified and needing review. This is decided each time facts are read, so it holds for any file, including one restored from an export.

**Check at start.** Each time the API starts, and after a data import, it makes the file agree with that rule. It looks for facts that were read from a document, are marked verified, and name no user in `verifiedBy`. Earlier versions created such facts by verifying everything they read from a resume. For each one it takes the latest audit event that records a decision about the fact's verification (`FACT_VERIFIED`, `FACT_INVALIDATED`, `FACT_VALUE_REPLACED` or `FACT_VERIFICATION_RESET`):

- if that event is `FACT_VERIFIED`, the user verified the fact and has not withdrawn it since; the fact stays verified and `verifiedBy` is filled in from the event;
- otherwise, or when there is no such event, the fact is set to unverified and a `FACT_VERIFICATION_RESET` audit event is written.

Before the first change the file is copied to `backups/pre-fact-review-<time>/candidate-facts.json`, and one `AUTO_VERIFIED_FACTS_RESET` event records the totals and the copy's path. If the facts file was unreadable and the store read `candidate-facts.json.bak` instead (see "Recovery"), that file is the one copied. Facts typed in by hand (`sourceType` `MANUAL`), unverified facts and `candidate.json` are never changed. A second run finds nothing to do. The copy is a record of the earlier state; putting it back does not undo the reset, because the next start applies the same check to it.

If the check fails, for example because the copy cannot be written, the error is logged and the API starts all the same. The facts in question stay unused, and the check runs again at the next start.

## Account

`account.json` holds the one local account: the user name, the password as a PBKDF2-SHA512 hash (210,000 iterations) with its salt, and three properties added for the recovery code: `recoveryCodeSalt`, `recoveryCodeHash` and `recoveryCodeIssuedAt`. The code itself is never stored. All three are optional, so a file written by an earlier version loads unchanged; such an account has no recovery code until the user creates one in Settings or changes the password. The file is never part of an export. Like every data file it has one backup copy, `account.json.bak`, which holds the account as it was before the last change.

## Backup and restore

`GET /api/data/export` returns a .zip of these files: `agent-runs.json`, `application-packages.json`, `applications.json`, `approvals.json`, `audit.json`, `candidate-facts.json`, `candidate.json`, `emails.json`, `google-oauth.json`, `job-search-preferences.json`, `jobs.json`, `receipts.json`, `resumes.json`, `settings.json` and `submissions.json`, plus a `manifest.json`.

Never exported: `account.json`, `google-token.json`, `secrets.json` and the `keys/` folder. The LLM API key inside `settings.json` is blanked in the export. `google-oauth.json` holds the client id and the redirect address; the client secret is in `secrets.json`. The documents under `resumes/`, the logs and the backups are not part of the export either. A test fails when the application writes a data file that is neither exported nor one of the three secret files (`Api.Tests · DataHandlingApiTests`).

`POST /api/data/import` accepts only those file names at the top level of the archive, checks that each is a JSON envelope, copies the files it is about to replace to `backups/pre-import-<time>/`, replaces them, and reloads the in-memory copies. Two things on this computer are kept. An API key that is saved here is kept, because an export has none to put in its place. And the applications in `submissions.json` that were submitted today (UTC) are kept, in place of what the archive says about them or in addition to it: each site's daily cap counts them, and an older backup would otherwise give the day's submissions back. The facts are then checked as described under "Candidate facts".

A restore trusts its archive as the user's own data. Verifications, approvals and the file paths recorded in it (master resume, resume library, tailored resumes, screenshots) are taken as they are, and a path is opened when its page is shown. Restore only an export made by this application for this user.

## Limits

This is single-user, local persistence. It does not support cross-process concurrent writers or transactional changes across multiple files. A database migration remains appropriate when multi-user access, high write volume, query complexity, or distributed execution becomes necessary.
