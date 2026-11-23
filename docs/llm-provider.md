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
- master resume upload: the first 8,000 characters of the resume

Providers never receive OAuth tokens, passwords or the Worker secret, and they cannot invoke high-risk actions. Model output is parsed as JSON but not otherwise validated. Known gaps: [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), risks R3, R8 and R14.
