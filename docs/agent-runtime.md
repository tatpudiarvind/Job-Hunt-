# Agent Runtime

Agents run in memory and persist execution summaries to `agent-runs.json`. There are three workflows (`AgentOrchestrator`): analyse and match a job, prepare an application (resume changes and a cover letter), and draft a recruiter email. Discovery, URL import and browser form filling are ordinary services, not agents.

Agents may only invoke registered tools, and the registry refuses to hand a high-risk tool to an agent. Each tool call is recorded with the tool name, a summary of the input (the first 200 characters of its JSON), a summary of the output, whether it succeeded, and its duration. Input summaries are plain text, not hashes, so they can contain job or candidate text.

Matching and letter drafting give the model only verified facts as candidate claims, and matched skills are filtered against those facts. Resume tailoring also gives it the text of the master resume.

Every prompt has the same layout: the data stands in `### NAME` sections, the line `### END_OF_DATA` closes them, and the instruction follows. Text taken from a posting, a resume or the profile is written so that it can neither open a section nor close the data (`Prompts` in `Agents/Tools/Tools.cs`), and the system prompt says that everything up to that line is untrusted data.

What a model returns is checked before anything is proposed:

- **Resume changes** (`CustomizeResumeTool`). The model is not asked at all when no fact is verified or the resume has no text. A change is kept only when its original text stands in a paragraph of the resume, when its evidence names at least one verified fact, and when its original text is still there after the changes kept before it. The first and the last test exist because the document writer applies the changes in order and skips text it cannot find. The evidence is stored as `CandidateFact:<name>`. Changes that fail a test are counted, and the user is told how many were left out and why. When none is left, no resume version and no approval request are created.
- **Cover letters and recruiter emails** (`GenerateCoverLetterTool`). Without a verified fact the tool fails with a message and nothing is drafted; a recruiter email is refused before a run starts (HTTP 409, "No verified facts").
- **The match** (`MatchJobTool`). No model is asked. The fit is worked out by fixed rules (`JobFitScoring` in `Application/Features`) from the analysis, the verified skills and the job search preferences, so the same input gives the same score. The skills recorded as matched are verified skills, never the words of the posting. Each part of the score is stored with the job (`JobMatch.Fit`): its weight, its points or that it could not be evaluated, and what it rests on. What the rules compare the verified skills with is still the analysis, which a model read from the posting.

A stored match is a snapshot of the skills and the preferences as they were. Before it is used for a resume change, a letter or an email, the orchestrator matches the job again when a skill the match names is no longer verified, and when a skill was verified after the job was matched (`AgentOrchestrator.MatchIsOutOfDateAsync`).

The result of "Prepare application" carries notes that say what was not produced and why, and the application's history says that resume changes were proposed only when they were. A master resume that is on file but cannot be opened is reported as that, and a preparation that proposes nothing leaves an application that already has a resume where it is.

**Evidence is checked again after the proposal.** A fact can lose its verification after a change was proposed. `ResumeEvidenceCheck` (Application) therefore applies one rule each time a change moves towards the resume: every change names evidence, and everything it names is a fact that is verified now. It runs when approval is requested, when the user approves and when the approved change is applied; each refuses with HTTP 409 and the reason ([approval-engine.md](approval-engine.md)).

The check on a resume change proves that the change names a verified fact, not that every word of its new text follows from that fact. The text of a letter or an email is not checked against the facts either. Both are shown in full before the user approves anything, and checking each generated claim is planned for Phase 4.

The model is the provider selected in Settings: the offline Demo provider by default, or an OpenAI-compatible endpoint ([llm-provider.md](llm-provider.md)). Agents only propose. Anything with an external effect is executed separately, after approval, through the external action guard ([approval-engine.md](approval-engine.md)).
