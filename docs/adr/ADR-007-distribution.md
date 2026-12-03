# ADR-007: Distribution Model

## Status

Proposed (Phase 6). An assessment only: nothing here is built yet. The plan asks for distribution "only after feature workflows stabilise"; this record says what to build when they have. The engineering review of 8 October 2026 reserved this number for it.

## Context

Today the app is three processes on the user's Windows computer, started from a clone of the repository by `jobhunter.ps1` (or `jobhunter-start.bat`):

| Process | Started with | Listens on | Needs |
|---|---|---|---|
| API | `dotnet run --launch-profile http` | `localhost:5228` | the .NET 10 SDK |
| Worker | `dotnet run` | `127.0.0.1:5310` | the .NET 10 SDK; Playwright's Chromium, installed with `pwsh …/playwright.ps1 install chromium` (PowerShell 7); Microsoft Word or LibreOffice for PDF export |
| Web | `npx ng serve` | `localhost:4200` | Node.js and `npm install` on first start |

Facts that constrain any packaging:

- The API keeps its data in `Storage:DataDirectory`, `data` under its content root by default: `src/ArvindJobHunter.Api/data` in a clone. The Worker keeps its output, browser profile, screenshots and downloads under its own folder (`AppContext.BaseDirectory`) unless `Worker:OutputDirectory`, `Worker:BrowserDirectory` and `Worker:DownloadsDirectory` say otherwise, and both write logs beside themselves.
- The Data Protection key ring under `data/keys` is protected with DPAPI for the Windows user running the API. The saved API key and the Google token can be read only by that user.
- The Worker opens a visible browser (`Worker:Headless` is false) so the user can sign in to job sites and see each form before it is submitted. It must run in the user's own desktop session, not as a service.
- The API and the Worker share a secret (`Worker:SharedSecret`); a Worker started without one makes up a one-time secret the API does not know.
- The API does not serve the web app. CORS lets the page at `Web:BaseUrl` (`http://localhost:4200`) call it; the check against requests from other sites (`OwnWebAppOnly`) already accepts a page served by the API itself.
- `ng serve` is Angular's development server, not meant to serve an app to its user.

## Options

| Option | For | Against |
|---|---|---|
| A. Keep the clone and `jobhunter.ps1` | Nothing to build. | Needs the .NET SDK, Node.js and PowerShell 7 for the Worker's browser; a slow first start; the web app is served by a development server; updates are `git pull`. |
| B. The API serves the built web app | One address and one origin for the user; no Node.js at run time; CORS no longer needed for the app's own page. Small: static files and a fallback to `index.html` from `wwwroot`, filled by `npm run build` on publish. | Still needs the .NET SDK while started with `dotnet run`. The Worker stays a second process. |
| C. B, plus a self-contained publish of the API and the Worker into one folder, with a launcher | No .NET or Node.js on the user's computer; one shortcut starts both processes with one generated shared secret and opens the browser. | A larger download. Chromium must still be fetched on first use (Playwright can install it from code, without PowerShell 7). The data directory must move out of the program's folder (below). |
| D. C, inside an installer (MSIX, WiX or Inno Setup) | A Start-menu entry, uninstall, and a place for updates. | Needs a code-signing certificate, or Windows SmartScreen warns on every install; the install folder is read-only, so every path the app writes to must be configured; an update process to own. |
| E. A container image | Repeatable for a server. | Rejected: the visible browser needs the user's desktop, PDF export needs Word or LibreOffice, and DPAPI ties the keys to a Windows user. The app is one person's desktop tool. |

## Decision

Recommended, in this order, each a change of its own once the workflows are stable:

1. **B**: the API serves the built web app. It is small and reversible, and the development setup (`ng serve` with CORS) keeps working beside it.
2. **C**: a self-contained publish of the API and the Worker with a launcher, and the data in the user's profile (`%LOCALAPPDATA%\ArvindJobHunter`) rather than beside the program.
3. **D** only if users who do not build from source are to be supported, and only with a signing certificate.

**E** is not pursued.

Before step 2, three things must hold:

- **Moving the data directory must not lose data.** A user who changes to the new default would find an empty app while their data stays in the old folder. The launcher must find the old folder and move or point to it, with the user's consent, and leave a backup.
- **One user runs both processes,** in their own session. Never a Windows service: DPAPI binds the keys to the user, and the Worker's browser needs their desktop.
- **The launcher makes the shared secret** and gives the same one to both processes.

## Consequences

- Nothing changes for now; `jobhunter.ps1` remains the way to start the app, and the setup check (Settings) tells the user which part is not in order.
- Step 1 makes the user's address the API's (`http://localhost:5228`); `Web:BaseUrl` then names that origin, and the Google sign-in redirect stays on the API.
- Steps 2 and 3 make the data directory's place a setting that matters: the user guide's backup and restore section and `json-storage.md` must say where it is.
