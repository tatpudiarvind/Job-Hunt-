# Browser Auto-Apply (Approval-Gated)

The Worker drives a **visible** Chromium browser with a persistent profile so you stay signed in to job sites between runs. Nothing is submitted without your approval.

## Setup

1. Build the solution once, then install the Playwright browser:
   `pwsh bin/ArvindJobHunter.Worker/Debug/net10.0/playwright.ps1 install chromium`
2. Give the Worker and the API the same shared secret (at least 16 characters), and tell the API where the Worker is. For example, in PowerShell before starting both:
   `$env:Worker__SharedSecret = "<your secret>"; $env:Worker__BaseUrl = "http://127.0.0.1:5310"`
   The API uses the Worker only when both `Worker:BaseUrl` and `Worker:SharedSecret` are set. Otherwise the browser features are unavailable: opening or capturing a page, listing job links and importing a download answer "The Worker browser is not configured.", and filling a form answers "Browser auto-apply needs the Worker." A Worker started without a secret generates a one-time secret and prints it to its console.
3. Start the Worker (`http://127.0.0.1:5310`). The browser profile lives in `browser/profile` under the Worker's output folder (`bin/ArvindJobHunter.Worker/Debug/net10.0/`), or under `Worker:BrowserDirectory` if you set it.
4. In **Settings → Browser auto-apply sites**, enable the sites you want (`company`, `linkedin`, `indeed`) and set a daily cap. LinkedIn and Indeed are off by default.

## Flow

1. **Applications → Fill application in browser.** The Worker opens the job URL, fills fields from your verified profile facts and preferences, uploads the selected resume, and **stops before the final Submit**. A screenshot is saved.
2. If the form asks questions you haven't answered, they appear as inputs. Saving answers creates a new package and invalidates any earlier approval.
3. When all fields are answered, a `SUBMIT_APPLICATION` approval is created. It is bound to a hash of the URL, adapter, resume file hash, cover text and every field value.
4. Approve and execute it on the **Approvals** page. The executor re-checks the approval, execution mode, site switch, daily cap and resume file hash, then asks the Worker to click Submit in the same browser session.
5. On success the application moves to **APPLIED** and the confirmation text and screenshot are recorded.

In DEMO and DRY_RUN modes the form is not submitted; executing the approval only records that the submission was approved.

## Resume selection

The order is: the tailored resume generated for the job, then a role mapping (`RoleResumePaths`), then a keyword match from `ResumeLibrary`, then the country or default master resume. A PDF next to the DOCX is used if one exists.

Library entries imported with kind `COVER_LETTER` are never used as resumes. The best keyword match is uploaded to a cover-letter file field. Its SHA-256 is part of the approval payload and is checked again before the final submit.

## Saved searches

Saved searches (`SavedSearches` in runtime settings) are name and URL pairs. **Run** opens the URL in the visible browser. **List jobs on page** calls the Worker `POST /browser/links`, which reads the anchors on the active page once and filters them to job-like links (`JobLinkFilter`, at most 100). Links are never opened automatically. Picking one uses the normal import-from-URL preview.

## Rules

- Login, MFA and CAPTCHA are always done by you in the visible window. The Worker never bypasses them. Preparation stops and reports the blocker.
- There is no background scraping. Browser activity only happens when you click a button.
- Site selectors live in `src/ArvindJobHunter.Worker/Browser/sites.json`. They may need tuning when sites change their pages.
- If the Worker restarts, open sessions are lost. Prepare the application again before submitting.
