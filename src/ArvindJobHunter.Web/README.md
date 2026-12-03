# ArvindJobHunter.Web

The Angular 22 single-page application, built with PrimeNG. It calls the API at `http://localhost:5228` (`src/environments/environment.ts`).

```powershell
npm ci
npm start                    # ng serve, http://localhost:4200
npm test -- --watch=false    # Vitest, single run
npm run build                # output in bin/ArvindJobHunter.Web at the repository root
```

Use Node.js 24 LTS. Angular CLI 22 needs Node.js 22.22.3 or later, 24.15 or later, or 26.

Layout under `src/app`: `core` (API client, session, models), `shell` (navigation), `features` (one folder per page) and `shared` (shared components). The pages and the API they use are described in `docs/architecture.md`; the user's view is in `docs/USER_GUIDE.md`.
