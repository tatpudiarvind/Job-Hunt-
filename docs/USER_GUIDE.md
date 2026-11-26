# ArvindJobHunter – First-Time User Guide

This guide walks you through using ArvindJobHunter for the first time, from starting the app to sending your first application and follow-up.

**The one rule to remember:** the app never sends an email or submits an application on its own. It prepares everything, then waits for you to **approve** it and then **execute** it on the **Approvals** page.

---

## 1. Before you start

You need:

- **.NET 10 SDK** and **Node.js with npm** (see [STARTUP_GUIDE.md](STARTUP_GUIDE.md)).
- Your **master resume**, ideally as a Word file (`.docx`): the app keeps its layout and fonts when it tailors it. A PDF also works, but tailored copies are then rebuilt as a plain Word document.
- *(Optional)* A Google account, if you want to send emails through Gmail.
- *(Optional)* The **Worker** and its Chromium browser, if you want the app to fill in online application forms (see section 9).

## 2. Start the app

From the repository folder, run one of:

```
jobhunter-start.bat
```
```
node start.js
```

Then open **http://localhost:4200** in your browser. The API runs at http://localhost:5228.

Other commands: `.\jobhunter.ps1 stop`, `.\jobhunter.ps1 restart`, `.\jobhunter.ps1 status`.

## 3. Create your account

1. The first time, you are sent to **Sign up**. Choose a username and a strong password.
2. Sign in. Your data is stored locally on this machine, in the app's data folder. It leaves the machine only through a feature you use: an AI provider other than Demo receives job and resume text, Gmail receives the emails you approve, and a job site receives the application you approve.
3. To change your password, use **Forgot password** on the sign-in page. It asks for your current password; a forgotten password cannot be recovered yet.

## 4. Set up the app (Settings)

Open **Settings** from the menu and work through these cards:

| Card | What to do |
|---|---|
| **Execution mode** | Start in **DEMO**. See the table below. |
| **Job search preferences** | Target countries and roles, work mode, salary expectation, work authorisation and your LinkedIn profile URL. Click **Save job preferences**. Job discovery always looks for postings that mention visa sponsorship; that cannot be switched off yet. |
| **Master resume** | Click **Upload resume** and choose your `.docx` or `.pdf`. All tailored resumes are based on this file. The upload only stores the file: your profile and facts do not change. To add facts from it, follow the link shown after the upload, or use **Add facts from resume** on the Profile page (section 5). |
| **Google** | *(Optional)* Click **Connect Google** to send emails through Gmail. See [GOOGLE_OAUTH_CONFIGURATION_GUIDE.md](GOOGLE_OAUTH_CONFIGURATION_GUIDE.md). |
| **Browser auto-apply sites** | *(Optional)* Turn sites on or off and set a daily limit for each. Click **Save sites**. |
| **Backup & restore** | Click **Download export** now and then to keep a copy of your data. The export does not yet include your job search preferences or browser submissions. |

**Execution modes**

| Mode | What happens when you execute an approved action |
|---|---|
| **DEMO** | Nothing real happens. Use this to learn the app. |
| **DRY_RUN** | Everything is checked and prepared, but nothing is sent or submitted. |
| **LIVE** | Resume files are really written, emails are really sent and applications are really submitted. |

Stay in DEMO or DRY_RUN until you are comfortable with the flow.

## 5. Build your profile

Open **Profile**. The app only uses facts that are marked **verified** for matching, resumes and forms. A fact becomes verified in one way only: you click **Mark verified** on it.

### Add facts from your resume

1. Upload your master resume in **Settings**, then open **Profile** and click **Add facts from resume**.
2. The page says who will read the resume. With the Demo provider it is read on your computer by built-in rules. With an AI provider, the resume text (up to 8,000 characters, contact details included) is sent to that provider. Click **Find facts in this resume** to start. Nothing is sent or read before you click.
3. The app shows what it found. **Nothing has been saved at this point**, and nothing is ticked for you. Each item shows the line of the resume it was taken from.
   - **Profile**: name, current role and current company as the resume gives them, beside what your profile says now. Tick a field to use the resume's value.
   - **LinkedIn URL**: tick it to use the address written in the resume on application forms. An address you typed in Settings always takes priority.
   - **New facts**: tick the ones you want to add.
   - **Different from your profile**: you already have this fact with other wording. Yours is kept unless you tick the row.
   - **Already on your profile**: not added again. Ticking a row records the resume as one more source for the fact.
   - **Left out**: text the AI provider returned that your resume does not support as it stands, each with the reason: for example it is not written in the resume, it is written but not under a Certifications heading, or the resume names it only where it rules something out ("no", "not", "without"). These cannot be added from this page. If one is true, add it yourself (see "Add facts yourself" below).
   - **Imported earlier, not in this resume**: facts from an earlier resume that this one does not contain word for word. Nothing is deleted; decide on the Profile page.
