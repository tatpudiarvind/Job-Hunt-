# JSON Storage

## Layout

`Storage:DataDirectory` is `data` in `appsettings.json` and is resolved against the API's working directory, which is `src/ArvindJobHunter.Api/data` when the API is started with `dotnet run`. The store creates it as needed.

The data files are `account.json`, `candidate.json`, `candidate-facts.json`, `jobs.json`, `applications.json`, `application-packages.json`, `submissions.json`, `approvals.json`, `receipts.json`, `resumes.json`, `emails.json`, `agent-runs.json`, `audit.json`, `settings.json`, `job-search-preferences.json`, `google-oauth.json`, `google-token.json` and `secrets.json`. The same directory holds the folders `keys/` (the Data Protection key ring), `logs/`, `resumes/` (uploaded master resumes and the resume library) and `backups/` (copies taken before a data import).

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

An unreadable file is renamed to `*.corrupt.<UTC timestamp>.json`. The `.bak` copy is then tried. If it is missing or unreadable, the store returns an empty state. Either way a `PERSISTENCE_RECOVERY` audit event is recorded, except when the unreadable file is `audit.json` itself. A file with a newer schema version than this build supports is rejected with an error. There is no migration mechanism yet; the current schema version is 1.

## Limits

This is single-user, local persistence. It does not support cross-process concurrent writers or transactional changes across multiple files. A database migration remains appropriate when multi-user access, high write volume, query complexity, or distributed execution becomes necessary.
