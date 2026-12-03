import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { CountryProfile, Job, JobApplication, JobFitBreakdown, JobPipelineResult, ResumeChange, ResumeVersion, Settings, SponsorshipEvidence, SponsorshipStatus } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { JobDetailComponent } from './job-detail.component';

const job: Job = {
  id: 'job-1', title: 'Backend Engineer', company: 'Contoso GmbH', location: 'Berlin, Germany', source: 'MANUAL', url: 'https://careers.example.com/jobs/1',
  description: 'We need C# and Azure experience.', status: 'QUALIFIED', createdAt: '2026-11-23T09:00:00Z', updatedAt: '2026-11-23T09:00:00Z',
  analysis: { requiredSkills: ['C#'], niceToHaveSkills: [], seniorityLevel: 'Not stated', summary: 'A backend role.', responsibilities: [] },
  match: { score: 100, matchedSkills: ['C#'], missingSkills: [], reason: 'All required skills are verified.', matchedAt: '2026-11-23T09:05:00Z' }
};

const application: JobApplication = {
  id: 'application-1', jobId: 'job-1', status: 'SHORTLISTED', resumeVersionId: null, coverLetterDraftId: null, notes: null,
  createdAt: '2026-11-23T09:00:00Z', updatedAt: '2026-11-23T09:00:00Z', history: []
};

const country: CountryProfile = {
  code: 'DE', name: 'Germany', documentName: 'Lebenslauf', maxPages: 2, photoExpected: true, includeDateOfBirth: false, includeNationality: false,
  spelling: 'UK', dateFormat: 'MM.yyyy', requiredSections: [], notes: []
};

const demo: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: 'C:\\data\\resumes\\master-Resume.docx', masterResumeExists: true, dataDirectory: 'C:\\data'
};

