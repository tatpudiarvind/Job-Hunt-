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

1. The first time, you are sent to **Sign up**. Choose a username and a password of at least 12 characters.
2. The app then shows a **recovery code**, once. Save it somewhere safe, away from this computer: it is the only way to set a new password if you forget the one you have. Tick **I have saved the code somewhere safe** to continue. The app keeps only a hash of the code and cannot show it again.
3. Your data is stored locally on this machine, in the app's data folder. It leaves the machine only through a feature you use: an AI provider other than Demo receives job and resume text, Gmail receives the emails you approve, and a job site receives the application you approve.
4. To change your password, or when you have forgotten it, use **Forgot password** on the sign-in page. Enter your username, a new password, and either your current password or the recovery code. A recovery code works once: after you have used it, the page shows the next one. Changing the password signs out every open session.
5. To replace the recovery code while you are signed in, use **Account recovery** in **Settings**. It asks for your password, and the earlier code stops working. An account created by an earlier version has no code until you create one there or change the password.

## 4. Set up the app (Settings)

Open **Settings** from the menu and work through these cards:

| Card | What to do |
|---|---|
| **Execution mode & AI** | Start in **DEMO**. See the table below. The same card selects the AI provider and says, under the modes, who analyses your jobs and what is sent there. With the built-in Demo provider nothing is sent. |
| **Job search preferences** | What job discovery looks for and how it orders what it finds. **Roles**: one row for each role, with the other words postings use for it under **Also called**, separated by commas (for example ".NET Developer" with "C# Developer"). **Target countries**, and among them the **Priority countries**: a posting there ranks higher than the same posting elsewhere, after the share of your skills it asks for. **Other places to count**: a city or a region as postings write it, for a place the app does not know. **Count remote roles that do not say where they can be done from**: such roles count until you clear the box and save; saving something else does not decide it for you. **Work modes you accept**. **Minimum skill match**: the share of the skills a posting names that must be among your verified skills for discovery to import it; 0 imports every posting in scope. While the field is empty, the starting value from the app's configuration applies and is not written into your data; empty the field and save to go back to it. **Minimum fit score**: the fit score from which an analysed job is marked as qualified (section 7); it works like the field above it, and a change applies from the next analysis on. **Visa sponsorship**: which postings discovery imports and which jobs the Jobs page shows first: **Relaxed** (the default) is everything except postings that say sponsorship is not available, **Strict** is only postings that say it is available, **Off** does not consider sponsorship. No job is hidden for good by it (section 6). **Job sources to ask**: a box for each job source of the app; discovery asks the ones that are ticked, and names the others in its result. **Personal details on your resume**: a photo, date of birth, nationality and marital status; none is chosen until you tick it. The app never adds any of them to a resume; when a resume states one you have not chosen, its approval notes it with what is usual in the job's country. Also your salary expectation, work authorisation and LinkedIn profile URL. Click **Save job preferences**. Where you have saved nothing, the form names the starting values from the app's configuration that are used instead; **Copy them into my list** puts the starting roles into the form for you to change. |
| **Master resume** | Click **Upload resume** and choose your `.docx` or `.pdf`. All tailored resumes are based on this file. The upload only stores the file: your profile and facts do not change. To add facts from it, follow the link shown after the upload, or use **Add facts from resume** on the Profile page (section 5). |
| **Google** | *(Optional)* Click **Connect Google** to send emails through Gmail. See [GOOGLE_OAUTH_CONFIGURATION_GUIDE.md](GOOGLE_OAUTH_CONFIGURATION_GUIDE.md). |
| **Browser auto-apply sites** | *(Optional)* Turn sites on or off and set a daily limit for each. Click **Save sites**. |
| **Backup & restore** | Click **Download export** now and then to keep a copy of your data. The export is a .zip of your data files, your job search preferences and browser applications included. It holds no secret: no password or recovery code, no API key, no Google token. It does not hold the resume documents themselves, so keep your own copy of those. After restoring on another computer you sign up, enter the keys and upload the master resume again. Restore only an export that you made yourself: a restore replaces your data with what the file says, and the app then treats it as yours. Two things on this computer are kept through a restore: the saved API key, and the applications you submitted today, so that the daily limit of each site still counts them. |
| **Account recovery** | Create a new recovery code for your password (section 3). |
| **Setup check** | Checks the parts of the app on this computer: that the data folder can be written to and has room, that every data file can be read, that the Worker answers (when one is set up), that the AI provider's settings can be used (no call is made), and when the follow-up check last ran. Each part says **In order**, **Look at this**, **Not working** or **Not set up**, with what to do. See *Check the setup* below. |
| **AI usage** | Every call to an AI provider, counted on this computer by month, model and prompt: how many calls, how many answers could not be used, how many failed, how many were tried again, and the tokens the provider counted. The Demo provider is not counted. Enter what you pay per million tokens for a model under **Prices**, and a cost is shown for it; the app has no price list of its own. |

### Check the setup

Click **Check again** on the **Setup check** card after you change a setting or when something does not work. Nothing is sent anywhere, and the AI provider is not called: its settings are checked as they are saved.