4. Click **Add selected as unverified**. The facts are stored with their source and are **unverified**.
5. Click **Review and verify**. For each fact, compare it with the source line shown under it, then click **Mark verified** if it is right or delete it if it is not.

Every fact is stored in the resume's own words. A skill is taken as it is spelled in one line of the resume. A job, a degree, a certification or a preference is taken as the whole line, so that nothing beside it is lost: "No visa sponsorship required" is never shortened to "visa sponsorship required". A certification or a preference is proposed only when the resume has a section with that heading, so a word such as "remote" in a job description does not become a preference. Uploading a new resume and importing again never deletes or changes what you already have.

The page can show fewer items than you expect. The built-in rules read a resume by its headings, with an AI provider only text that is found in the resume is kept, and what the resume rules out is not read: a line with "no", "not" or "without" in it is kept whole or left out, and the lines under one such as "Not open to:" are skipped. Anything that is missing you can add yourself.

If you later mark a fact unverified, a job that was matched on it is matched again the next time you prepare an application or draft a recruiter email for it. Until then the Jobs pages still show the earlier score.

**If you used an earlier version.** Earlier versions marked every fact read from a resume as verified without asking. When this version first starts, it sets those facts back to unverified and keeps a copy of the earlier file under `backups/pre-fact-review-<time>` in the data folder. Facts you verified yourself, facts you typed in and your profile are not changed. The Dashboard and the Profile page tell you how many facts are waiting; matching and discovery use them again as you verify them.

### Add facts yourself

1. Under **Add a fact**, add your skills, jobs, education, certifications and so on, with where the fact comes from (for example "Resume, 2024"), and click **Add as unverified**.
2. Click **Mark verified** on each fact you are happy with. Unverified facts are not used in resumes, matching or forms.

The more verified facts you add, the better the matching and tailoring.

## 6. Add jobs

Open **Jobs**. There are five ways to add a job:

1. **Paste** the job description into the **New job** form and save.
2. **Import from a URL**: paste the job link and let the app fill in the form. Check it, then save.
3. **From the visible browser**: click **Open in browser**, log in to the site yourself if needed, then click **Use page open in browser**. The form is filled from the page you are looking at. Check the company name, then save.
4. **Discover sponsored jobs**: search connected job sources for roles in the UK, Europe, Singapore and the UAE that mention visa sponsorship and match your preferences.
5. **Saved searches**: under **Saved searches**, save a name and a search-results URL (for example a LinkedIn or Indeed search). Click **Run** to open it in the visible browser, sign in if asked, then click **List jobs on page**. The app reads the links on that one page only and never follows them. Click **Preview** on a job to fill the form from it.

Nothing is saved until you click save.

The Jobs page lists only jobs in your target countries whose text mentions visa sponsorship. A job you add by hand that does not mention it is saved but not listed there. Until this is fixed ([IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md), risk R5), open it another way: go to **Interview prep**, choose the job in the **Job** list and click **Job details**.

## 7. Review a job and prepare your documents

Click a job to open its detail page. You will see:

- **Analysis** – the key requirements of the role.
- **Match against verified facts** – how well you fit, with a score.
- **Country conventions** – the resume style expected in that country (for example no photo in the UK, photo common in Germany).
- **Proposed resume changes** – after you prepare the application, each edit with its before and after text and the facts given as evidence. The edits are approved or rejected together; you cannot pick individual ones yet. If you uploaded a resume for the job's country in **Settings**, you can switch between it and your own template.

Then:

1. Click **Analyze & match** if the job has not been analyzed yet.
2. Click **Prepare application**. The app proposes resume changes and drafts a cover letter. Nothing is written to a file yet.
3. On the **Resume & emails** tab, click **Preview resume** to check the tailored resume.
4. Optionally click **Interview prep** to get links to study and practice resources for the role.

## 8. Approve and execute (the Approvals page)

Anything that would leave your machine goes to **Approvals** first.

1. Open **Approvals**. Pending items show what will be sent and where.
2. Click **Approve** if it looks right, or **Reject** if not.
3. Approved items move to **Ready to execute**. They still do nothing until you click **Execute**.

If anything changes after you approve it (for example you edit an answer or the resume file changes), the approval no longer matches and you must approve again.

## 9. Applying through the visible browser (optional)

The Worker fills in online application forms in a **browser window you can see**. You are always in control:

- You log in yourself, and complete any MFA or CAPTCHA yourself. The app never bypasses these.
- The app fills in the form and **stops before the final Submit button**.
- The final submit only happens when you approve and execute it.

**One-time setup** (details in [BROWSER_AUTO_APPLY.md](BROWSER_AUTO_APPLY.md)):

