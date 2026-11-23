# Agent Runtime

Agents run in memory and persist execution summaries to `agent-runs.json`. There are three workflows (`AgentOrchestrator`): analyse and match a job, prepare an application (resume changes and a cover letter), and draft a recruiter email. Discovery, URL import and browser form filling are ordinary services, not agents.

Agents may only invoke registered tools, and the registry refuses to hand a high-risk tool to an agent. Each tool call is recorded with the tool name, a summary of the input (the first 200 characters of its JSON), a summary of the output, whether it succeeded, and its duration. Input summaries are plain text, not hashes, so they can contain job or candidate text.

Matching and letter drafting give the model only verified facts as candidate claims, and matched skills are filtered against those facts. Resume tailoring also gives it the text of the master resume. Free text returned by the model is not validated, and a proposed resume change is kept even when no evidence remains for it; see [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), risk R3.

The model is the provider selected in Settings: the offline Demo provider by default, or an OpenAI-compatible endpoint ([llm-provider.md](llm-provider.md)). Agents only propose. Anything with an external effect is executed separately, after approval, through the external action guard ([approval-engine.md](approval-engine.md)).