describe('JobDetailComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<JobDetailComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function open(settings: Settings): Promise<void> {
    api['settings'].mockResolvedValue(settings);
    fixture = TestBed.createComponent(JobDetailComponent);
    page = fixture.nativeElement as HTMLElement;
    fixture.componentRef.setInput('id', job.id);
    await settle();
  }

  function button(label: string): HTMLButtonElement {
    const found = Array.from(page.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes(label));
    if (!found) throw new Error(`No button says ${label}`);
    return found;
  }

  // The tab strip watches its own size; the test DOM has no layout, so there is nothing to watch.
  beforeAll(() => vi.stubGlobal('ResizeObserver', class { observe(): void { } unobserve(): void { } disconnect(): void { } }));
  afterAll(() => vi.unstubAllGlobals());

  beforeEach(() => {
    api = {
      settings: vi.fn(), job: vi.fn().mockResolvedValue(job), applications: vi.fn().mockResolvedValue([application]), resumes: vi.fn().mockResolvedValue([]),
      emails: vi.fn().mockResolvedValue([]), countryProfile: vi.fn().mockResolvedValue(country), facts: vi.fn().mockResolvedValue([]),
      analyzeJob: vi.fn(), updateJobScore: vi.fn(), prepareJob: vi.fn(), recruiterEmail: vi.fn(), setJobSponsorship: vi.fn()
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [JobDetailComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  it('says beside the actions which AI provider receives the posting and the resume, before any of them is started', async () => {
    await open({ ...demo, mode: 'DEMO', llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmBaseUrl: 'https://llm.example.com/v1/', llmModel: 'llama3.1:8b', llmConfigured: true });

    const notice = page.querySelector('[data-testid="llm-notice"]')!;
    expect(notice.textContent).toContain('Gateway');
    expect(notice.textContent).toContain('(llama3.1:8b at llm.example.com)');
    expect(notice.textContent).toContain('also sends your name, the names of your verified facts and the text of the master resume used for the job, contact details included');
    // It stands in the same card as the buttons it is about.
    expect(notice.closest('section')).toBe(button('Prepare application').closest('section'));
    expect(api['analyzeJob']).not.toHaveBeenCalled();
    expect(api['prepareJob']).not.toHaveBeenCalled();
    expect(api['recruiterEmail']).not.toHaveBeenCalled();
  });

  it('says that nothing is sent anywhere when the offline provider does the work', async () => {
    await open(demo);

    expect(page.querySelector('[data-testid="llm-notice"]')!.textContent).toContain('Nothing is sent to an AI provider.');
  });

  it('shows why "Prepare application" left something out, and does not report it as done', async () => {
    const notes = ['No resume change was proposed: no fact about you is verified yet, and a change needs a verified fact as evidence.'];
    const result: Pick<JobPipelineResult, 'resume' | 'coverLetter' | 'resumeApproval' | 'notes'> = { resume: null, coverLetter: null, resumeApproval: null, notes };
    api['prepareJob'].mockResolvedValue(result);
    await open(demo);
    expect(page.querySelector('[data-testid="prepare-notes"]')).toBeNull();

    button('Prepare application').click();
    await settle();

    expect(api['prepareJob']).toHaveBeenCalledWith('job-1');
    expect(notify.info).toHaveBeenCalledWith(`Nothing was prepared. ${notes[0]}`);
    expect(notify.success).not.toHaveBeenCalled();
    expect(page.querySelector('[data-testid="prepare-notes"]')!.textContent).toContain(notes[0]);
    // Outside the tabs: it is seen whichever tab is open.
    expect(page.querySelector('[data-testid="prepare-notes"]')!.closest('p-tabpanel')).toBeNull();
  });

  it('shows evidence against the facts as they are now, and says when a proposed change has lost its evidence', async () => {
    const change = { section: 'SUMMARY', oldText: 'Backend engineer.', newText: 'Backend engineer with C# and Kubernetes.', evidence: ['CandidateFact:C#', 'CandidateFact:Kubernetes'] };
    const proposed: ResumeVersion = {
      id: 'resume-1', jobId: 'job-1', masterPath: 'C:\\data\\resumes\\master-Resume.docx', outputPath: null, status: 'PROPOSED', changes: [change],
      approvalId: 'approval-1', createdAt: '2026-11-23T09:10:00Z'
    };
    const fact = (name: string, isVerified: boolean) => ({ id: name, factType: 'SKILL', name, value: name, isVerified });
    api['resumes'].mockResolvedValue([proposed]);
    // Both facts were verified when the change was proposed. Kubernetes was withdrawn since.
    api['facts'].mockResolvedValue([fact('C#', true), fact('Kubernetes', false)]);
    await open(demo);
    const component = fixture.componentInstance;

    expect(component.isVerifiedNow('CandidateFact:C#')).toBe(true);
    expect(component.isVerifiedNow('CandidateFact:c#')).toBe(true);
    expect(component.isVerifiedNow('CandidateFact:Kubernetes')).toBe(false);
    // Evidence that names no fact at all, as earlier versions stored it, is not evidence either.
    expect(component.isVerifiedNow('Job asks for Kubernetes')).toBe(false);
    expect(component.evidenceWithdrawn(proposed)).toBe(true);
    expect(page.querySelector('[data-testid="evidence-withdrawn"]')!.textContent).toContain('cannot be approved or applied');
    // A rejected change is neither approved nor written, so its evidence does not matter.
    expect(component.evidenceWithdrawn({ ...proposed, changes: [{ ...change, decision: 'REJECTED' }] })).toBe(false);

    // With every fact verified there is nothing to say.
    api['facts'].mockResolvedValue([fact('C#', true), fact('Kubernetes', true)]);
    await component.load();
    fixture.detectChanges();
    expect(component.evidenceWithdrawn(proposed)).toBe(false);
    expect(page.querySelector('[data-testid="evidence-withdrawn"]')).toBeNull();

    // When the facts cannot be read, no verdict is given either way.
    api['facts'].mockRejectedValue(new Error('offline'));
    await component.load();
    fixture.detectChanges();
    expect(component.isVerifiedNow('CandidateFact:Kubernetes')).toBeNull();
    expect(page.querySelector('[data-testid="evidence-withdrawn"]')).toBeNull();
  });

  describe('resume change decisions', () => {
    const change = (id: string, decision: ResumeChange['decision'], decidedAt: string | null = null): ResumeChange =>
      ({ id, section: 'SUMMARY', oldText: `old ${id}`, newText: `new ${id}`, evidence: ['CandidateFact:C#'], decision, decidedAt });
    const version = (changes: ResumeChange[], more: Partial<ResumeVersion> = {}): ResumeVersion => ({
      id: 'resume-1', jobId: 'job-1', masterPath: 'C:\\data\\resumes\\master-Resume.docx', outputPath: null, status: 'PROPOSED', changes,
      approvalId: null, createdAt: '2026-11-23T09:10:00Z', ...more
    });
    const text = (testId: string) => page.querySelector(`[data-testid="${testId}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;

    beforeEach(() => {
      api['facts'].mockResolvedValue([{ id: 'c#', factType: 'SKILL', name: 'C#', value: 'C#', isVerified: true }]);
      api['decideResumeChange'] = vi.fn();
      api['requestResumeApproval'] = vi.fn().mockResolvedValue({ id: 'approval-1', status: 'PENDING' });
    });

    it('counts the decisions, accepts the undecided changes on request, and asks for approval of the accepted ones only', async () => {
      const proposed = version([change('c1', 'PROPOSED'), change('c2', 'PROPOSED'), change('c3', 'REJECTED', '2026-11-23T09:20:00Z')]);
      api['resumes'].mockResolvedValue([proposed]);
      await open(demo);

      expect(text('decision-summary')).toContain('0 accepted · 1 rejected · 2 to decide');
      expect(Array.from(page.querySelectorAll('[data-testid="decision"]')).map(chip => chip.textContent!.trim())).toEqual(['To decide', 'To decide', 'Rejected']);
      expect(text('approval-scope')).toBe('Accept at least one change to ask for approval. Nothing is written until the approval is executed.');
      expect(button('Ask for approval').disabled).toBe(true);

      const accepted = version([change('c1', 'ACCEPTED', '2026-11-23T09:30:00Z'), change('c2', 'ACCEPTED', '2026-11-23T09:30:00Z'), change('c3', 'REJECTED', '2026-11-23T09:20:00Z')]);
      api['resumes'].mockResolvedValue([accepted]);
      button('Accept the 2 undecided').click();
      await settle();

      expect(api['decideResumeChange'].mock.calls).toEqual([['resume-1', 'c1', 'ACCEPTED'], ['resume-1', 'c2', 'ACCEPTED']]);
      expect(text('decision-summary')).toContain('2 accepted · 1 rejected · 0 to decide');
      expect(text('approval-scope')).toBe('Approval covers the 2 accepted change(s); 1 rejected stay out of the resume. Nothing is written until the approval is executed.');

      button('Ask for approval').click();
      await settle();

      expect(api['requestResumeApproval']).toHaveBeenCalledWith('resume-1');
      expect(notify.success).toHaveBeenCalledWith('Approval asked for 2 accepted change(s). Review it under Approvals; nothing is written until it is executed.');
    });

    it('stops accepting at the first change the API refuses, says why where it is seen, and shows the page as it is then', async () => {
      const reason = 'These resume changes cannot go ahead: the change to “SUMMARY” states “twelve”, which neither the facts it names nor the text it replaces state.';
      api['resumes'].mockResolvedValue([version([change('c1', 'PROPOSED'), change('c2', 'PROPOSED'), change('c3', 'PROPOSED')])]);
      api['decideResumeChange'].mockResolvedValueOnce(version([])).mockRejectedValueOnce(new HttpErrorResponse({ status: 409, error: { title: 'Change not accepted', detail: reason } }));
      await open(demo);
      api['resumes'].mockResolvedValue([version([change('c1', 'ACCEPTED', '2026-11-23T09:30:00Z'), change('c2', 'PROPOSED'), change('c3', 'PROPOSED')])]);

      button('Accept the 3 undecided').click();
      await settle();

      expect(api['decideResumeChange']).toHaveBeenCalledTimes(2);
      expect(notify.error).toHaveBeenCalledWith(reason);
      expect(page.querySelector('.alert.error')!.textContent).toContain(reason);
      expect(text('decision-summary')).toContain('1 accepted · 0 rejected · 2 to decide');
    });

    it('records a decision on one change, and says so when it withdrew the approval asked for earlier', async () => {
      const c1 = change('c1', 'ACCEPTED', '2026-11-23T09:30:00Z');
      const pending = version([c1], { approvalId: 'approval-1' });
      api['resumes'].mockResolvedValue([pending]);
      api['decideResumeChange'].mockResolvedValue(version([{ ...c1, decision: 'REJECTED' }]));
      await open(demo);
      const component = fixture.componentInstance;

      await component.decide(pending, c1, 'REJECTED');

      expect(api['decideResumeChange']).toHaveBeenCalledWith('resume-1', 'c1', 'REJECTED');
      expect(notify.info).toHaveBeenCalledWith('The approval asked for earlier covered other changes, so it was withdrawn. Ask for approval again when you are done.');

      // A change stored before changes had ids cannot be decided on, and nothing is asked of the API for it.
      await component.decide(pending, { ...c1, id: undefined }, 'REJECTED');
      expect(api['decideResumeChange']).toHaveBeenCalledTimes(1);
    });

    it('counts a change from before decisions existed as accepted, and offers no decision once the resume is written', async () => {
      api['resumes'].mockResolvedValue([version([change('c1', undefined)], { status: 'GENERATED', outputPath: 'C:\\data\\resumes\\tailored\\x.docx' })]);
      await open(demo);

      expect(text('decision-summary')).toContain('1 accepted · 0 rejected · 0 to decide');
      expect(text('approval-scope')).toBe('This tailored resume is written. Prepare the application again to change it.');
      expect(page.querySelector('[data-testid="request-approval"]')).toBeNull();
      expect(page.querySelector('[data-testid="accept-all"]')).toBeNull();
    });
  });

  it('shows what a drafted recruiter email left out, and that nothing was sent', async () => {
    const note = 'The email leaves out 1 sentence(s) of the draft that stated what no verified fact states: “I have twelve years of it.”';
    api['recruiterEmail'].mockResolvedValue({ id: 'email-1', to: 'jane@contoso.example', notes: [note] });
    await open(demo);
    fixture.componentInstance.recipient = 'jane@contoso.example';

    await fixture.componentInstance.draftRecruiter();
    fixture.detectChanges();

    expect(api['recruiterEmail']).toHaveBeenCalledWith('job-1', 'jane@contoso.example');
    expect(page.querySelector('[data-testid="prepare-notes"]')!.textContent).toContain(note);
    expect(notify.info).toHaveBeenCalledWith('Recruiter email drafted, with sentences left out; the note above the tabs names them. Nothing has been sent.');
    expect(notify.success).not.toHaveBeenCalled();
  });

  it('describes each personal detail by what is usual in the country, and says the choice is the user\'s', async () => {
    api['countryProfile'].mockResolvedValue({
      ...country, optionalDetails: [
        { key: 'photo', label: 'Photo', common: true, custom: 'Common in Germany, and still your choice.' },
        { key: 'maritalStatus', label: 'Marital status', common: false, custom: 'Usually left out in Germany.' }
      ]
    });
    await open(demo);

    const items = Array.from(page.querySelectorAll('[data-testid="optional-details"] li')).map(item => item.textContent!.replace(/\s+/g, ' ').trim());
    expect(items).toEqual(['Photo: Common in Germany, and still your choice.', 'Marital status: Usually left out in Germany.']);
    expect(page.textContent).toContain('Each is your choice, and the app never adds one.');
    expect(page.textContent).not.toContain('photo common');
  });

  describe('keyword estimate and comparison', () => {
    const estimate = {
      rulesVersion: 'ats-estimate-1', source: 'MASTER', resumeVersionId: null, resumeFile: 'master-Resume.docx',
      required: { found: 1, total: 1, percent: 100 }, preferred: { found: 0, total: 0, percent: null }, score: 100,
      terms: [], checks: [], estimatedAt: '2026-11-23T09:00:00Z', disclaimer: 'An estimate by fixed rules.'
    };

    it('reads the estimate on request, and shows a refusal of the API in its card', async () => {
      api['atsEstimate'] = vi.fn().mockResolvedValueOnce(estimate)
        .mockRejectedValueOnce(new HttpErrorResponse({ status: 409, error: { title: 'No estimate', detail: 'No master resume is on file for this job. Upload one in Settings.' } }));
      await open(demo);
      const card = () => page.querySelector('[data-testid="ats-card"]')!;
      expect(card().textContent).toContain('Nothing is sent anywhere.');

      button('Estimate my resume').click();
      await settle();

      expect(api['atsEstimate']).toHaveBeenCalledWith('job-1');
      expect(card().querySelector('[data-testid="ats-summary"]')!.textContent).toContain('Estimate 100%');

      button('Estimate again').click();
      await settle();

      expect(card().querySelector('[data-testid="estimate-problem"]')!.textContent).toContain('No master resume is on file for this job.');
      expect(card().querySelector('[data-testid="ats-summary"]')).toBeNull();
      expect(page.querySelector('.alert.error')).toBeNull();
    });

    it('opens the comparison of a version, reads it again after a decision, and closes it', async () => {
      const proposed: ResumeVersion = {
        id: 'resume-1', jobId: 'job-1', masterPath: 'C:\\data\\resumes\\master-Resume.docx', outputPath: null, status: 'PROPOSED',
        changes: [{ id: 'c1', section: 'SUMMARY', oldText: 'a', newText: 'b', evidence: ['CandidateFact:C#'], decision: 'PROPOSED' }], approvalId: null, createdAt: '2026-11-23T09:10:00Z'
      };
      const review = { resumeVersionId: 'resume-1', jobId: 'job-1', status: 'PROPOSED', paragraphs: [], changes: [], before: null, after: null, estimateUnavailable: 'Analyze the job to see the estimate before and after.' };
      api['resumes'].mockResolvedValue([proposed]);
      api['resumeReview'] = vi.fn().mockResolvedValue(review);
      api['decideResumeChange'] = vi.fn().mockResolvedValue(proposed);
      await open(demo);

      button('Compare with master').click();
      await settle();

      expect(api['resumeReview']).toHaveBeenCalledWith('resume-1');
      expect(page.querySelector('app-resume-review')!.textContent).toContain('Analyze the job to see the estimate before and after.');
      expect(button('Hide comparison').getAttribute('aria-expanded')).toBe('true');

      await fixture.componentInstance.decide(proposed, proposed.changes[0], 'ACCEPTED');
      expect(api['resumeReview']).toHaveBeenCalledTimes(2);

      button('Hide comparison').click();
      await settle();
      expect(page.querySelector('app-resume-review')).toBeNull();
      expect(button('Compare with master').getAttribute('aria-expanded')).toBe('false');
    });
  });

  describe('fit score', () => {
    // The details are sentences as the API writes them (JobFitScoring), so that the page is tested with what it is given.
    const fit: JobFitBreakdown = {
      rulesVersion: 1, evaluatedWeight: 85,
      warnings: ['You have saved no role of your own. The title was compared with the starting values from the configuration.'],
      components: [
        { key: 'REQUIRED_SKILLS', label: 'Required skills', weight: 45, points: 23, detail: '1 of 2 are covered by your verified skills.', matched: ['C#'], missing: ['Kafka'] },
        { key: 'PREFERRED_SKILLS', label: 'Preferred skills', weight: 10, points: null, detail: 'The analysis lists no preferred skill.', matched: [], missing: [] },
        { key: 'ROLE', label: 'Role', weight: 15, points: 15, detail: 'The title matches "Backend Engineer".', matched: ['Backend Engineer'], missing: [] },
        { key: 'LOCATION', label: 'Location', weight: 10, points: 0, detail: 'The role is somewhere else: Toronto, Canada. That is none of the places you look in.', matched: [], missing: [] },
        { key: 'WORK_MODE', label: 'Work mode', weight: 5, points: null, detail: 'The posting mentions no work mode.', matched: [], missing: [] },
        { key: 'SPONSORSHIP', label: 'Visa sponsorship', weight: 10, points: 5, detail: 'The posting says visa sponsorship is possible or considered.', matched: [], missing: [] },
        { key: 'FRESHNESS', label: 'Freshness', weight: 5, points: 3, detail: 'Posted 20 days ago.', matched: [], missing: [] }
      ]
    };
    const words = (element: Element | null | undefined) => element?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
    const row = (key: string) => page.querySelector<HTMLElement>(`[data-testid="fit-breakdown"] tr[data-part="${key}"]`)!;

    async function openWith(match: Job['match']): Promise<void> {
      api['job'].mockResolvedValue({ ...job, match });
      await open(demo);
    }

    it('shows every part of the score with its points and what they rest on, and how the parts come to the score', async () => {
      await openWith({ ...job.match!, score: 54, matchedSkills: ['C#'], missingSkills: ['Kafka'], fit });

      // 23 + 15 + 0 + 5 + 3 of the 85 points that could be evaluated.
      expect(words(page.querySelector('[data-testid="fit-sum"]'))).toContain('54% is the share of the points that could be evaluated: 46 of 85.');
      expect(page.querySelectorAll('[data-testid="fit-breakdown"] tbody tr').length).toBe(7);
      expect(words(row('REQUIRED_SKILLS').querySelector('.points'))).toBe('23 of 45');
      expect(words(row('REQUIRED_SKILLS'))).toContain('1 of 2 are covered by your verified skills.');
      expect(Array.from(row('REQUIRED_SKILLS').querySelectorAll('.chip.success')).map(words)).toEqual(['C#']);
      expect(Array.from(row('REQUIRED_SKILLS').querySelectorAll('.chip.danger')).map(words)).toEqual(['Kafka']);
      expect(words(row('SPONSORSHIP'))).toContain('The posting says visa sponsorship is possible or considered.');
      // The table is one for assistive technology too: a caption by its heading, and a header cell for every row.
      expect(page.querySelector('[data-testid="fit-breakdown"]')!.getAttribute('aria-labelledby')).toBe('fit-heading');
      expect(row('ROLE').querySelector('th')!.getAttribute('scope')).toBe('row');
    });

    it('lists a part that could not be evaluated as such, and not as one that earned nothing', async () => {
      await openWith({ ...job.match!, score: 54, fit });

      expect(words(row('WORK_MODE').querySelector('.points'))).toBe('not evaluated');
      expect(row('WORK_MODE').classList).toContain('left-out');
      expect(words(row('LOCATION').querySelector('.points'))).toBe('0 of 10');
      expect(row('LOCATION').classList).not.toContain('left-out');
      expect(words(page.querySelector('[data-testid="fit-sum"]'))).toContain('A part that could not be evaluated counts neither for nor against the job.');
    });

    it('shows what the score is said with reservation about, and that rules worked it out from the analysis and not a model', async () => {
      await openWith({ ...job.match!, score: 54, fit });

      expect(Array.from(page.querySelectorAll('[data-testid="fit-warning"] span:last-child')).map(words)).toEqual(fit.warnings);
      expect(page.querySelector('[data-testid="fit-warning"] .material-symbols-rounded')!.getAttribute('aria-hidden')).toBe('true');
      expect(words(page.querySelector('[data-testid="fit-rules"]'))).toContain('Worked out by fixed rules (version 1)');
      expect(words(page.querySelector('[data-testid="fit-rules"]'))).toContain('No AI model gives the score; the skills it compares yours with are the ones the analysis read in the posting');
      expect(page.querySelector('[data-testid="fit-legacy"]')).toBeNull();
    });

    it('says that there is no score when nothing could be evaluated, and shows none in place of 0%', async () => {
      await openWith({ ...job.match!, score: 0, fit: { ...fit, evaluatedWeight: 0, components: fit.components.map(part => ({ ...part, points: null })) } });

      expect(words(page.querySelector('[data-testid="fit-sum"]'))).toContain('Nothing could be evaluated, so there is no score.');
      expect(words(page.querySelector('[data-testid="fit-sum"]'))).not.toContain('is the share of the points');
      // Review 3: the card at the top said "0%", which reads as a job that fits badly.
      const card = page.querySelector('[data-testid="score-card"]')!;
      expect(card.querySelector('b')!.textContent).toBe('\u2014');
      expect(card.querySelector('span')!.textContent).toBe('no score');
      expect(card.textContent).not.toContain('%');
    });

    it('shows a score of 0 as 0% when something was evaluated and earned nothing', async () => {
      await openWith({ ...job.match!, score: 0, fit: { ...fit, evaluatedWeight: 10, components: fit.components.map(part => ({ ...part, points: part.key === 'LOCATION' ? 0 : null })) } });

      expect(words(page.querySelector('[data-testid="score-card"] b'))).toBe('0%');
      expect(words(page.querySelector('[data-testid="score-card"] span'))).toBe('fit');
    });

    it('says of a score from an earlier version that how it was worked out is not recorded, and shows no breakdown for it', async () => {
      await openWith(job.match);

      expect(page.querySelector('[data-testid="fit-breakdown"]')).toBeNull();
      expect(page.querySelector('[data-testid="fit-rules"]')).toBeNull();
      // Review 3: the page said that an AI model gave the score, which it does not know.
      expect(words(page.querySelector('[data-testid="fit-legacy"]'))).toContain('This score comes from an earlier version of the app');
      expect(words(page.querySelector('[data-testid="fit-legacy"]'))).toContain('How it was worked out is not recorded, so it has no breakdown.');
      expect(page.textContent).not.toContain('given by an AI model');
      // The score card still shows it.
      expect(words(page.querySelector('[data-testid="score-card"] b'))).toBe('100%');
    });

    it('works the score out again from the stored analysis when asked, and shows the job as it is then', async () => {
      await openWith({ ...job.match!, score: 54, fit });
      const updated = { ...job, match: { ...job.match!, score: 89, fit: { ...fit, evaluatedWeight: 90 } } };
      api['updateJobScore'].mockImplementation(async () => { api['job'].mockResolvedValue(updated); return { job: updated }; });

      page.querySelector<HTMLButtonElement>('[data-testid="update-score"]')!.click();
      await settle();

      expect(api['updateJobScore']).toHaveBeenCalledWith('job-1');
      expect(api['analyzeJob']).not.toHaveBeenCalled();
      expect(words(page.querySelector('[data-testid="score-card"] b'))).toBe('89%');
      expect(notify.success).toHaveBeenCalledWith('The score was worked out again.');
      // The words beside the button say what it is for and that nothing is sent.
      expect(words(page.querySelector('.update-score'))).toContain('Nothing is sent to an AI provider.');
    });

    it('offers to work out a score from an earlier version again, and not for a job without an analysis', async () => {
      await openWith(job.match);
      expect(page.querySelector<HTMLButtonElement>('[data-testid="update-score"]')!.disabled).toBe(false);

      api['job'].mockResolvedValue({ ...job, analysis: null });
      await fixture.componentInstance.load();
      fixture.detectChanges();

      expect(page.querySelector<HTMLButtonElement>('[data-testid="update-score"]')!.disabled).toBe(true);
    });
  });

  describe('visa sponsorship', () => {
    function evidence(status: SponsorshipStatus, more: Partial<SponsorshipEvidence> = {}): SponsorshipEvidence {
      return {
        status, matchedPhrase: null, source: 'MANUAL', checkedAt: '2026-11-26T09:00:00Z', snippet: null, sourceUrl: null, classifierVersion: 1,
        relocationSnippet: null, conflictingSnippet: null, correction: null, ...more
      };
    }

    function card(): HTMLElement { return page.querySelector<HTMLElement>('[data-testid="sponsorship-card"]')!; }
    function text(testId: string): string | null { return card().querySelector(`[data-testid="${testId}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? null; }

    it('shows the status with the sentence it rests on, where the sentence is from, and that it says nothing about a visa being granted', async () => {
      api['job'].mockResolvedValue({ ...job, sponsorship: evidence('EXPLICITLY_AVAILABLE', {
        snippet: 'Visa sponsorship is available for this role.', sourceUrl: 'https://careers.example.com/jobs/1', relocationSnippet: 'We pay for your relocation.'
      }) });
      await open(demo);

      expect(text('sponsorship-status')).toContain('Sponsorship available');
      expect(text('sponsorship-origin')).toContain('The posting says that visa sponsorship is available. Read from the stored posting text on Nov 26, 2026.');
      expect(text('sponsorship-snippet')).toContain('“Visa sponsorship is available for this role.”');
      expect(card().querySelector('[data-testid="sponsorship-snippet"] a')!.getAttribute('href')).toBe('https://careers.example.com/jobs/1');
      expect(text('sponsorship-relocation')).toBe('About relocation, which is not sponsorship: “We pay for your relocation.”');
      expect(text('sponsorship-caveat')).toContain('A status says what the posting says. It does not say whether you would be granted a visa.');
      expect(text('sponsorship-caveat')).toContain('can be wrong');
      expect(card().querySelector('[data-testid="sponsorship-conflict"]')).toBeNull();
      expect(card().querySelector('[data-testid="clear-sponsorship"]')).toBeNull();
      // The icon repeats the label for the eye only, and is not the mark of something verified.
      const icon = card().querySelector('[data-testid="sponsorship-status"] .material-symbols-rounded')!;
      expect(icon.getAttribute('aria-hidden')).toBe('true');
      expect(icon.textContent).toBe('check');
    });

    it('shows no sentence for a posting that says nothing, and does not present silence as an offer', async () => {
      api['job'].mockResolvedValue({ ...job, sponsorship: evidence('NOT_MENTIONED') });
      await open(demo);

      expect(text('sponsorship-status')).toContain('Sponsorship not mentioned');
      expect(card().querySelector('[data-testid="sponsorship-status"]')!.classList).not.toContain('success');
      expect(card().querySelector('[data-testid="sponsorship-snippet"]')).toBeNull();
    });

    it('shows a job that came without evidence as unclear', async () => {
      await open(demo);

      expect(text('sponsorship-status')).toContain('Sponsorship unclear');
      expect(card().querySelector('[data-testid="sponsorship-origin"]')).toBeNull();
    });

    it('shows both sentences when a posting refuses and offers, and reads it as a refusal', async () => {
      api['job'].mockResolvedValue({ ...job, sponsorship: evidence('EXPLICITLY_NOT_AVAILABLE', {
        snippet: 'We cannot sponsor visas for interns.', conflictingSnippet: 'We sponsor visas for engineers.'
      }) });
      await open(demo);

      expect(text('sponsorship-status')).toContain('No sponsorship');
      expect(text('sponsorship-snippet')).toContain('“We cannot sponsor visas for interns.”');
      expect(text('sponsorship-conflict')).toContain('Another sentence of the posting reads as an offer: “We sponsor visas for engineers.”');
    });

    it('saves the status the user chooses with their note, and says that it stays', async () => {
      api['job'].mockResolvedValue({ ...job, sponsorship: evidence('NOT_MENTIONED') });
      api['setJobSponsorship'].mockResolvedValue(job);
      await open(demo);
      const component = fixture.componentInstance;
      expect(card().querySelector<HTMLButtonElement>('[data-testid="save-sponsorship"]')!.disabled).toBe(true);

      component.sponsorshipChoice = 'EXPLICITLY_AVAILABLE';
      component.sponsorshipNote = '  The recruiter confirmed it by email.  ';
      await component.saveSponsorship();

      expect(api['setJobSponsorship']).toHaveBeenCalledWith('job-1', 'EXPLICITLY_AVAILABLE', 'The recruiter confirmed it by email.');
      // Review 3: the fit score counts the status as it was when the score was worked out, and the page did not say so.
      expect(notify.success).toHaveBeenCalledWith('Your status is saved. It stays when the posting is read again. The fit score was worked out before this change: choose \u201cUpdate score\u201d to have it count.');
      expect(component.sponsorshipChoice).toBeNull();
      expect(component.sponsorshipNote).toBe('');
    });

    it('says nothing about the fit score of a job that has none', async () => {
      const unscored = { ...job, match: null, sponsorship: evidence('NOT_MENTIONED') };
      api['job'].mockResolvedValue(unscored);
      api['setJobSponsorship'].mockResolvedValue(unscored);
      await open(demo);
      const component = fixture.componentInstance;

      component.sponsorshipChoice = 'EXPLICITLY_AVAILABLE';
      await component.saveSponsorship();

      expect(notify.success).toHaveBeenCalledWith('Your status is saved. It stays when the posting is read again.');
    });

    it('does nothing when no status is chosen', async () => {
      await open(demo);

      await fixture.componentInstance.saveSponsorship();

      expect(api['setJobSponsorship']).not.toHaveBeenCalled();
    });

    it('says whose status it is after a correction, keeps what the posting was read as beside it, and can go back to the posting', async () => {
      api['job'].mockResolvedValue({ ...job, sponsorship: evidence('EXPLICITLY_AVAILABLE', {
        snippet: 'We do not provide visa sponsorship.',
        correction: { readFromPosting: 'EXPLICITLY_NOT_AVAILABLE', correctedBy: 'user-1', correctedAt: '2026-11-26T10:00:00Z', note: 'The recruiter confirmed it by email.' }
      }) });
      api['setJobSponsorship'].mockResolvedValue(job);
      await open(demo);

      expect(text('sponsorship-status')).toContain('Sponsorship available');
      expect(text('sponsorship-origin')).toBe('You set this status on Nov 26, 2026: “The recruiter confirmed it by email.”. The posting was read as: no sponsorship.');
      expect(text('sponsorship-snippet')).toContain('“We do not provide visa sponsorship.”');

      card().querySelector<HTMLButtonElement>('[data-testid="clear-sponsorship"]')!.click();
      await settle();

      expect(api['setJobSponsorship']).toHaveBeenCalledWith('job-1', null, null);
      expect(notify.info).toHaveBeenCalledWith('The status is read from the posting again. The fit score was worked out before this change: choose \u201cUpdate score\u201d to have it count.');
    });
  });

  it('says after a new country that the fit score was worked out before it', async () => {
    api['setJobCountry'] = vi.fn().mockResolvedValue(job);
    await open(demo);

    await fixture.componentInstance.setCountry('DE');

    expect(api['setJobCountry']).toHaveBeenCalledWith('job-1', 'DE');
    expect(notify.info).toHaveBeenCalledWith('The country is saved. The fit score was worked out before this change: choose \u201cUpdate score\u201d to have it count.');
  });

  // Phase 2, step 2.6: a job that a search found knows when its posting was published and whether its source still lists it.
  describe('the posting at its source', () => {
    const words = (testId: string) => page.querySelector(`[data-testid="${testId}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
    const found = (more: Partial<Job>): Job => ({ ...job, source: 'Greenhouse', externalId: 'contoso/4001', postedAt: '2026-11-02T09:00:00Z', lastSeenAt: '2026-11-20T09:00:00Z', lastCheckedAt: '2026-11-20T09:00:00Z', ...more });

    it('says when the posting was published and when its source last listed it', async () => {
      api['job'].mockResolvedValue(found({}));
      await open(demo);

      expect(words('listing')).toBe('Posted Nov 2, 2026. Last listed at Greenhouse on Nov 20, 2026.');
      expect(page.querySelector('[data-testid="no-longer-listed"]')).toBeNull();
    });

    it('says when its source last listed the posting even when the source gives no date for it', async () => {
      api['job'].mockResolvedValue(found({ postedAt: undefined }));
      await open(demo);

      expect(words('listing')).toBe('Last listed at Greenhouse on Nov 20, 2026.');
    });

    it('marks a job whose source no longer listed its posting when the source was last read, and keeps the job', async () => {
      api['job'].mockResolvedValue(found({ lastCheckedAt: '2026-11-26T09:00:00Z' }));
      await open(demo);

      expect(words('no-longer-listed')).toContain('When Greenhouse was last read, on Nov 26, 2026, it no longer listed this posting. The role may be filled or the posting withdrawn. The job stays here; the posting is the place to check.');
      // Nothing is taken away: the actions are still there.
      expect(button('Prepare application')).toBeTruthy();
    });

    it('says nothing of a source for a job that was added by hand', async () => {
      await open(demo);

      expect(page.querySelector('[data-testid="listing"]')).toBeNull();
      expect(page.querySelector('[data-testid="no-longer-listed"]')).toBeNull();
    });
  });
});
