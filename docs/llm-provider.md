# LLM Provider

`DemoLlmProvider` is the default. It needs no network and no API key, and answers from fixed keyword rules.

`OpenAiLlmProvider` is optional. It is used when the provider selected in **Settings** is `OpenAI` or `Gemini` (Gemini through its OpenAI-compatible endpoint), and it calls `chat/completions` on the configured base URL. The API key saved in Settings is stored encrypted in `secrets.json` with ASP.NET Core Data Protection; on Windows the key ring is protected with DPAPI. A key can also be supplied as `OpenAI:ApiKey` or `Runtime:LlmApiKey` configuration. When one of these providers is selected without a key, agent runs fail with a message instead of silently using Demo. An unknown provider name falls back to Demo.

The provider is chosen independently of the execution mode: a configured provider is called in DEMO and DRY_RUN as well.

A configured provider receives:

- job analysis: the job title, company and description
- matching: the skills found in the job and the names of the verified skill facts
- resume changes: the job title, company, matched skills and the text of every paragraph of the master resume (or of the resume uploaded for the job's country)
- cover letters: the job title, company, candidate name, matched skills and the type and name of up to 40 verified facts
- recruiter emails: the job title, company, candidate name and matched skills
- resume import: the first 8,000 characters of the master resume, contact details included. This happens when you click **Find facts in this resume** on the import page, which names the provider first. Uploading a resume sends nothing.

For resume import the provider's answer is only used to find text in the resume. Each value it returns is looked up in the document, and what is proposed is the document's text, never the provider's:

- a skill, and the name, role and company for the profile, only when it is written word for word within one line, and in that line's spelling;
- experience, education, a certification or a preference as the whole line it stands in, never a part of it. A part can say something else than the line does ("visa sponsorship required" in "No visa sponsorship required"). A plain list of preferences ("Remote, UK, Europe") is proposed item by item;
- nothing as a skill or a profile field from a place where the resume rules something out: a line that says "no", "not", "without", "except" or the like, or the lines under one such as "Not open to:".

What cannot be found that way is shown as left out, with the reason, and cannot be stored. When the provider returns no facts at all, the page says so; nothing is filled in. The offline Demo provider is not called for this: the same built-in rules read the resume directly. If the provider fails or does not answer with the requested JSON, the built-in rules are used and the page says so.

Providers never receive OAuth tokens, passwords or the Worker secret, and they cannot invoke high-risk actions. Apart from resume import, model output is parsed as JSON but not otherwise validated. Known gaps: [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), risks R3, R8 and R14.
