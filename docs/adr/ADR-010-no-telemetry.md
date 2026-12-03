# ADR-010: No Telemetry; Any Future Telemetry Opt-In and Anonymised

## Status

Accepted (Phase 6). Closes risk R24.

## Context

The app holds a person's career: their resume, facts, the jobs they consider, the applications they made and why they closed, recruiter correspondence and offers. It runs on that person's computer, and the only data that leaves it is what the user asks for: a job search, a call to the AI provider they configured, an email they approved, a form they approved.

Phase 6 adds figures about the user's search (Insights) and about the calls to the AI provider (AI usage), and a diagnostics file for asking for help. Each of these could be sent somewhere "to improve the product". The Angular CLI also asked developers to share usage analytics with Google, and was answered per machine (R24).

## Decision

- The app sends no telemetry: no usage figures, errors, crash reports, analytics or identifiers leave the computer. Browser errors are posted to the user's own API (`POST /api/client-logs`) and written to the local log only.
- Insights, AI usage and the setup check are counted and kept on this computer. The diagnostics file is saved by the user, who decides whether to share it; the page says to read it first.
- The Angular CLI's usage analytics are off for the workspace (`"cli": { "analytics": false }` in `angular.json`), so a build or CI never asks or sends.
- If telemetry is ever added, it must be off until the user turns it on, say before it is turned on exactly what is sent and where, carry no personal data or content (no resume or posting text, no names, no email addresses, no file paths, no free-text notes) and no identifier that follows the user, and come with a record that replaces this one.

## Consequences

- There is no picture of how the app is used beyond what users report. A problem is found from the diagnostics file the user chooses to share and the correlation reference shown with an error.
- A dependency that phones home by default must be switched off or left out; a reviewer checks new packages for it.
- The web page still loads fonts and icons from Google Fonts on each load ([local-development.md](../local-development.md)); that is a request for resources, not telemetry, and is recorded there as an outbound request.
