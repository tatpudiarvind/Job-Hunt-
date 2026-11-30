# LLM Provider

`DemoLlmProvider` is the default. It needs no network and no API key, and answers from fixed keyword rules. It reads only the data sections of a prompt, never the instruction after them, and it fills nothing in: it proposes no resume change without a matched verified skill, and its letters claim no fit without one. Its job analysis names the skills of its own short list that the posting has as whole words ("Java" is not read out of "JavaScript"), and lists a skill as nice to have only where the posting calls it a plus; every other skill it finds is listed as required.

`OpenAiLlmProvider` is optional. It is used when the provider selected in **Settings** is `OpenAI` or `Gemini` (Gemini through its OpenAI-compatible endpoint), and it calls `chat/completions` on the configured base URL. The API key saved in Settings is stored encrypted in `secrets.json` with ASP.NET Core Data Protection; on Windows the key ring is protected with DPAPI. A key can also be supplied as `OpenAI:ApiKey` or `Runtime:LlmApiKey` configuration. When one of these providers is selected without a key, agent runs fail with a message instead of silently using Demo. An unknown provider name falls back to Demo.

The provider is chosen independently of the execution mode: a configured provider is called in DEMO and DRY_RUN as well. The Jobs pages and the Settings page say which provider does the work and what each action sends to it (`Web/src/app/shared/llm-notice.component.ts`).

## The provider's address

Job postings, resume text and the API key are sent to the base URL, so it has rules (`Agents/Llm/LlmEndpoint.cs`):

- It must be an absolute `https://` or `http://` address.
- It must not contain a user name or a password. The key belongs in the API key field; the address is written to the settings file, to a backup and to the audit trail.
- It must not contain a query (`?…`) or a fragment (`#…`). Requests go to `chat/completions` under the path, so neither would reach the provider, while a key written there would be stored.
- Plain `http` to another computer is allowed, because a model server on your own network is a normal setup. Settings and the Jobs pages then warn that the key and everything sent travel unencrypted. `http` to this computer (`localhost`, `127.0.0.1`, `[::1]`) needs no warning.

Settings refuses to save an address that breaks the first three rules. The provider checks again before every request, because an address can also come from configuration, and sends nothing to one that breaks them. With the Demo provider selected the Settings form hides the address; what it still carries is saved only when it could be used, so a refused address is not saved by choosing Demo next. The audit event of a save writes the address as scheme, host and path only.

Redirects are not followed. When the provider's address answers with a redirect, the run fails with a message that names the address it pointed to (without its query), and nothing is sent there. If that address is the provider's, save it as the base URL.

## What a configured provider receives

- job analysis: the job title, company and description
- matching: nothing. The fit score is worked out on this computer by fixed rules (`JobFitScoring`) from the stored analysis, the verified skills and the job search preferences. No provider is asked for it, and the verified skills are not sent for it.
- resume changes: the job title, company, the matched skills that are verified, the type and name of up to 40 verified facts, and the text of every paragraph of the master resume (or of the resume uploaded for the job's country), contact details included
- cover letters: the job title, company, candidate name, the matched skills that are verified, the type and name of up to 40 verified facts, and the name and spelling convention of the job's country
- recruiter emails: the same as for a cover letter. The recruiter's address is not sent.
- before a letter, a resume change or an email: a job that has not been analysed yet is analysed first, which sends its title, company and description as above. A match that is out of date is worked out again on this computer from the analysis that is stored, and nothing is sent for it. A match is out of date when a skill it names is no longer verified, or when a skill was verified after the job was matched. "Update score" on a job's page does the same on request (`POST /api/jobs/{id}/score`).
- resume import: the first 8,000 characters of the master resume, contact details included. This happens when you click **Find facts in this resume** on the import page, which names the provider first. Uploading a resume sends nothing. With **Read it on this computer instead** ticked on that page, the built-in rules read the resume and nothing is sent (`POST /api/candidate-profile/import/preview?builtInRulesOnly=true`). The page sends the same parameter whenever it says that nothing is sent, and it asks for the saved settings again before it reads the resume, so that the resume does not go to a provider that was saved in another window in the meantime.

- LinkedIn review: only when you tick **Also ask … to draft rewrites** on the LinkedIn review page, which names the provider and its model first. It is sent the LinkedIn sections you gave (headline, About, Experience, skills, Featured), the id, type, name and value of up to 60 verified facts, the current role of your profile and your target roles. Without the tick, and with the Demo provider, the review is done on this computer and nothing is sent. LinkedIn's export is read on this computer and never sent.

While no fact is verified, only the job analysis is requested. No resume change, letter or email is asked for, so preparing an application then sends neither the resume text nor the candidate's name.

A provider that has no API key, or whose address may not be used, is not asked at all (`LlmNotAskedException`). The audit trail keeps the two apart for a resume import: "read by built-in rules" when nothing was sent, and "read by built-in rules, after … gave no usable answer (the resume text was sent to it, or an attempt was made)" when the request went out and failed.

## What is done with the answer

For resume import the provider's answer is only used to find text in the resume. Each value it returns is looked up in the document, and what is proposed is the document's text, never the provider's:

- a skill, and the name, role and company for the profile, only when it is written word for word within one line, and in that line's spelling;
- experience, education, a certification or a preference as the whole line it stands in, never a part of it. A part can say something else than the line does ("visa sponsorship required" in "No visa sponsorship required"). A plain list of preferences ("Remote, UK, Europe") is proposed item by item;
- nothing as a skill or a profile field from a place where the resume rules something out: a line that says "no", "not", "without", "except" or the like, or the lines under one such as "Not open to:".

For the LinkedIn review the provider's drafts are checked against the verified facts each one cites (`LinkedInProfileReviewService`, `ClaimEvidence`). A draft is shown as a suggestion only when it cites at least one of the facts that were sent, and everything it claims stands in those facts or in the current role of your profile: every number, in digits or in words ("twelve", "a dozen"); every capitalised name that is not an ordinary word ("Google", "Jenkins"); every word shaped like a technology ("C#", "k8s", "TensorFlow"); and every word of a job title, a seniority, a qualification or an award, in any case ("senior", "certified"). A target role counts only where the draft says that you look for it ("Open to Solutions Architect roles"), and the other names of a role in your job search never count. Any other draft is shown as a question with the reason ("It states “40”, which no fact it cites states"), and cannot be marked as used. The check reads words, not meaning: a claim in ordinary words ("led the team") passes when the draft cites a fact, which is why the facts it cites are shown beside it. Drafts of other sections, empty drafts and drafts longer than LinkedIn allows are dropped. The section scores are never the provider's: fixed rules work them out.

What cannot be found that way is shown as left out, with the reason, and cannot be stored. When the provider returns no facts at all, the page says so; nothing is filled in. The offline Demo provider is not called for this: the same built-in rules read the resume directly. If the provider fails or does not answer with the requested JSON, the built-in rules are used, and the page says so and says whether the resume text had already been sent.

For a resume change, the answer is kept only when it quotes the resume and names a verified fact as evidence, and the evidence is checked again when the change is approved and when it is applied; a match is not an answer of a provider: fixed rules work it out, and it names only verified skills ([agent-runtime.md](agent-runtime.md)). The text of a letter or an email, and the new text of a resume change, are not checked against the facts claim by claim; they are shown in full before anything is approved.

Providers never receive OAuth tokens, passwords, the recovery code or the Worker secret, and they cannot invoke high-risk actions. Known gap: contact details in the resume text are not masked before it is sent. The match score no longer comes from a provider ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), risk R8).
