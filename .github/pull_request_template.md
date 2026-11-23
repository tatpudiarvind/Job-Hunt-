## What and why

<!-- One or two sentences. Link the plan phase or issue this belongs to. -->

## How it was verified

- [ ] `dotnet build ArvindJobHunter.slnx`
- [ ] `dotnet test ArvindJobHunter.slnx`
- [ ] `npm test -- --watch=false` and `npm run build` in `src/ArvindJobHunter.Web` (when the web app changed)

## Safety and truth checklist

- [ ] No new side-effect path bypasses `ExecuteApprovedActionCommand` and `ExternalActionGuard`.
- [ ] Nothing machine-extracted (CV, LinkedIn text, GitHub, job posting) is marked verified without a user action.
- [ ] Generated resume, cover-letter, email and form content uses verified facts only.
- [ ] External content (job postings, pages, READMEs, emails) is treated as untrusted data.
- [ ] No secrets, personal documents, browser profiles, logs or local data are committed.
- [ ] Tests were added or updated; none were deleted or weakened.
- [ ] Docs were updated for user-visible changes (`README.md`, `docs/USER_GUIDE.md`, `docs/IMPLEMENTATION_STATUS.md`).
