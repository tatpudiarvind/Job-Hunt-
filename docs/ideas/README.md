# Ideas and improvements

Everyone is welcome to use Arvind AI Job Hunter, to try it on their own job search, and to propose how to make it better. An idea does not need code: a short Markdown file is enough to start.

## Propose an idea

1. Fork the repository on GitHub. If you can push to it, a branch of your own is enough.
2. Create a branch named after the idea: `git checkout -b idea/<short-name>`.
3. Copy [TEMPLATE.md](TEMPLATE.md) to `docs/ideas/<short-name>.md` and fill it in. Plain words are fine; leave out what you do not know yet.
4. Open a pull request with that file. In the pull request template, write "Idea only" under "How it was verified": its build and test boxes are for code.

The idea is discussed in its pull request. When it is agreed, its file is merged here, so that the next person can see what was proposed and why.

## Build an improvement

Add the idea file to the same pull request as the code, or open it first and the code later. Then follow [Contributing](../../README.md#contributing): keep the safety model intact, add tests, and run the checks CI runs.

## What fits this project

The app is a truthful career agent, not a mass auto-apply bot. An idea fits best when it keeps these rules:

- Nothing a machine reads or writes (a CV, a profile, a job posting, an AI answer) is trusted until the user verifies it.
- Every recommendation and every resume change rests on a fact the user verified.
- Nothing is sent, submitted or written to a resume without the user's approval.
- The user's data is kept on their own computer.

If an idea cannot keep one of these rules, say which one and why in its file.