To ask someone for help, click **Save diagnostics file**. The file holds the checks, your settings without secrets (it says whether an API key is set, never the key), and the last 200 lines of the log. Every secret the app knows (the API key, the Worker's shared secret, the Google client secret) and anything the log rules recognise as a secret (a token, a password, a key in an address) is taken out, and your user folder is written as `%USERPROFILE%`. The log still names the jobs and companies you worked on: read the file before you share it.

When the API fails, the message ends with **(Reference: …)**. The same reference stands in the log of that day beside what happened, so it is the line to look for, or to quote when you ask for help.

### Back up and restore

1. In **Settings**, under **Backup & restore**, click **Download export**. Keep the .zip somewhere safe, such as a second disk. It holds your data files: your profile and facts, jobs with their dismissal reasons, applications with their closing reasons and history, approvals, resume versions and emails, the audit log, offer notes, interview plans, the AI usage and your settings. It holds no secret.
2. Keep your own copy of your resume documents: the export does not include them.
3. To restore, on this computer or another: start the app, sign up, open **Settings**, choose the export file under **Backup & restore** and click **Import & replace**. Your current data files are copied aside first, into a folder in the data directory that the message names.
4. Then enter the AI provider's API key again, connect Google again if you used it, and upload the master resume again.
5. Click **Check again** on the **Setup check** card to see that everything reads.

**Execution modes**

| Mode | What happens when you execute an approved action |
|---|---|
| **DEMO** | Nothing real happens. Use this to learn the app. |
| **DRY_RUN** | Everything is checked and prepared, but nothing is sent or submitted. |
| **LIVE** | Resume and cover-letter documents are really written, emails are really sent through Gmail and application forms are really submitted on the job site. |

Stay in DEMO or DRY_RUN until you are comfortable with the flow.

The mode decides only what executing an approved action does. It does not decide who analyses your jobs and writes the proposals: that is the AI provider on the same card, and a provider other than Demo receives job and resume text in every mode, DEMO included. The note under the modes, and the same note on the Jobs pages, says what is sent.

## 5. Build your profile

Open **Profile**. The app only uses facts that are marked **verified** for matching, resumes and forms. A fact becomes verified in one way only: you click **Mark verified** on it.

Under the profile form the page lists the latest changes of your name, current role and current company, newest first: what each field was before and after, when, and whether you typed it or accepted it from a resume. **Show all** lists every change kept (the last 50). A profile saved by an earlier version of the app starts with an empty list, because those versions recorded no changes.

### Add facts from your resume

1. Upload your master resume in **Settings**, then open **Profile** and click **Add facts from resume**.
2. The page says who will read the resume. With the Demo provider it is read on your computer by built-in rules. With an AI provider, the resume text (up to 8,000 characters, contact details included) is sent to that provider. To keep it on your computer all the same, tick **Read it on this computer instead**: the built-in rules then read it and nothing is sent. They recognise fewer skills and less detail, so check what they find. Click **Find facts in this resume** to start. Nothing is sent or read before you click. If the AI provider was changed in another window after you opened the page, the page stops, shows where the resume would go now, and waits for you to click again. If the AI provider fails, the built-in rules read the resume instead, and the page says whether the text had already been sent.
3. The app shows what it found. **Nothing has been saved at this point**, and nothing is ticked for you. Each item shows the line of the resume it was taken from.
   - **Profile**: name, current role and current company as the resume gives them, beside what your profile says now. Tick a field to use the resume's value.
   - **LinkedIn URL**: tick it to use the address written in the resume on application forms. An address you typed in Settings always takes priority.
   - **New facts**: tick the ones you want to add. To store one in your own words, click **Reword**, change the text and click **Use this wording**: the fact is ticked and marked "your wording". It is still stored unverified, and the resume's line stays with it as its evidence. **Use the resume's words** undoes the rewording.
   - **Different from your profile**: you already have this fact with other wording. Yours is kept unless you tick the row.
   - **Already on your profile**: not added again. Ticking a row records the resume as one more source for the fact.
   - **Left out**: text the AI provider returned that your resume does not support as it stands, each with the reason: for example it is not written in the resume, it is written but not under a Certifications heading, or the resume names it only where it rules something out ("no", "not", "without"). These cannot be added from this page. If one is true, add it yourself (see "Add facts yourself" below).
   - **Imported earlier, not in this resume**: facts from an earlier resume that this one does not contain word for word. Nothing is deleted; decide on the Profile page.
4. Click **Add selected as unverified**. The facts are stored with their source and are **unverified**.
5. Click **Review and verify**. For each fact, compare it with the source line shown under it, then click **Mark verified** if it is right or delete it if it is not.

Every fact is stored in the resume's own words. A skill is taken as it is spelled in one line of the resume. A job, a degree, a certification or a preference is taken as the whole line, so that nothing beside it is lost: "No visa sponsorship required" is never shortened to "visa sponsorship required". A certification or a preference is proposed only when the resume has a section with that heading, so a word such as "remote" in a job description does not become a preference. Uploading a new resume and importing again never deletes or changes what you already have.

The page can show fewer items than you expect. The built-in rules read a resume by its headings, with an AI provider only text that is found in the resume is kept, and what the resume rules out is not read: a line with "no", "not" or "without" in it is kept whole or left out, and the lines under one such as "Not open to:" are skipped. Anything that is missing you can add yourself.

A job keeps the match it was given when it was analysed. When your verified skills change afterwards, because you marked a fact unverified or verified a new skill, the job is matched again the next time you prepare an application or draft a recruiter email for it. That is done on your computer from the analysis that is stored: the posting is not read again, and nothing is sent to an AI provider for it. Until then the Jobs pages still show the earlier score; **Update score** on the job's page works it out at once.

**If you used an earlier version.** Earlier versions marked every fact read from a resume as verified without asking. When this version first starts, it sets those facts back to unverified and keeps a copy of the earlier file under `backups/pre-fact-review-<time>` in the data folder. Facts you verified yourself, facts you typed in and your profile are not changed. The Dashboard and the Profile page tell you how many facts are waiting; matching and discovery use them again as you verify them.

### Add facts yourself

1. Under **Add a fact**, add your skills, jobs, education, certifications and so on, with where the fact comes from (for example "Resume, 2024"), and click **Add as unverified**.
2. Click **Mark verified** on each fact you are happy with. Unverified facts are not used in resumes, matching or forms.

### Correct a fact

Click the pencil (**Edit wording**) on a fact, change its name or value and click **Save wording**. A reworded fact is no longer the one you verified, so it becomes unverified and is not used until you mark the new wording verified. Its type and its source stay as they were.

### Merge facts that say the same thing

Two facts can say one thing in two ways, for example "REST API" from one resume and "REST APIs" from another. The Profile page points out such pairs under each of the two facts ("May say the same as …"): facts of one type whose words are the same once letter case, a plural "s", a full stop, or a version or note at the end of a short name ("Angular 17", "C# (.NET)") are set aside. Different words are not pointed out, because they usually name different things: "Azure" and "Azure DevOps", "ASP.NET" and "ASP.NET Core".

Click **Merge it into this one** under the fact you want to keep, or use the merge button on any fact and choose another fact of the same type. After you confirm, the other fact is removed and the documents it was read from are kept with the fact you kept. That fact keeps its own wording and its own verification: a merge never makes a fact verified. If you keep an unverified fact and remove a verified one, the dialog warns you that the claim is not used until you verify the fact you kept.

### Delete a fact

Click the bin on a fact that is wrong. It is removed and no longer used. The activity log keeps a record of what it said, whether it was verified and where it came from.

The more verified facts you add, the better the matching and tailoring.

### Review your LinkedIn profile

Open **LinkedIn review**. The app never signs in to LinkedIn, reads it or changes it: you give it your text, and you copy what you choose back to LinkedIn yourself.

1. Paste your headline, About text, Experience, skills and Featured items. Or click **Load LinkedIn export (.zip)** and choose the archive LinkedIn gives you under *Settings › Data privacy › Get a copy of your data*. The archive is read on this computer and not kept; only your headline, summary, websites, positions and skill names are taken from it, never your birth date, address, messages or connections. Check the fields it fills.
2. Enter target roles, or leave the field empty to use the roles of your job search.
3. Click **Review my profile**.

Each section gets points by fixed rules, with a sentence for each rule it does not meet: whether the headline names a target role and the verified skills that postings ask for, whether the About text states figures that no verified fact states, whether the Experience mentions your current role, which verified skills the skills list leaves out, and whether Featured items have web addresses. The skills postings ask for come from the jobs you have found (section 6).

The suggestions are of two kinds. One that **rests on verified facts** names them; you can edit its text, click **Copy**, paste it into LinkedIn, and click **I used this**. A **question** asks about something no verified fact supports, such as a skill postings ask for that you have not verified: it is never offered as text to use. If it is true, add the fact on the Profile page, verify it, and review again. If a fact a suggestion rests on is withdrawn later, the suggestion says so and can no longer be marked as used.

With an AI provider set up, you can tick **Also ask … to draft rewrites**. The page says what is sent. Each draft is checked against the verified facts it cites: one that states a number, a name, a technology, a job title or a seniority that those facts and the current role of your profile do not state is shown as a question, whatever it says. A target role may appear only as one you are open to. The last 20 reviews are kept under **Earlier reviews**.

### Review your GitHub repositories

Open **GitHub review**, enter your GitHub account and click **Review repositories**. You can also name repositories, one per line (`owner/name` or their github.com address); those are read first. The app reads public data from GitHub's API without signing in and changes nothing on GitHub. Without signing in GitHub allows 60 requests an hour from your address, and a review of six repositories takes about 25. If GitHub refuses a request because the limit is used up, the app asks nothing more, and the review says so once.

- **Scorecard.** Each repository is checked by fixed rules: a README that says what the project is for, setup or usage instructions, tests, an automated build, a licence, documentation, container or deployment files, a demo address, a description, topics and releases. Each point shows the file or text that meets it, and **To improve** lists what is missing. A point GitHub did not answer for is marked **not checked**, not missing, and the score says how many checks it rests on. Little recent activity is mentioned, but never counted against you.
- **Pin these first** lists your own, active repositories with the best scorecard first. A repository with a point that could not be checked is left out until a review checks it in full.
- **Skills your code shows** come from the languages GitHub counts (from 10% of a repository's code) and from the names of files, such as a `.csproj` file for .NET or a workflow for GitHub Actions. Never from what a README says. Each skill links to the repository or file that shows it. Owning a repository does not show that you wrote all of it, so nothing is added for you: click **Add as unverified fact** for a skill that is yours. The fact records the repository and file as its evidence and is not used until you verify it on the Profile page. A skill that is already a fact says so instead.

The last 10 reviews are kept. Nothing from a repository is sent to an AI provider.

## 6. Add jobs

Open **Jobs**. There are five ways to add a job:

1. **Paste** the job description into the **New job** form and save.
2. **Import from a URL**: paste the job link and let the app fill in the form. Check it, then save.
3. **From the visible browser**: click **Open in browser**, log in to the site yourself if needed, then click **Use page open in browser**. The form is filled from the page you are looking at. Check the company name, then save.
4. **Discover jobs**: search the job sources of the app with your job search preferences (section 4). A note at the top of the page then says how many postings were left out, and why, and **Sources of this search** says how each source answered.
5. **Saved searches**: under **Saved searches**, save a name and a search-results URL (for example a LinkedIn or Indeed search). Click **Run** to open it in the visible browser, sign in if asked, then click **List jobs on page**. The app reads the links on that one page only and never follows them. Click **Preview** on a job to fill the form from it.

Nothing is saved until you click save.

### What discovery imports, and what it leaves out

A posting is imported when it is in a country that is searched, passes your sponsorship setting, and reaches your minimum skill match. While you have not saved a country or a role of your own, discovery uses the starting values from the app's configuration, and the note at the top of the page says which.

**Where a posting is.** The location of the posting decides: "London, UK", "Berlin (Remote)", "Austin, TX". A city that several countries have belongs to the country or state written after it, so "Cambridge, MA" is in the United States. When the location names no place ("Remote", "Hybrid", nothing), the app reads the description for a sentence that says where the role is, such as "This role is based in Dublin", "Remote within Germany" or "Location: Berlin". It does not take a country that is merely named there: a company "headquartered in Munich" does not make its remote roles German ones.

- A posting that names a wider area, such as "Remote - Europe" or "EMEA", is in scope when one of your countries lies in that area. It ranks after a posting that is in the country itself.
- A **remote role that names no place** is not a role in every country. It is in scope while **Count remote roles that do not say where they can be done from** is ticked in Settings, and is left out otherwise. Either way the note says how many there were.
- A posting whose place the app cannot tell is left out, and the note says how many. If such a place matters to you, add it under **Other places to count**.
- A target country the app knows no city of (the form says which) is found only where a location has its name.
- **Other European Countries** means any European country that the app knows, and any posting that names Europe, the EU, the EEA or EMEA.

**Which role a posting is.** The title is compared with your roles and their aliases by the words that tell a role apart. "Senior Back-End Developer (m/f/d)" is a "Backend Engineer": the level and "(m/f/d)" are not looked at, "Back-End" and "Backend" are one word, and an engineer, a developer and a programmer are the same. Nothing else is assumed. A "C# Engineer" is a ".NET Developer" only when you add "C# Developer" under **Also called**, and a "Sales Engineer" is not a "Backend Engineer".

Postings below your minimum skill match are not dropped without a word. The note says how many there were, and how many of them name too few skills that the app knows for a share to be worked out. The closest ten are listed under **Below your minimum skill match**, each with the share of its skills that you have verified. They are not stored. **Open posting** opens one in a new tab. **Put into the form** reads it into the **New job** form, where nothing is saved until you click **Save job**. To import such postings in the next run, lower the minimum in **Settings**.

### Where the postings come from, and how complete a search is

Discovery asks the job sources of the app: the public career boards at Greenhouse and Lever that are listed in the app's configuration, and the Arbeitnow job board. It asks them when you click **Discover jobs**, and at no other time. A result is only as complete as the sources it rests on, so after a search **Sources of this search** lists every source with how it answered:

| Status | Meaning |
|---|---|
| **Read** | Everything that was asked of the source answered. |
| **Read in part** | Some boards or pages answered and some did not, or the source has more pages than a search reads. The postings that were not read are missing from this result. |
| **Not read** | Nothing answered. All postings of the source are missing from this result. |
| **Switched off** | You cleared its box under **Job sources to ask** in Settings, so it was not asked. |
| **Not asked** | The source had nothing to ask, for example because the configuration names no board for it. |

Beside the status are how many requests were answered, how many postings the source listed and how many of them were kept. Kept are the postings whose title is close to one of your roles or that name one of your verified skills; your countries, the sponsorship setting and the minimum skill match are applied to those. What went wrong is listed under the source: a board that was not found, one that did not answer in time, an answer that was too large or could not be read. The note at the top of the page says the same in words. A search that could read no source says so and imports nothing. It does not say that there are no jobs. When a source was read in part or not at all, the summary says that postings may be missing, and a search that found nothing says that none of the postings it read matched, not that there are no such jobs.

Arbeitnow is one long board that is read page by page, five pages unless the configuration says otherwise (`Discovery:Arbeitnow:MaxPages`, at most 20). It has more pages than that, so it is usually **Read in part**, with the reason "Pages after page 5 were not read". It is **Read** only when a search reaches a page without postings, which is the end of the board.

A source that answered the same search within the last 10 minutes is not asked again. Its answer is used, and the list says from when it is. **Ask the sources again** asks every source anew; use it after a source was read in part. A search with other preferences or other verified skills is another search and is always asked. The answers are kept in memory only, until the app is stopped. A source that could not be read is asked again by the next search.

A posting is stored with its lines: its headings and lists stay apart, so that what it says can be read as it was written. For a job that an earlier version stored as one run of text, the next discovery that finds the same posting stores its text again with the lines kept and reads again what it says about sponsorship. The note says for how many jobs that was done.

### One posting is one job

A job that a search found keeps the name its posting has at its source, the date the source says it was published, when a search last found it listed, and when a search last read the whole board it stands on. The job page shows the dates. A posting that a search finds again is the job you have, also when its address changed. Two addresses that differ only in what does not name a posting are the same address: http or https, capital letters in the site's name, a slash at the end, a part after `#`, and parameters that say where a visitor came from (such as `utm_source`). Other parameters count, so two postings are rather kept apart than merged.

The same role at two sources is one job: a posting with the same title, at the same employer, in the same place as a job that another source gave you is not imported again, and the note says how many there were. The job stays as it was stored first. Two postings of one source with the same title, employer and place but different addresses are two jobs: large employers post the same title more than once.

A job you add yourself needs an address that begins with `http://` or `https://`, or none. When you add a posting that is one of your jobs already, nothing is saved, and the message names the job with a link to it.

**No longer listed.** When a search reads the whole board that a job's posting stood on, and the posting is not there any more, the job is marked **No longer listed** in the list and on its page, and the note of that search names it. The role may be filled or the posting withdrawn; the posting is the place to check. Nothing else changes: the job keeps its status, its score and its application, and stays in your list. The mark goes when a later search finds the posting listed again. A board that was read in part, or not at all, says nothing about a posting that is missing, so no job is marked then: Arbeitnow, for example, is read for five pages, and a posting further down is not taken for gone. A job you added yourself is never marked, and a job you dismissed is marked but not named in the note.

### What a posting says about visa sponsorship

Every job is listed, with a badge that says what its posting says about visa sponsorship:

| Badge | Meaning |
|---|---|
| **Sponsorship available** | The posting says that visa sponsorship is available. |
| **Sponsorship possible** | The posting says that sponsorship is possible or considered, or offers help with a visa. |
| **No sponsorship** | The posting says that visa sponsorship is not available. |
| **Sponsorship not mentioned** | The posting says nothing about visas or sponsorship. |
| **Sponsorship unclear** | The posting mentions visas or sponsorship, but does not say plainly whether sponsorship is offered: for example it asks for the right to work, asks you a question, or offers sponsorship and takes part of it back in the same sentence ("available, though not for contractors"). |

The status is read from the stored posting text by fixed rules, in English only, and can be wrong. It says what the posting says. It never says whether you would be granted a visa, and it is not immigration advice. A sentence that refuses sponsorship counts for more than one that offers it, and help with relocation is not counted as sponsorship. The rules are cautious on purpose. A posting is read as offering sponsorship only when it says so in a wording the rules know: a statement with its own subject and verb ("we sponsor visas", "visa sponsorship is available"), a label with a value that says yes ("Visa sponsorship: Yes"), an item under a heading that says what is offered ("Benefits" / "Visa sponsorship"), or the words set apart in the title. A question, a condition or a restriction ("only for senior roles", "once we hold a licence") is shown as possible or unclear, and so is an offer in words the rules do not know. A refusal is read more widely. The rules read words, not meaning, so either reading can be wrong: read the sentence shown with the status, and set your own status where the app misread the posting. A list item is read with its heading ("What we don't offer" / "Visa sponsorship", "Not included: visa sponsorship"), a label with the value beside it or on the next line ("Visa sponsorship" / "No"), and a sentence that takes back the one before it ("Unfortunately, this role does not qualify") together with that one.

The list first shows the jobs that your sponsorship setting lets through. When it keeps jobs out, a line above the list says how many, and **Show all** shows them. The sponsorship filter, in the row under the search box beside **All**, **Qualified**, **New** and **Dismissed**, also lists one status at a time, or every job whatever its status. A job you add by hand is always saved; when the filter keeps it out of the view, the message says so.

**Dismissing a job.** The **Dismiss** button on a job (the crossed-out eye) hides it from the active list. You may say why, from a short list (the skills or the level do not fit, the location or work mode, no visa sponsorship, the pay, the company, not a role you want, the posting closed or filled, the same as another job, or other), and add a note; neither is required, and the app never chooses one for you. The job then shows its reason under **Dismissed**, and the **Insights** page counts the reasons (section 13). Analysing a dismissed job again takes it up again and clears its reason.

**Role family.** When a search imports a posting, or a job is analysed, the job keeps the role from your job search preferences that its title matched, such as ".NET Developer". It is recorded as it was then, and is what **Insights** groups jobs by; a job from before this version has none until it is analysed again, and is counted as "Not recorded".

## 7. Review a job and prepare your documents

Click a job to open its detail page. You will see:

- **Analysis** – the key requirements of the role.
- **Fit against your verified facts** – the fit score, and under **Why this score?** every part of it with its points and what they rest on (see below).
- **Visa sponsorship** – the status, the sentence of the posting it rests on, and a link to the posting. When a posting both refuses and offers, both sentences are shown and it is read as a refusal. If you know better, for example because the recruiter told you, choose **Your status**, say how you know and click **Save my status**. Your status stays when the posting is read again, when the job is analysed and when discovery refreshes it, the page keeps showing what the posting was read as, and **Use what the posting says** takes your status back. One thing does lose it: an earlier version of the app does not know your statuses, so if you go back to one and it saves a job, the statuses you set are gone from the file. Download an export first (**Settings**, **Backup & restore**).
- **Country conventions** – what is usual for a resume in that country: its name, length, spelling, the sections it usually has, and the dates. Personal details (a photo, date of birth, nationality, marital status) are described by what is usual there, for example "Common in Germany, and still your choice" or "Usually left out in the United States". The app never adds one; which ones your resume carries is your choice (**Settings**, **Job search preferences**, **Personal details on your resume**). The right to work is never added either: say it in your own words if you choose to.
- **Proposed resume changes** – after you prepare the application, each edit with its before and after text and the facts given as evidence. You accept or reject each edit, and only the edits you accepted are put up for approval and written. If you uploaded a resume for the job's country in **Settings**, you can switch between it and your own template.

Then:

1. Click **Analyze & match** if the job has not been analyzed yet.
2. Click **Prepare application**. The app proposes resume changes and drafts a cover letter. Nothing is written to a file, and nothing is put up for approval yet.
3. On the **Resume & emails** tab, open each change and click **Accept** or **Reject**. **Undo** makes a change undecided again; **Accept the N undecided** accepts every change you have not decided on. A change is accepted only while the facts it names are verified and it states nothing they do not (see below); otherwise the page says why.
4. Click **Compare with master** to see your master resume and the tailored copy side by side, paragraph by paragraph, with what became of each change and the keyword estimate before and after. **Preview resume** shows the tailored copy as a document.
5. Click **Ask for approval**. The approval covers the changes you accepted, and lists them; the rejected and undecided ones stay out of the resume.
6. Optionally click **Interview prep** to prepare for the interviews: questions from the posting with outlines made of your verified facts, your interviews, and links to study and practice resources (section 12).

Changing a decision after you asked for approval withdraws that approval, because it covered other changes; ask again when you are done. A resume that has been written cannot be changed: prepare the application again.

The note under the buttons says who does this work. With the Demo provider it happens on your computer. With an AI provider, the note names it and says what each button sends: the posting for the analysis (the fit score is then worked out on your computer, so your skills are not sent for it), and also your name, the names of your verified facts and the text of your master resume when an application is prepared. A job that has not been analysed yet is analysed first when you prepare an application or draft an email, which sends its description as well. A match that is out of date is worked out again on your computer, and nothing is sent for that.

### The keyword estimate

On the **Analysis & match** tab, **Estimate my resume** compares your master resume with the skills the analysis read in the posting. It is an estimate by fixed rules, worked out on your computer, and it is labelled so: it is not how any employer's system reads or ranks resumes, and the app makes no claim about one.

- **Coverage.** Each skill of the analysis is a term, required or preferred. A term counts when your resume has it as whole words, in any case and with a plural "s", or in another way of writing it: "CI CD" or "CICD" for "CI/CD", "K8s" for "Kubernetes", "JS" for "JavaScript". A term that is also a word of the language ("REST", "Go", "Rust") counts only as written. Required terms make up 75% of the estimate and preferred terms 25%; when the posting names only one kind, that kind makes up all of it.
- **Counted once.** A term counts once however often it stands, so repeating it raises nothing. A term that stands six times or more is pointed out.
- **A missing term.** If one of your verified facts states it, the page says so, and you may want to say it in your own words. If none does, it says **Do not add unless true**.
- **Structure.** The headings the job's country usually has, dates written one way, an e-mail address and a telephone number in the text (not only in a page header or footer), tables, text boxes and text in columns, and the file type. Each check says what it reads. Tables, text boxes and columns are read for Word documents only.

**Compare with master** on the **Resume & emails** tab shows the estimate of your master and of the tailored copy with the changes you accepted, so you can see what the changes do to it.

### How the fit score is worked out

The fit score is worked out on your computer by fixed rules, from the analysis of the job, your verified skills and your preferences. No AI model gives it: the same analysis, the same skills and the same preferences always give the same score. Analysing a job again may read the posting differently, with an AI provider in particular, and the score follows what was read. It is made of seven parts:

| Part | Points | What earns them |
|---|---|---|
| **Required skills** | 45 | The share of the skills the analysis lists as required that your verified skills cover. |
| **Preferred skills** | 10 | The same for the skills it lists as nice to have. |
| **Role** | 15 | The title matches one of your roles or its aliases (15), or is close to one (8). The current role of your profile is used only while you have saved no role of your own. |
| **Location** | 10 | The role is in a priority country (10), in another target country (8), in a wider area that one of them lies in (7), can be done from anywhere or is in a place you listed (6), or is remote without saying from where while you count such roles (4). Where the posting names no country, the country set for the job on its page is used, and the part says so. |
| **Work mode** | 5 | The posting mentions a work mode you accept. |
| **Visa sponsorship** | 10 | The posting, or your own status, says sponsorship is available (10) or possible (5). A refusal earns nothing. |
| **Freshness** | 5 | How recently the posting was published, where its job source gave the date: 5 points up to a week, 4 up to two weeks, 3 up to a month, 1 up to two months, 0 after that. A job you added by hand has no such date, and the part is left out. |

A skill of the posting is covered when one of your verified skills is named in it or names it as a whole word: "ASP.NET Core Web API" by "ASP.NET Core", "SQL" by "SQL Server". "Java" does not cover "JavaScript". A skill of one or two letters ("C", "R", "Go") is found only as it is written, and not inside a longer name: "Go" is not the "go" of "go the extra mile", and "R" is not in "R&D". Only verified skills count; an unverified fact earns nothing.

**A part that cannot be evaluated is left out.** When the posting names no place, the analysis lists no preferred skill, you have chosen no work mode, the posting says nothing about sponsorship or your sponsorship setting is **Off**, the part is shown as *not evaluated*. The score is the share of the points that could be evaluated, so missing information neither raises nor lowers it. **Why this score?** shows the sum, for example "54% is the share of the points that could be evaluated: 46 of 85".

Under the table the page says which reservations go with the score: that it rests on few points, that the analysis lists no required skill, that you have no verified skill yet, or that the title and the place were compared with the starting values of the configuration because you have saved none of your own.

The rules compare words; they do not understand the posting. The skills that yours are compared with are the ones the analysis read in the posting, and with an AI provider that reading is the provider's, so check them against the posting. The Demo provider finds only the skills on its own short list, as whole words, and lists a skill as nice to have only where the posting calls it a plus. A work mode counts when the posting mentions it, also in a sentence such as "this is not a remote role".

A job is marked as **Qualified** when its score reaches your **Minimum fit score** (**Settings**, **Job search preferences**; 60 unless the configuration says otherwise), and only when the score rests on required skills: a job whose analysis lists none is not qualified by its title and its place alone. After you change your verified skills, your preferences, the country of a job or your own sponsorship status, click **Update score** under **Why this score?**: it works the score out again from the same analysis, asks no AI model and sends nothing. **Re-analyze** reads the posting again as well. A score from an earlier version of the app has no parts, and how it was worked out is not recorded; **Update score** replaces it. A job of which nothing could be evaluated has no score, and the pages show a dash in place of a number.

**If you used an earlier version.** There an AI model gave the score, and a job that was in a preferred country got five points on top. Such a score is still shown, with a note that it has no parts. Analyse the job again to replace it; the new score can differ.

**What is proposed, and what is not.** Resume changes, cover letters and recruiter emails are written only from facts you verified.

- A resume change is proposed only when it quotes your resume as it is written and names at least one verified fact as its evidence. A change that does neither is left out, and so is a second change to text that an earlier change already replaces. A note above the tabs says how many were left out and why.
- A resume change may state only what the facts it names, or the text it replaces, state. A number, a name, a technology, a job title, a qualification or anything about the right to work that neither states is a reason to leave the change out; the note names what it stated. The change may name the job it is written for as that job ("… targeting the Backend Engineer position at Contoso"), but not as a job you held.
- A sentence of a cover letter or a recruiter email that states what no verified fact states is left out of the draft, and a note names it. The employer may be named beside the role or as the one you want to join, not as one you worked for. The greeting and the sign-off are kept; a first line that greets and then says more, and a line under the sign-off, such as a title, are checked as well. A draft in which no sentence is left is not kept.
- When no fact is verified yet, no resume change and no cover letter are written, no approval is requested, and the note says so. Verify facts on the **Profile** page first.
- When no master resume is on file, no resume change is proposed; the cover letter is still drafted. The same holds when the file is there but cannot be opened, and the note then says that.
- To write to a recruiter, enter the address you found yourself and click **Draft email**. It needs at least one verified fact as well.

The check reads words, not meaning. A claim made only of ordinary words ("led the team") passes when the change names a fact, so the facts a change names are shown beside it: read each change before you accept it.

**Evidence has to stay verified.** If you mark a fact unverified, reword it or delete it after a change was proposed, the change has lost its evidence. The job page then marks that evidence "not verified now", and the change can no longer be accepted, approved or executed: the app says which fact is missing. Verify the fact again, reject the change, or click **Prepare application** again to get changes that rest on what is verified now. A rejected change is not checked: it is never written.

## 8. Approve and execute (the Approvals page)

Anything that would leave your machine goes to **Approvals** first.

1. Open **Approvals**. Pending items show what will be sent and where. A resume approval lists the changes it covers: the ones you accepted.
2. Click **Approve** if it looks right, or **Reject** if not.
3. Approved items move to **Ready to execute**. They still do nothing until you click **Execute**.

If anything changes after you approve it (for example you edit an answer, the resume file changes, or you accept or reject another resume change), the approval no longer matches and you must approve again. Resume changes are also held back, at approval and at execution, while a fact they name as evidence is not verified or while one of them states what its facts do not (section 7). A resume version from before this version of the app counts every change as accepted, as its approval did; a change of it that states what its facts do not can only be rejected now.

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

Open **Applications** to see every application and its status (Applied, Recruiter replied, Interview, Offer, and so on). The page has three views; the one you chose last is shown again next time.

- **Board** shows each application as a card in the column of its stage: Found, Preparing, Applied, Interviewing, Offer and Closed. Drag a card to another column to move it. A column takes a card only when the move is allowed from where the card stands, and while you drag, the columns that cannot take it fade. When a column holds several statuses the card may move to (for example Rejected and Withdrawn under Closed), the card asks which one. With the keyboard, use the card's **Move** button: it lists exactly the moves that are allowed, and says which statuses the app also sets by itself. **Escape** closes the list. When a move is refused, the card goes back where it was and the page says why. Click a card's title to open its details in the list.
- **List** shows the details of each application: its status, the follow-up reminder, the review package, the browser application, the offer notes and the history. The status selector offers only the moves that are allowed.
- **Offers** shows the offers you noted side by side (see below).

Some statuses are also set by the app: **Matched** when a job is matched against your profile, **Shortlisted** when you choose **Prepare application**, **Resume prepared** when resume changes are proposed, **Awaiting approval** when you ask for approval of resume changes, **Approved** when you approve them, **Applied** when an approved submission goes through in the browser in LIVE mode, and **Recruiter contacted** when an approved recruiter email is sent. Rejecting the resume changes, or changing a decision or the template after they were approved, takes the application back to **Resume prepared**, because the approval no longer covers them. You can still set **Awaiting approval** or **Approved** by hand, for an application you made outside the app; setting them by hand records no approval and sends nothing. Every move, by you or by the app, is recorded on the **Activity** page.

- When you mark an application as **Applied**, a reminder is set for **7 days later** automatically. You can change or clear it.
- When a reminder falls due, the app writes a polite follow-up draft for it, once: at start-up and then every hour. It only writes the draft. It does not ask for approval and sends nothing. The draft appears on the **Emails** page, and the **Dashboard**, the board card and the application's details say that a draft is ready, with a link to it. Edit it there and click **Request approval to send**; it is sent only after you approve and execute it. Moving the reminder to another time lets the app write one new draft for the new time. If writing a draft fails partway, the app does not try again for that reminder, so that you never get two; if the **Emails** page has no draft for it, click **Draft email** in the application's details. To stop these drafts, set `FollowUps:ProposeDrafts` to `false` (see [local-development.md](local-development.md)).
- You can still click **Draft email** yourself, on the Dashboard or in the application's details.
- When the recruiter replies, the automatic reminder is cleared.

**Why an application closed.** An application that was rejected, withdrawn or closed can keep the reason, as you know it: no response, turned down with no reason given, the skills, the level, the location or work mode, visa sponsorship, the pay, another offer you took, the role, the company, the position filled or closed, or other, with a note. On the board, a card under **Closed** has **Add a reason** (or **Change reason**); in the list, the **Status** part of the details has the same. The reason is never required and never chosen by the app. It appears in the application's history and is counted on the **Insights** page.

### Offer notes

In an application's details, under **Offer**, click **Note an offer** to keep the terms of an offer as you receive them: the base pay with its currency (a code of three letters, such as EUR) and what period it is for, bonus, equity, location, work mode, start date, the date to answer by, benefits and notes. They are kept as you enter them, on your computer. Nothing is converted, estimated or compared with a market. The **Offers** view shows every offer you noted side by side, each in its own currency and for its own period, the one to answer first coming first. Noting an offer does not move the application; move it to **Offer** yourself. The Activity page records that offer notes were saved or deleted, and which fields they had, never the amounts. Deleting the job deletes its offer notes too.

### The history of an application

The **History** of an application, in its details and on the job page, lists what happened in time order: when the job was found, analysed and matched, the resume changes proposed and your decisions on them, each approval asked for and what became of it (given, rejected, expired unanswered, or invalidated, with the reason, when a record says when) and what was carried out, the emails drafted, the packages frozen and the forms filled, every move of the application, the follow-up reminder, the interview questions and interviews, and the offer notes. Each entry says which record it comes from; nothing is shown that no record holds. Reminders and interviews still to come are marked **Upcoming**.

## 12. Prepare for interviews

Open **Interview prep**, from the menu or from a job's page, and choose the job.

- **Questions to prepare** are built from the job's analysis by fixed rules: a question for each required skill (at most six), each responsibility (at most five) and the level the posting asks for. Each question has an outline of an answer made only of your verified facts, with the facts it rests on. A question that none of your verified facts supports is marked as a gap, and nothing is suggested for it: if you have done it, add the fact on the **Profile** page and verify it, then click **Build again**. A fact you stop verifying, or reword, no longer supports any outline, even once you verify the new wording; click **Build again** to use it.
- With an AI provider configured, you can tick **Ask … to word the outlines**. The questions and the verified facts they rest on are then sent to it. A point it words must rest on the facts of its own question and state nothing they do not; otherwise it is left out, and the outline keeps your facts' own words. With the Demo provider nothing is sent.
- Write **Your notes** under each question and save them. Building the questions again keeps your notes; a question the posting no longer leads to stays while it has notes, marked **No longer in the posting**.
- Under **Your interviews**, note each interview: its kind, date and time, and notes. They appear in the application's history.
- **Outside resources** below are links to study and practice material for the skills of the role. They open in a new tab; nothing is downloaded.

## 13. Other pages

| Page | Use it for |
|---|---|
| **Dashboard** | Pending approvals, top matches and due follow-ups at a glance. |
| **Insights** | How far your applications got, what came back, and the reasons you gave, for the jobs found in a range of time (see below). |
| **Emails** | Edit drafts (cover letters, outreach, follow-ups) and request approval to send. |
| **Interview prep** | Questions for a job with outlines made of your verified facts, your interviews, and links to study and practice resources. |
| **Activity** | A full record of everything the app did, and when. A tool call that asked the AI provider names the prompt it used and its version, such as `job-analysis@1`. |
| **Help** | Search this documentation and ask questions about the app. |

### Insights

**Insights** counts, each time you open it, from the records on your computer: nothing is estimated, stored or sent. Choose the jobs found in the last 30 days, 90 days (the start), 12 months, all, or a range of your own.

- **How far applications got** counts each application at the furthest stage it reached, whatever it stands at now: an application rejected after an interview counts as interviewed. Each stage shows its share of the stage before.
- **What came back** counts, of the applications sent, those answered: by a reply, an interview or an offer, or, shown apart, by a rejection with nothing before it.
- **Where rejections came** gives the furthest stage each rejected application had reached.
- The table below groups the jobs, as you choose, by **Source** (where they were found), **Role family** (the role their title matched, section 6), **Country** (the one you set for the job, or else the first one the posting names) or **Resume** (the master resume file a tailored version was made from).
- **Why jobs were dismissed** and **Why applications closed** count the reasons you gave, beside those given none.
- **Skills the postings asked for** counts, like **Skills employers ask for** on the Jobs page, the skills named by the postings of the range that are in your target countries and pass your sponsorship setting.
- **Checked against the audit log** compares every move in the applications' histories with the audit log, so that the figures can be checked rather than trusted. A move made by an earlier version of the app, or data restored without its audit log, can have no event; the page lists such moves.

A share such as "8 of 12" gets a percentage only from 20 up; below that you see the counts, marked **too few to compare**, because a percentage of a handful says little. The **Jobs** button beside a count lists the jobs it counts, each linked to its page.

## 14. Your first day – checklist

1. Start the app and sign up.
2. In **Settings**, keep **DEMO** mode, set your job preferences and upload your master resume.
3. In **Profile**, click **Add facts from resume**, choose what to add, then check each fact and mark it verified. Add anything the resume does not say yourself.
4. In **Jobs**, add one job you are interested in.
5. Open the job, review the match and resume changes, and click **Prepare application**.
6. Approve and execute it on **Approvals** (nothing real happens in DEMO).
7. Mark it **Applied** on **Applications** and see the 7-day reminder appear.
8. When you are comfortable, switch to **DRY_RUN**, then **LIVE**.

**To look around before entering your own data**, load the sample workspace: sign up, leave the app in DEMO mode, and run `powershell -File scripts/load-sample-workspace.ps1` from the repository folder. It asks for the account you created, uploads the resume of a fictional "Sample Candidate", adds what that resume says as unverified facts and adds two sample jobs. The sample resume is read on your computer by the built-in rules, whatever AI provider is selected. Nothing in it is verified; verify the sample facts you want the demo to use. The script runs only on a workspace in which nothing has been entered yet (no profile, fact, resume, job or job search preference), and every sample fact and job is labelled as a sample. To start again with your own data, stop the app and remove the data folder.

## 15. Troubleshooting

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
| "Nothing was prepared" after **Prepare application** | The note above the tabs gives the reason. Usually no fact is verified yet (verify facts on **Profile**), or no master resume is on file (upload one in **Settings**). |
| "No verified facts" when drafting a recruiter email | An email is written only from verified facts. Verify at least one on **Profile**. |
| "These resume changes cannot go ahead" when approving or executing | A fact the changes name as evidence is not verified any more: you marked it unverified, reworded it or deleted it, or an import or a restore changed it. Verify it again on **Profile**, or click **Prepare application** again (section 7). Changes that an earlier version of the app proposed can name evidence that is no fact at all; click **Prepare application** again for those. |
| "The AI provider settings changed after this page was opened" when adding facts from a resume | The provider was changed in another window. The page now shows where the resume would be read. Check it and click **Find facts in this resume** again. |
| The Base URL of an AI provider is refused | It must start with `https://` or `http://` and must not contain a user name, a password, a query (`?…`) or a fragment (`#…`). Enter the key in the **API key** field. |
| I forgot my password | Use **Forgot password** with your recovery code (section 3). |
| The API answers "400 Bad Request" with "Invalid Hostname" | The API answers only requests addressed to `localhost`, `127.0.0.1` or `[::1]`. Open the app at http://localhost:4200. To serve it under another name on purpose, see `AllowedHosts` in [local-development.md](local-development.md). |
| A job analysis fails with "answered with a redirect" | The AI provider's address in **Settings** points somewhere that forwards to another address. Nothing was sent there. If the address named in the message is the provider's, save it as the **Base URL**. |
| "The AI provider's answer could not be used: it has no …", or for a cover letter "did not contain both a subject and a body" | The provider answered, but without a part the feature needs (for example the required skills of a job). Nothing of the answer was used and nothing was filled in for it. Try again; if it keeps happening, the model may not follow the instruction to answer in JSON: try another model. **AI usage** in **Settings** counts such answers. |
| "… It was tried 3 times." or "did not answer within … seconds" | The provider refused for a while (too many requests, or a fault of its own) or did not answer in time. The app tries a failed call twice more, waiting as the provider asks, within two minutes a call (`Llm:*` in [local-development.md](local-development.md)). Try again later, or check the provider's status. |
| Something failed and the message ends with "(Reference: …)" | Open **Settings**, click **Check again** under **Setup check**, and fix what it reports. To ask for help, save the diagnostics file and quote the reference (section 4). |

For more detail, see [STARTUP_GUIDE.md](STARTUP_GUIDE.md), [approval-engine.md](approval-engine.md) and [BROWSER_AUTO_APPLY.md](BROWSER_AUTO_APPLY.md).
