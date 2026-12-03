# ADR-009: Analytics Counted From the Records

## Status

Accepted (Phase 6).

## Context

The plan asks for a funnel from found to offer, response and interview rates by source, role family, country and resume, the reasons jobs were dismissed and applications closed, and the skills postings ask for, over a range of dates. It also asks that the figures reconcile with the events they come from.

The records already hold what is needed: every move of an application is in its history (`JobApplication.History`) and in the audit log (`APPLICATION_TRANSITION`); a job keeps its source, its country and, from Phase 6, its role family and the reason it was dismissed; an application keeps the resume version it goes ahead with and, from Phase 6, the reason it closed. The user is one person on one computer, with hundreds of jobs at most.

Figures that are stored can disagree with the records they were taken from: after an edit, a restore, a deleted job, or a change in how a figure is counted. A rate of a handful of applications ("2 of 3 answered") reads as a fact about the market when it is chance.

## Decision

- `AnalyticsService` counts every figure from the records each time `GET /api/analytics` is called. Nothing is stored for analytics, nothing is estimated, and nothing leaves the computer.
- An application counts at the furthest stage its history reached, not at its current status, so an application rejected after an interview counts as interviewed (Q1). A response is a reply, an interview or an offer, and, shown apart, a rejection that was the only answer (Q2).
- The range is by the time a job was found, `from` included and `to` not; the last 90 days unless the user chooses another (Q3).
- A share gets a percentage only when it rests on 20 or more (`AnalyticsService.MinimumForRate`); below that the counts are shown, labelled "too few to compare" (Q3).
- Every figure carries the ids of the jobs it counts, and the page lists them, so a figure can be checked against the jobs themselves.
- The report compares every move in the applications' histories with the `APPLICATION_TRANSITION` events of the audit log and lists the ones without a counterpart on either side (at most 50 of each), instead of hiding a disagreement.
- Rates by resume are grouped by the master or country resume file a tailored version was made from, because a version belongs to one job (Q4). Older jobs without a role family count as "Not recorded"; none is worked out afterwards from today's preferences (Q5).

## Consequences

- The figures always agree with the records, including after a restore, and changing a rule changes the figures for every period at once, because there is no stored history of figures.
- Counting reads every job, application and audit event on each request. That is fast for one user's data; a much larger store would need an index or a cache, which this decision would then have to be revisited for.
- A move made by an earlier version, or data restored without its audit log, shows up in the reconciliation as a move without an event. The page says why; the figures count the histories.
- A posting that names several countries counts under the first one it names.
