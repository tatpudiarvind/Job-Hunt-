import { HelpArticle, HelpCategoryDefinition } from './help.models';

export const HELP_CATEGORIES: HelpCategoryDefinition[] = [
  { key: 'Getting Started', title: 'Getting Started', description: 'Core setup, startup, and first-use guidance.' },
  { key: 'Google OAuth', title: 'Google OAuth', description: 'Google Cloud setup, OAuth troubleshooting, and account connection guidance.' },
  { key: 'Gmail Integration', title: 'Gmail Integration', description: 'How Gmail is used by the application and what access is required.' },
  { key: 'Runtime & AI', title: 'Runtime & AI', description: 'Execution modes, LLM configuration, and runtime behavior.' },
  { key: 'Approvals', title: 'Approvals', description: 'Approval-first execution model and action control.' },
  { key: 'Data & Storage', title: 'Data & Storage', description: 'Local persistence, JSON storage, and data layout.' },
  { key: 'Deployment', title: 'Deployment', description: 'Production setup, secrets, environment configuration, and release guidance.' }
];

export const HELP_ARTICLES: HelpArticle[] = [
  {
    id: 'startup-overview',
    category: 'Getting Started',
    title: 'How do I start the full application?',
    summary: 'Build and run the backend and frontend together for local development.',
    keywords: ['start', 'run', 'build', 'backend', 'frontend', 'startup', 'local'],
    answer: 'Use the local startup workflow from the repository root so the backend and frontend are built before launch. The application uses a .NET backend and Angular frontend. Confirm the .NET 10 SDK and Node.js are installed, then follow the startup guide to build and start both services. The frontend runs on localhost:4200 and the API typically runs on localhost:5228.',
    references: [
      { title: 'Startup Guide', path: 'docs/STARTUP_GUIDE.md' },
      { title: 'Local Development', path: 'docs/local-development.md' }
    ]
  },
  {
    id: 'account-recovery',
    category: 'Getting Started',
    title: 'What if I forget my password?',
    summary: 'Use the recovery code that was shown when the account was created. It is shown once and it works once.',
    keywords: ['password', 'forgot', 'reset', 'recovery code', 'account', 'locked out', 'sign in'],
    answer: 'When the account is created the app shows a recovery code once. Keep it somewhere safe, away from this computer. On the sign-in page choose “Forgot password?”, then enter the new password together with either your current password or the recovery code. A recovery code works once: after it has been used the app shows the next one, and the old one stops working. While signed in you can replace the code under Settings, which asks for your password. Only a hash of the code is stored, so the app cannot show a lost code again. An account created by an earlier version has no code until you create one under Settings or change the password.',
    references: [
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' },
      { title: 'Local Development', path: 'docs/local-development.md' }
    ]
  },
  {
    id: 'setup-check',
    category: 'Getting Started',
    title: 'Something does not work. How do I check the setup or ask for help?',
    summary: 'Open Settings and click “Check again” under Setup check. To ask for help, save the diagnostics file, read it, and quote the reference shown with the error.',
    keywords: ['setup check', 'diagnostics', 'not working', 'error', 'reference', 'health', 'support', 'help', 'worker', 'troubleshoot'],
    answer: 'The Setup check card in Settings checks the parts of the app on this computer: that the data folder can be written to and has room, that every data file can be read, that the Worker answers when one is set up, that the AI provider\'s settings can be used, and when the follow-up check last ran. Each part says In order, Look at this, Not working or Not set up, with what to do. Nothing is sent anywhere and the AI provider is not called. When a request fails on the API\'s side, the message ends with “(Reference: …)”; the same reference stands beside what happened in that day\'s log. “Save diagnostics file” saves the checks, your settings without secrets and the last 200 lines of the log, with every secret the app knows taken out and your user folder written as %USERPROFILE%. The log lines still name the jobs and companies you worked on, so read the file before you share it.',
    references: [
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' },
      { title: 'Logging', path: 'docs/logging.md' }
    ]
  },
  {
    id: 'google-oauth-config',
    category: 'Google OAuth',
    title: 'How do I configure Google OAuth in the application?',
    summary: 'Enter the Google Client ID, Client Secret, and Redirect URI from Settings and save them through the backend into protected local storage.',
    keywords: ['google', 'oauth', 'client id', 'client secret', 'redirect uri', 'settings', 'protected storage'],
    answer: 'Open Settings and go to the Google / Gmail section. Enter the Google Client ID, Client Secret, and Redirect URI, then save the settings. The backend stores the client secret in protected local storage and keeps only non-secret Google settings in the local data directory. After saving, use Connect Google to complete the Google consent flow.',
    references: [
      { title: 'Google OAuth Configuration Guide', path: 'docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md' },
      { title: 'Google OAuth User Flow', path: 'docs/GOOGLE_OAUTH_USER_FLOW.md' }
    ]
  },
  {
    id: 'google-cloud-setup',
    category: 'Google OAuth',
    title: 'What must be configured in Google Cloud Console?',
    summary: 'Enable Gmail API, configure Branding, Audience, Clients, and Data Access in Google Auth Platform.',
    keywords: ['google cloud', 'gmail api', 'branding', 'audience', 'clients', 'data access', 'test users'],
    answer: 'In Google Cloud Console, enable Gmail API first. Then configure the Google Auth Platform sections: Branding for app information, Audience with External and Testing plus your test users, Clients with the exact redirect URI, and Data Access with the Gmail and email scopes required by the app. The redirect URI must match exactly, including protocol, port, and path.',
    references: [
      { title: 'Google Cloud Setup', path: 'docs/GMAIL_GOOGLE_CLOUD_SETUP.md' },
      { title: 'Google OAuth Configuration Guide', path: 'docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md' }
    ]
  },
  {
    id: 'google-invalid-client',
    category: 'Google OAuth',
    title: 'How do I fix invalid_client errors?',
    summary: 'Check that the Client ID and Client Secret are valid, matched, and loaded by the backend.',
    keywords: ['invalid_client', '401', 'client id', 'client secret', 'oauth'],
    answer: 'An invalid_client error usually means Google does not accept the OAuth client configuration. Confirm the Client ID and Client Secret belong to the same Google OAuth client, ensure they were saved correctly in the application, and if necessary regenerate the client secret in Google Cloud Console and save the updated value again. Restarting the backend should not normally be required after saving settings.',
    references: [
      { title: 'Google OAuth 401 Fix', path: 'docs/GMAIL_OAUTH_401_FIX.md' },
      { title: 'Google OAuth Configuration Guide', path: 'docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md' }
    ]
  },
  {
    id: 'google-redirect-uri',
    category: 'Google OAuth',
    title: 'How do I fix redirect_uri_mismatch?',
    summary: 'Register the exact callback URI in the Google OAuth client configuration.',
    keywords: ['redirect_uri_mismatch', 'redirect uri', 'callback', 'localhost:5228', 'localhost:7288'],
    answer: 'This error occurs when the redirect URI sent by the application does not exactly match an authorized redirect URI in Google Cloud Console. Add the exact callback URI used by the app, such as http://localhost:5228/api/integrations/google/callback, and also add the HTTPS localhost callback if your backend uses that profile. The values must match exactly without path or trailing-slash differences.',
    references: [
      { title: 'Google OAuth Configuration Guide', path: 'docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md' },
      { title: 'Google Cloud Setup', path: 'docs/GMAIL_GOOGLE_CLOUD_SETUP.md' }
    ]
  },
  {
    id: 'google-access-denied',
    category: 'Google OAuth',
    title: 'Why do I see access_denied or app not verified?',
    summary: 'The app is in testing mode and your Google account must be added as a test user.',
    keywords: ['access_denied', 'not verified', 'test users', 'audience', 'google testing'],
    answer: 'When the Google OAuth app is still in Testing mode, only approved test users may use it. Add the target Google account under Audience > Test users in Google Auth Platform, save the change, wait a few minutes for it to propagate, and retry the connection flow.',
    references: [
      { title: 'Google OAuth Configuration Guide', path: 'docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md' },
      { title: 'Google OAuth User Flow', path: 'docs/GOOGLE_OAUTH_USER_FLOW.md' }
    ]
  },
  {
    id: 'google-session-invalid',
    category: 'Google OAuth',
    title: 'Why did the Google sign-in session become invalid?',
    summary: 'The OAuth state must survive between the authorize and callback requests.',
    keywords: ['session expired', 'invalid state', 'oauth state', 'google authorization failed'],
    answer: 'This was caused by the OAuth service storing state in memory while being created with a transient lifetime. The service was updated to use a singleton lifetime so the authorization state survives the Google round trip. If this error appears again, restart the backend and retry the flow from the beginning.',
    references: [
      { title: 'Google OAuth Configuration Guide', path: 'docs/GOOGLE_OAUTH_CONFIGURATION_GUIDE.md' },
      { title: 'OAuth Implementation Summary', path: 'docs/OAUTH_IMPLEMENTATION_SUMMARY.md' }
    ]
  },
  {
    id: 'gmail-usage',
    category: 'Gmail Integration',
    title: 'What does Gmail integration allow the app to do?',
    summary: 'The application can read messages, create drafts, and send emails after approval.',
    keywords: ['gmail', 'read emails', 'send emails', 'drafts', 'permissions'],
    answer: 'Gmail integration allows the application to read Gmail messages, create drafts, and send emails through the connected account. The product follows an approval-first model, so external actions are intended to happen only after explicit approval. The app also stores the connected account information needed for the integration flow.',
    references: [
      { title: 'Gmail Integration', path: 'docs/gmail-integration.md' },
      { title: 'Approval Engine', path: 'docs/approval-engine.md' }
    ]
  },
  {
    id: 'approvals-overview',
    category: 'Approvals',
    title: 'How does the approval system work?',
    summary: 'Potentially impactful external actions are gated behind explicit approvals.',
    keywords: ['approval', 'approvals', 'execute', 'safety', 'external actions'],
    answer: 'ArvindJobHunter uses an approval-first execution model. Potentially impactful actions such as external communications or document-writing operations are presented for explicit approval before execution. This model provides traceability, control, and a clear separation between preparation and actual side effects.',
    references: [
      { title: 'Approval Engine', path: 'docs/approval-engine.md' },
      { title: 'Architecture', path: 'docs/architecture.md' }
    ]
  },
  {
    id: 'runtime-modes',
    category: 'Runtime & AI',
    title: 'What are the Demo, Dry Run, and Live modes?',
    summary: 'The execution mode decides what executing an approved action does. It does not decide who analyses your jobs and your resume.',
    keywords: ['demo', 'dry run', 'live', 'mode', 'runtime', 'offline'],
    answer: 'The execution mode decides what happens when you execute an action you approved. In Demo and Dry Run modes the result is only recorded on this computer: no email is sent, Gmail is not contacted and no document is written. Live mode writes the document, uses Gmail or submits the application form in the browser, and only for an action you approved and then executed. The mode does not choose who analyses jobs and writes the proposals. That is the AI provider, which is selected separately in Settings, so a provider other than Demo receives job and resume text in every mode, Demo included. Job discovery, importing a posting from its address, the browser assistant and a connected Google account also use the internet when you use them, whatever the mode.',
    references: [
      { title: 'LLM Provider', path: 'docs/llm-provider.md' },
      { title: 'Approval Engine', path: 'docs/approval-engine.md' }
    ]
  },
  {
    id: 'ai-provider-data',
    category: 'Runtime & AI',
    title: 'What is sent to the AI provider?',
    summary: 'With the Demo provider nothing is sent. Another provider receives the job posting, the names of your verified facts and your resume text for the action you start.',
    keywords: ['ai provider', 'llm', 'privacy', 'data', 'sent', 'openai', 'gemini', 'resume text', 'cloud', 'offline'],
    answer: 'The Demo provider works on this computer and sends nothing. With an OpenAI-compatible provider or Gemini, each action sends what it needs to the address saved in Settings. Analysing a job sends its title, company and description; the fit score is then worked out on this computer by fixed rules, and your verified skills are not sent for it. Preparing an application also sends your name, the type and name of up to 40 verified facts, and the text of the master resume used for the job. Drafting a recruiter email sends the job title, the company, your name and the type and name of up to 40 verified facts. A job that has not been analysed yet is analysed first when you prepare an application or draft an email, which sends its description as well. A match that is out of date because your verified skills changed is worked out again on this computer from the analysis that is stored, and nothing is sent for that. Finding facts in your resume sends up to 8,000 characters of the resume, unless you choose to read it on this computer with the built-in rules. Only verified facts are listed for the provider, each by its type and name; the resume text is sent as it is written, contact details included. This applies in Demo and Dry Run modes as well, because the execution mode does not choose the provider. A provider that runs on this computer, such as a local model server, keeps the text on this computer.',
    references: [
      { title: 'LLM Provider', path: 'docs/llm-provider.md' },
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' }
    ]
  },
  {
    id: 'fit-score',
    category: 'Runtime & AI',
    title: 'How is the fit score of a job worked out?',
    summary: 'By fixed rules, from the job\'s analysis, your verified skills and your job search preferences. No AI model gives the score, and the job page shows every part of it.',
    keywords: ['fit', 'score', 'match', 'qualified', 'threshold', 'breakdown', 'points', 'weights', 'why'],
    answer: 'The score is worked out on this computer by fixed rules from the analysis of the job, your verified skills and your preferences: the same analysis, the same skills and the same preferences always give the same score. Analysing a job again may read the posting differently, with an AI provider in particular, and the score follows what was read. It has seven parts: required skills (45 points), preferred skills (10), role (15), location (10), work mode (5), visa sponsorship (10) and freshness (5). A skill of the posting counts only when one of your verified skills covers it. A part that cannot be evaluated, such as the location of a posting that names no place, is left out: the score is the share of the points that could be evaluated, so missing information neither raises nor lowers it. The job page lists every part with its points and what they rest on, and says which reservations go with the score. The skills that yours are compared with are the ones the analysis read in the posting; with an AI provider that reading is the provider\'s, and the Demo provider only finds the skills on its own short list, so check them against the posting. A job is marked as qualified when its score reaches the minimum fit score under Job search preferences in Settings, and only when the score rests on required skills. After you change your verified skills, your preferences, the country of a job or your own sponsorship status, choose “Update score” on the job page: it works the score out again from the same analysis and sends nothing. A score from an earlier version of the app has no parts, and how it was worked out is not recorded; “Update score” replaces it as well. Freshness counts the days since the posting was published, where its job source gave that date: 5 points up to a week, 4 up to two weeks, 3 up to a month, 1 up to two months, 0 after that. A job you added by hand has no such date, and the part is left out.',
    references: [
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' }
    ]
  },
  {
    id: 'ai-usage',
    category: 'Runtime & AI',
    title: 'What does AI usage count, and where does a cost come from?',
    summary: 'Every call to an AI provider is counted on this computer by month, model and prompt. A cost is shown only from the prices you enter.',
    keywords: ['ai usage', 'tokens', 'cost', 'price', 'retry', 'prompt version', 'openai', 'gemini', 'billing'],
    answer: 'AI usage in Settings counts each call this computer made to an AI provider, by month, provider, model and prompt: how many calls, how many answers could not be used because they lacked a part the feature needs, how many failed, how many attempts were made again, and the tokens the provider reported. A call that fails in a way that may pass, such as too many requests or a fault of the provider, is tried twice more within two minutes. The Demo provider makes no call and is not counted. The app has no price list of its own: enter what you pay per million input and output tokens for a model under Prices, and a cost is shown for it in its currency. No text of a prompt or an answer is kept for the count, and nothing of it is sent anywhere. Each prompt has a version, such as job-analysis@1, which the Activity page names on each tool call that used it.',
    references: [
      { title: 'LLM Provider', path: 'docs/llm-provider.md' },
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' }
    ]
  },
  {
    id: 'json-storage',
    category: 'Data & Storage',
    title: 'Where is application data stored?',
    summary: 'The application currently uses JSON-based local persistence under the configured data directory.',
    keywords: ['storage', 'json', 'data directory', 'persistence', 'files'],
    answer: 'The application currently persists its data in JSON files under the configured storage data directory. This includes settings, audit information, approvals, jobs, applications, resumes, and integration-related state. The JSON storage documentation describes the expected layout and persistence behavior.',
    references: [
      { title: 'JSON Storage', path: 'docs/json-storage.md' },
      { title: 'Architecture', path: 'docs/architecture.md' }
    ]
  },
  {
    id: 'backup-contents',
    category: 'Data & Storage',
    title: 'What does a backup contain, and what does it leave out?',
    summary: 'The export holds your data files without any secret. Resume and cover-letter documents are not part of it.',
    keywords: ['backup', 'export', 'import', 'restore', 'zip', 'secrets', 'move', 'new computer'],
    answer: 'The export under Settings is a .zip of the data files: jobs with the reasons you dismissed them for, applications with their packages and the reasons they closed, approvals, receipts, resume versions, email drafts, browser applications, agent runs, the audit log, your profile and facts, the LinkedIn and GitHub reviews, offer notes, interview plans, the AI usage counts, the job-search preferences and the settings. It never contains the account file with the password and recovery-code hashes, the Google tokens, API keys or the encryption keys, so after restoring on another computer you create the account and enter the keys again. The resume and cover-letter documents in the resumes folder are not exported; copy that folder yourself and upload the master resume again. Importing replaces the current data files and keeps a backup copy of the previous ones in the data directory.',
    references: [
      { title: 'JSON Storage', path: 'docs/json-storage.md' },
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' }
    ]
  },
  {
    id: 'insights',
    category: 'Data & Storage',
    title: 'What do the figures on the Insights page count?',
    summary: 'They are counted from your records each time you open the page: how far applications got, what came back, and the reasons you gave. Nothing is estimated, stored or sent.',
    keywords: ['insights', 'analytics', 'funnel', 'response rate', 'interview rate', 'statistics', 'reasons', 'dismissed', 'rejected', 'too few'],
    answer: 'Insights counts the jobs found in the range you choose, 90 days to start with, from the records on this computer. An application counts at the furthest stage it reached, so one rejected after an interview counts as interviewed. What came back counts the replies, interviews and offers of the applications sent, and apart from them a rejection with nothing before it. The jobs can be grouped by source, role family, country or the master resume a tailored version was made from. A share gets a percentage only when it rests on 20 or more; below that you see the counts, marked too few to compare. The reasons count only what you chose when you dismissed a job or recorded why an application closed; the app never chooses a reason. The Jobs button beside a count lists the jobs it counts, and the last card checks every move of the applications against the audit log and lists any that do not match.',
    references: [
      { title: 'User Guide', path: 'docs/USER_GUIDE.md' }
    ]
  },
  {
    id: 'production-oauth',
    category: 'Deployment',
    title: 'What is required for production deployment of Google OAuth?',
    summary: 'Production requires environment-specific redirect URIs, secure secret storage, and verified operational configuration.',
    keywords: ['production', 'deploy', 'oauth', 'secrets', 'redirect uri', 'key vault'],
    answer: 'For production deployment, configure the Google OAuth Client ID, Client Secret, and Redirect URI per environment. Use secure secret storage such as environment variables or a secret manager, ensure production uses HTTPS redirect URIs, and verify the OAuth client configuration in Google Cloud Console. Production deployment guidance also includes validation and troubleshooting steps.',
    references: [
      { title: 'Production Deployment Guide', path: 'docs/PRODUCTION_DEPLOYMENT_GUIDE.md' },
      { title: 'Google OAuth User Flow', path: 'docs/GOOGLE_OAUTH_USER_FLOW.md' }
    ]
  }
];