1. Build the solution, then install the browser:
   `pwsh bin/ArvindJobHunter.Worker/Debug/net10.0/playwright.ps1 install chromium`
2. Choose a shared secret of at least 16 characters and give it to both processes, and tell the API where the Worker is. In PowerShell, before starting the app:
   `$env:Worker__SharedSecret = "<your secret>"; $env:Worker__BaseUrl = "http://127.0.0.1:5310"`
   Without these, the app reports that the Worker browser is not configured.
3. Start the Worker (it listens on http://127.0.0.1:5310). `.\jobhunter.ps1 start` starts it together with the API and the web app; otherwise run `dotnet run --project src/ArvindJobHunter.Worker`.
4. In **Settings → Browser auto-apply sites**, turn on the sites you want and set a low daily limit (start with 1).

**Applying:**

1. On **Applications**, choose **Fill application in browser**.
2. Log in in the browser window if asked.
3. Back in the app, check the screenshot and the filled answers. Answer any questions the app could not.
4. Approve and execute the submission on **Approvals**.

Use **DRY_RUN** first on each new site to check the form is filled correctly before you use **LIVE**.

## 10. Resumes from ResumeNow (optional)

If you build resume versions on ResumeNow:

1. In **Settings → Resume library**, click **Open ResumeNow**. It opens in the visible browser.
2. Log in, edit and **download** your resume as a PDF there yourself.
3. Click **Refresh downloads**, choose **Resume** or **Cover letter**, enter keywords (for example `uk, .net, backend`) and click **Import**.

The app picks the library resume whose keywords best match each job. If none match, it uses your master resume. A cover-letter PDF is uploaded only when its keywords match the job and the form has a cover-letter upload field. It is part of what you approve, so changing the file afterwards means you must approve again.

## 11. Track applications and follow up

Open **Applications** to see every application and its status (Applied, Recruiter replied, Interview, Offer, and so on). Move an application to its new status as things happen.

- When you mark an application as **Applied**, a reminder is set for **7 days later** automatically. You can change or clear it.
- Due reminders appear on the **Dashboard** under **Follow-ups due**.
- Click **Draft email** to create a polite follow-up. It is saved on the **Emails** page, where you can edit it and click **Request approval to send**. It is only sent after you approve and execute it.
- When the recruiter replies, the automatic reminder is cleared.

## 12. Other pages

| Page | Use it for |
|---|---|
| **Dashboard** | Pending approvals, top matches and due follow-ups at a glance. |
| **Emails** | Edit drafts (cover letters, outreach, follow-ups) and request approval to send. |
| **Interview prep** | Links to study and practice resources for the skills each role needs. |
| **Activity** | A full record of everything the app did, and when. |
| **Help** | Search this documentation and ask questions about the app. |

## 13. Your first day – checklist

1. Start the app and sign up.
2. In **Settings**, keep **DEMO** mode, set your job preferences and upload your master resume.
3. In **Profile**, click **Add facts from resume**, choose what to add, then check each fact and mark it verified. Add anything the resume does not say yourself.
4. In **Jobs**, add one job you are interested in.
5. Open the job, review the match and resume changes, and click **Prepare application**.
6. Approve and execute it on **Approvals** (nothing real happens in DEMO).
7. Mark it **Applied** on **Applications** and see the 7-day reminder appear.
8. When you are comfortable, switch to **DRY_RUN**, then **LIVE**.

## 14. Troubleshooting

| Problem | What to try |
|---|---|
| The page does not load | Check the app is running with `.\jobhunter.ps1 status`, then restart it. |
| "The Worker browser is not configured" or "Browser auto-apply needs the Worker" | Set the shared secret and the Worker address, start the Worker and make sure Chromium is installed (section 9). |
| The browser form stopped early | You probably need to log in or solve a CAPTCHA in the browser window. Do it, then prepare the application again. |
| Approval says it no longer matches | Something changed after you approved. Review it and approve again. |
| Submit is blocked | The site may be turned off, its daily limit reached, or the app is not in LIVE mode. Check **Settings**. |
| The Worker was restarted | Open browser sessions are lost. Prepare the application again before submitting. |
| Emails are not sent | Connect Google in **Settings**, and make sure the app is in LIVE mode. |
| "This preview is no longer available" or "The resume file changed after this preview was made" when adding facts from a resume | A preview is kept for two hours and is lost when the app restarts or the resume file is replaced. Click **Find facts in this resume** again. Nothing was saved. |
| Matching or discovery finds less than before after an update | Resume facts that an earlier version marked verified by itself are unverified again. Open **Profile**, review them and mark the correct ones verified (section 5). |

For more detail, see [STARTUP_GUIDE.md](STARTUP_GUIDE.md), [approval-engine.md](approval-engine.md) and [BROWSER_AUTO_APPLY.md](BROWSER_AUTO_APPLY.md).
