# ADR-006: AI Provider Calls: Retries, Answer Shapes, Prompt Versions and Usage

## Status

Accepted (Phase 6). This is the record the engineering review of 8 October 2026 reserved as "LLM provider and prompt strategy".

## Context

Before Phase 6, `OpenAiLlmProvider` made one attempt per call within `HttpClient`'s default 100 seconds. A `429` or a passing `5xx` failed the user's action at once. Each caller parsed the answer its own way: a missing part could become an empty list, and an empty list can look like a statement about a resume or a posting ("no skills required"). Nothing recorded which wording of a prompt produced a stored result, and the token counts the provider returns were logged and then lost.

The rule of the project is that nothing is filled in for what a model did not say (Phase 1), and that every external action stays with the user.

## Decision

- **Retries.** A call is tried again after a failure that may pass: a `408` or `429` answer, a `5xx` other than `501` and `505`, no answer in time, or no connection. At most `Llm:MaxRetries` (2) more attempts, waiting 1 second then 2, or what `Retry-After` asks for; each attempt within `Llm:AttemptTimeoutSeconds` (100), the whole call within `Llm:CallTimeoutSeconds` (120). A wait longer than the time left is not made, and the message says so. Redirects stay refused, and every other answer fails at once. A loop of our own in the adapter does this rather than `Microsoft.Extensions.Http.Resilience` (Q6): it is about a hundred lines, its behaviour is tested with a stub handler and an injected delay, and it adds no package.
- **Answer shapes.** Each caller names the type its answer must read as (`LlmAnswer.AskAsync<T>`). A required part that is missing or null, or a part of another kind, makes the answer unusable: nothing of it is used, nothing is filled in, and the reason ("it has no requiredSkills.") reaches the user. Which parts are required is decided per prompt: a job analysis must have its required skills; a resume import requires none, because a model leaves out what a resume does not state.
- **Prompt versions.** Every prompt has a name and a version in `PromptCatalog`, raised whenever its words change. The version is recorded with what the answer produced: the tool call of an agent run, an imported fact's provenance, a LinkedIn review, an interview plan.
- **Usage and cost.** Every call that went out is counted in `llm-usage.json` by month, provider, model and prompt: answered, unusable, failed, retries and the tokens the provider reported. No prompt or answer text is kept. A cost is shown only from prices the user enters per model (Q7), per currency; the app ships no price list, because one would go out of date and would be a guess presented as a fact.

## Consequences

- A passing refusal no longer fails the user's action, and a lasting one fails within two minutes with a message that says how often it was tried.
- An answer of the wrong shape fails plainly instead of being read as "nothing found". Where a feature has a fallback that sends nothing more (the built-in rules of a resume import, a LinkedIn review or an interview plan), it says so.
- A stored result can be traced to the wording of the prompt that produced it, and a change of wording can be compared by version in the usage.
- Usage figures cover this computer only and the calls of this version on. The Demo provider is not counted, because it makes no call.
- Changing a prompt's words without raising its version breaks the trace; the catalog's comment says so, and a review must check it.
