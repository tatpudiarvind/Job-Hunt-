import { formatDate } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { Job, JobDiscoveryResult, JobFitBreakdown, JobSearchPreferences, JobSourceStatus, Settings, SkillDemandReport, SponsorshipEvidence, SponsorshipMode, SponsorshipStatus } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { JobsComponent } from './jobs.component';

function evidence(status: SponsorshipStatus, snippet: string | null, more: Partial<SponsorshipEvidence> = {}): SponsorshipEvidence {
  return {
    status, matchedPhrase: null, source: 'Fake', checkedAt: '2026-11-26T09:00:00Z', snippet, sourceUrl: null, classifierVersion: 1,
    relocationSnippet: null, conflictingSnippet: null, correction: null, ...more
  };
}

function job(id: string, company: string, sponsorship: SponsorshipEvidence | null, createdAt: string): Job {
  return {
    id, title: 'Backend Engineer', company, location: 'Berlin, Germany', source: 'Fake', url: null, description: 'C#, .NET and Azure.',
    status: 'DISCOVERED', createdAt, updatedAt: createdAt, analysis: null, match: null, sponsorship
  };
}

const offer = job('offer', 'Offers GmbH', evidence('EXPLICITLY_AVAILABLE', 'Visa sponsorship is available.'), '2026-11-26T09:04:00Z');
const hedged = job('hedged', 'Hedges GmbH', evidence('POSSIBLE_OR_CONSIDERED', 'Sponsorship may be available for the right candidate.'), '2026-11-26T09:03:00Z');
const silent = job('silent', 'Silent GmbH', evidence('NOT_MENTIONED', null), '2026-11-26T09:02:00Z');
const refusal = job('refusal', 'Refuses GmbH', evidence('EXPLICITLY_NOT_AVAILABLE', 'We do not provide visa sponsorship.'), '2026-11-26T09:01:00Z');

const settings: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: '', masterResumeExists: false, dataDirectory: 'C:\\data'
};

function preferences(sponsorshipMode: SponsorshipMode): JobSearchPreferences {
  return {
    preferredCountries: [], priorityCountries: [], linkedInProfileUrl: null, resumeLinkedInProfileUrl: null, effectiveLinkedInProfileUrl: null, preferredRoles: [], roleFamilies: [],
    workMode: null, workModes: [], salaryExpectation: null, workAuthorization: null, sponsorshipMode, minimumSkillCoveragePercent: null, minimumFitScore: null,
    includeRemoteWithoutArea: null, locationKeywords: [], knownCountries: [], knownSources: [], disabledSources: [],
    defaults: { roleFamilies: [], countries: [], priorityCountries: [], minimumSkillCoveragePercent: 60, minimumFitScore: 60 },
    effective: {
      roleFamilies: [], rolesAreDefaults: false, countries: [], countriesAreDefaults: false, priorityCountries: [], workModes: [], minimumSkillCoveragePercent: 60, minimumSkillCoverageIsDefault: true, minimumFitScore: 60, minimumFitScoreIsDefault: true,
      includeRemoteWithoutArea: true, locationKeywords: [], countriesMatchedByNameOnly: []
    }
  };
}

function demand(sponsorshipMode: SponsorshipMode, postings: number, minimumSkillCoveragePercent = 60): SkillDemandReport {
  return { postings, postingsMatchingResume: 1, resumeSkills: ['C#'], skills: [{ skill: 'C#', postings, percentOfPostings: 100, onResume: true }], countries: [], sponsorshipMode, minimumSkillCoveragePercent };
}

describe('JobsComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; confirm: ReturnType<typeof vi.fn>; chooseReason: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<JobsComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function open(mode: SponsorshipMode, jobs: Job[] = [offer, hedged, silent, refusal]): Promise<void> {
    api['jobs'].mockResolvedValue(jobs);
    api['jobSearchPreferences'].mockResolvedValue(preferences(mode));
    api['skillDemand'].mockResolvedValue(demand(mode, 3));
    fixture = TestBed.createComponent(JobsComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  }

  function listed(): string[] {
    return Array.from(page.querySelectorAll('article.job')).map(card => card.querySelector('.meta span')!.textContent!.replace('apartment', '').trim());
  }

  function badge(company: string): HTMLElement {
    const card = Array.from(page.querySelectorAll('article.job')).find(c => c.textContent!.includes(company));
    if (!card) throw new Error(`${company} is not listed`);
    return card.querySelector<HTMLElement>('[data-testid="sponsorship-badge"]')!;
  }

  beforeAll(() => vi.stubGlobal('ResizeObserver', class { observe(): void { } unobserve(): void { } disconnect(): void { } }));
  afterAll(() => vi.unstubAllGlobals());

  beforeEach(() => {
    api = {
      settings: vi.fn().mockResolvedValue(settings), jobs: vi.fn(), jobSearchPreferences: vi.fn(), skillDemand: vi.fn(),
      createJob: vi.fn(), discoverJobs: vi.fn(), analyzeJob: vi.fn(), prepareJob: vi.fn(), dismissJob: vi.fn(),
      dismissalReasons: vi.fn().mockResolvedValue([{ code: 'PAY', label: 'Pay' }, { code: 'SPONSORSHIP', label: 'No visa sponsorship' }])
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn().mockResolvedValue(true), chooseReason: vi.fn() };
    TestBed.configureTestingModule({
      imports: [JobsComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  it('asks the API for every job, and shows each with what its posting says about sponsorship', async () => {
    await open('OFF');

    expect(api['jobs']).toHaveBeenCalledWith();
    expect(listed()).toEqual(['Offers GmbH', 'Hedges GmbH', 'Silent GmbH', 'Refuses GmbH']);
    expect(badge('Offers GmbH').textContent).toContain('Sponsorship available');
    expect(badge('Hedges GmbH').textContent).toContain('Sponsorship possible');
    expect(badge('Silent GmbH').textContent).toContain('Sponsorship not mentioned');
    expect(badge('Refuses GmbH').textContent).toContain('No sponsorship');
    expect(badge('Offers GmbH').classList).toContain('success');
    expect(badge('Refuses GmbH').classList).toContain('danger');
    expect(badge('Silent GmbH').classList).not.toContain('success');
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')).toBeNull();
  });

  describe('fit score', () => {
    // The details are sentences as the API writes them (JobFitScoring).
    const fit: JobFitBreakdown = {
      rulesVersion: 1, evaluatedWeight: 80, warnings: [],
      components: [
        { key: 'REQUIRED_SKILLS', label: 'Required skills', weight: 45, points: 23, detail: '1 of 2 are covered by your verified skills.', matched: ['C#'], missing: ['Kafka'] },
        { key: 'ROLE', label: 'Role', weight: 15, points: 15, detail: 'The title matches "Backend Engineer".', matched: ['Backend Engineer'], missing: [] },
        { key: 'LOCATION', label: 'Location', weight: 10, points: 10, detail: 'The role is in Berlin, Germany. Germany has priority among the places you look in.', matched: [], missing: [] },
        { key: 'WORK_MODE', label: 'Work mode', weight: 5, points: null, detail: 'The posting mentions no work mode.', matched: [], missing: [] },
        { key: 'SPONSORSHIP', label: 'Visa sponsorship', weight: 10, points: null, detail: 'The posting does not say whether visa sponsorship is offered.', matched: [], missing: [] }
      ]
    };
    const scored = (more: Partial<Job['match'] & object> = {}): Job => ({
      ...silent, status: 'QUALIFIED',
      match: { score: 60, matchedSkills: ['C#'], missingSkills: ['Kafka'], reason: 'r', matchedAt: '2026-11-26T09:05:00Z', ...more }
    });
    const reasons = () => page.querySelector('[data-testid="fit-reasons"]')?.textContent?.replace(/\s+/g, ' ').trim() ?? null;

    it('says in a line what the title and the place came to, and leaves out the parts that could not be evaluated', async () => {
      await open('OFF', [scored({ fit })]);

      expect(reasons()).toBe('The title matches "Backend Engineer". The role is in Berlin, Germany. Germany has priority among the places you look in.');
      expect(fixture.componentInstance.scoreTip(scored({ fit }))).toBe('Fit score, worked out by fixed rules from 80 of 100 points. The job page shows how.');
    });

    it('gives no reasons for a score of an earlier version, and does not say who gave it', async () => {
      await open('OFF', [scored()]);

      expect(reasons()).toBeNull();
      // Review 3: the tip said that an AI model gave the score, which the app does not know.
      expect(fixture.componentInstance.scoreTip(scored())).toBe('Score from an earlier version of the app. How it was worked out is not recorded; the job page can work it out again by fixed rules.');
      expect(fixture.componentInstance.scoreTip(silent)).toBe('Not analyzed yet');
      expect(page.querySelector('.ring span')!.textContent).toBe('60%');
    });

    it('says that there is no score when nothing could be evaluated, and shows none in place of 0%', async () => {
      const nothing: JobFitBreakdown = { ...fit, evaluatedWeight: 0, components: fit.components.map(part => ({ ...part, points: null })) };
      await open('OFF', [scored({ score: 0, fit: nothing })]);

      expect(reasons()).toBeNull();
      expect(fixture.componentInstance.scoreTip(scored({ score: 0, fit: nothing }))).toBe('Nothing could be evaluated, so there is no score.');
      // Review 3: the ring said "0%", which reads as a job that fits badly.
      const ring = page.querySelector('.ring')!;
      expect(ring.querySelector('span')!.textContent).toBe('\u2014');
      expect(ring.classList).toContain('none');
      expect(ring.classList).not.toContain('low');
    });

    it('shows a score of 0 as 0% when something was evaluated and earned nothing', async () => {
      const elsewhere: JobFitBreakdown = { ...fit, evaluatedWeight: 10, components: fit.components.map(part => ({ ...part, points: part.key === 'LOCATION' ? 0 : null })) };
      await open('OFF', [scored({ score: 0, fit: elsewhere })]);

      const ring = page.querySelector('.ring')!;
      expect(ring.querySelector('span')!.textContent).toBe('0%');
      expect(ring.classList).toContain('low');
      expect(ring.classList).not.toContain('none');
    });

    it('lists a job without a score after the jobs that have one, when the list is sorted by score', async () => {
      const nothing: JobFitBreakdown = { ...fit, evaluatedWeight: 0, components: fit.components.map(part => ({ ...part, points: null })) };
      const named = (company: string, job: Job): Job => ({ ...job, id: company, company });
      await open('OFF', [named('Unscored GmbH', scored({ score: 0, fit: nothing })), named('Low GmbH', scored({ score: 0, fit })), named('High GmbH', scored({ score: 70, fit })), named('New GmbH', silent)]);

      fixture.componentInstance.sort.set('SCORE');
      fixture.detectChanges();

      expect(Array.from(page.querySelectorAll('.list-card.job .ring span')).map(ring => ring.textContent)).toEqual(['70%', '0%', '\u2014', '\u2014']);
      expect(fixture.componentInstance.visible().slice(0, 2).map(job => job.company)).toEqual(['High GmbH', 'Low GmbH']);
    });
  });

  it('does not list the jobs before the sponsorship setting is known, so that they are never filtered by a setting that is not the user\'s', async () => {
    let answer!: (value: JobSearchPreferences) => void;
    api['jobs'].mockResolvedValue([offer, hedged, silent, refusal]);
    api['jobSearchPreferences'].mockReturnValue(new Promise<JobSearchPreferences>(resolve => { answer = resolve; }));
    api['skillDemand'].mockResolvedValue(demand('STRICT', 1));
    fixture = TestBed.createComponent(JobsComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();

    // The jobs have arrived and the setting has not. Listed now, three of them would show under "relaxed" and then go.
    expect(listed()).toEqual([]);
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')).toBeNull();
    expect(page.querySelector('app-loading-skeleton')).not.toBeNull();

    answer(preferences('STRICT'));
    await settle();

    expect(listed()).toEqual(['Offers GmbH']);
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')!.textContent).toContain('3 jobs are not shown');
    expect(page.querySelector('app-loading-skeleton')).toBeNull();
  });

  it('says when the jobs cannot be read, whatever the setting is', async () => {
    api['jobs'].mockRejectedValue(new HttpErrorResponse({ status: 500, error: { detail: 'The jobs could not be read.' } }));
    api['jobSearchPreferences'].mockResolvedValue(preferences('STRICT'));
    api['skillDemand'].mockResolvedValue(demand('STRICT', 0));
    fixture = TestBed.createComponent(JobsComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();

    expect(page.querySelector('.alert.error')!.textContent).toContain('The jobs could not be read.');
    expect(fixture.componentInstance.sponsorshipMode()).toBe('STRICT');
    expect(page.querySelector('app-loading-skeleton')).toBeNull();
  });

  it('hides the icon of a status from assistive technology, which would read its name aloud before the label', async () => {
    await open('OFF');

    for (const company of ['Offers GmbH', 'Hedges GmbH', 'Silent GmbH', 'Refuses GmbH']) {
      const icon = badge(company).querySelector('.material-symbols-rounded')!;
      expect(icon.getAttribute('aria-hidden')).toBe('true');
    }
    // A plain check: the status was read by rules, and nobody verified it.
    expect(badge('Offers GmbH').querySelector('.material-symbols-rounded')!.textContent).toBe('check');
  });

  it('says that a status describes the posting and not the chance of a visa', async () => {
    await open('RELAXED');

    expect(page.querySelector('[data-testid="sponsorship-caveat"]')!.textContent).toBe('A status says what the posting says. It does not say whether you would be granted a visa.');
  });

  it('keeps a refusal out of the first view under the relaxed setting, says so, and shows it on request', async () => {
    await open('RELAXED');

    expect(listed()).toEqual(['Offers GmbH', 'Hedges GmbH', 'Silent GmbH']);
    const hint = page.querySelector<HTMLElement>('[data-testid="sponsorship-hidden"]')!;
    expect(hint.textContent).toContain('1 job is not shown because of your sponsorship setting (Relaxed: Everything except postings that say sponsorship is not available.)');

    page.querySelector<HTMLButtonElement>('[data-testid="show-all-sponsorship"]')!.click();
    await settle();

    expect(listed()).toEqual(['Offers GmbH', 'Hedges GmbH', 'Silent GmbH', 'Refuses GmbH']);
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')).toBeNull();
  });

  it('shows only explicit offers first under the strict setting, and counts the rest', async () => {
    await open('STRICT');

    expect(listed()).toEqual(['Offers GmbH']);
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')!.textContent).toContain('3 jobs are not shown because of your sponsorship setting (Strict: Only postings that say sponsorship is available.)');
  });

  it('can show the jobs of one status, whatever the setting', async () => {
    await open('STRICT');

    fixture.componentInstance.sponsorshipFilter.set('EXPLICITLY_NOT_AVAILABLE');
    await settle();

    expect(listed()).toEqual(['Refuses GmbH']);
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')).toBeNull();
  });

  it('falls back to the relaxed setting when the saved one cannot be read, and still lists the jobs', async () => {
    api['jobs'].mockResolvedValue([offer, refusal]);
    api['jobSearchPreferences'].mockRejectedValue(new Error('unavailable'));
    api['skillDemand'].mockRejectedValue(new Error('unavailable'));
    fixture = TestBed.createComponent(JobsComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();

    expect(fixture.componentInstance.sponsorshipMode()).toBe('RELAXED');
    expect(listed()).toEqual(['Offers GmbH']);
    expect(page.querySelector('[data-testid="sponsorship-hidden"]')!.textContent).toContain('1 job is not shown');
  });

  it('shows a job without evidence as unclear, and a status the user set as theirs', async () => {
    const unread = job('unread', 'Unread GmbH', null, '2026-11-26T09:06:00Z');
    const corrected = job('corrected', 'Corrected GmbH', evidence('EXPLICITLY_AVAILABLE', null, {
      correction: { readFromPosting: 'NOT_MENTIONED', correctedBy: 'user-1', correctedAt: '2026-11-26T09:30:00Z', note: 'Confirmed by the recruiter.' }
    }), '2026-11-26T09:05:00Z');
    await open('RELAXED', [unread, corrected]);

    expect(badge('Unread GmbH').textContent).toContain('Sponsorship unclear');
    expect(badge('Corrected GmbH').textContent).toContain('Sponsorship available');
    expect(badge('Corrected GmbH').textContent).toContain('set by you');
    expect(fixture.componentInstance.sponsorshipTip(corrected)).toBe('You set this status. The posting was read as: sponsorship not mentioned.');
    expect(fixture.componentInstance.sponsorshipTip(offer)).toBe('“Visa sponsorship is available.”');
    expect(fixture.componentInstance.sponsorshipTip(silent)).toBe('The posting says nothing about visas or sponsorship.');
  });

  it('tells the user when a job they just added is kept out of the view by the sponsorship filter', async () => {
    await open('RELAXED', []);
    api['createJob'].mockResolvedValue(refusal);
    fixture.componentInstance.form = { title: 'Backend Engineer', company: 'Refuses GmbH', location: 'Berlin', source: 'Manual', url: '', description: 'We do not provide visa sponsorship.' };

    await fixture.componentInstance.create();

    expect(notify.success).toHaveBeenCalledWith('Job saved. It is not in this view: its posting reads “no sponsorship”, which the sponsorship filter keeps out. Choose “Any sponsorship status” to see it.');
  });

  it('reports a saved job plainly when it is in the view', async () => {
    await open('RELAXED', []);
    api['createJob'].mockResolvedValue(silent);
    fixture.componentInstance.form = { title: 'Backend Engineer', company: 'Silent GmbH', location: 'Berlin', source: 'Manual', url: '', description: 'C# and Azure.' };

    await fixture.componentInstance.create();

    expect(notify.success).toHaveBeenCalledWith('Job saved.');
  });

  it('says after a discovery which sponsorship setting it used, and shows what was left out', async () => {
    await open('STRICT');
    const result: JobDiscoveryResult = {
      jobs: [offer], imported: 1, updated: 0, skipped: 0, sources: ['Greenhouse', 'Lever'], sponsorshipMode: 'STRICT',
      minimumSkillCoveragePercent: 45, belowSkillThreshold: 0, borderline: [], sourceStatuses: [],
      notes: ['3 posting(s) in your target countries were left out because they do not say that visa sponsorship is available. Your sponsorship setting is strict; change it in Settings to see them.']
    };
    api['discoverJobs'].mockResolvedValue(result);

    await fixture.componentInstance.discover();
    await settle();

    // Until Phase 2, step 2.2 the text named a fixed 60%. The minimum is the user's setting now, so the text names the run's own.
    expect(fixture.componentInstance.discoverySummary()).toBe('Found 1 posting(s) in scope with at least 45% of their skills among your verified skills, from Greenhouse, Lever. Sponsorship setting: strict. Imported 1, updated 0, skipped 0.');
    expect(page.querySelector('[data-testid="borderline"]')).toBeNull();
    expect(page.textContent).toContain('3 posting(s) in your target countries were left out because they do not say that visa sponsorship is available.');
    expect(notify.success).toHaveBeenCalledWith('Imported 1 role(s).');
  });

  it('describes the skill panel by the postings in scope, not as sponsored postings', async () => {
    await open('RELAXED');

    expect(page.querySelector('[data-testid="demand-summary"]')!.textContent).toBe('1 of 3 posting(s) in scope name skills of which at least 60% are among your verified skills');
    expect(page.textContent).not.toContain('sponsored posting');
    expect(page.textContent).not.toContain('Discover sponsored jobs');
  });

  it('names the minimum skill match the skill panel counted with, which is the user\'s own', async () => {
    api['jobs'].mockResolvedValue([offer]);
    api['jobSearchPreferences'].mockResolvedValue(preferences('RELAXED'));
    api['skillDemand'].mockResolvedValue(demand('RELAXED', 3, 35));
    fixture = TestBed.createComponent(JobsComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();

    expect(page.querySelector('[data-testid="demand-summary"]')!.textContent).toBe('1 of 3 posting(s) in scope name skills of which at least 35% are among your verified skills');
  });

  describe('postings below the minimum skill match', () => {
    const result: JobDiscoveryResult = {
      jobs: [offer], imported: 1, updated: 0, skipped: 0, sources: ['Greenhouse'], sponsorshipMode: 'RELAXED', minimumSkillCoveragePercent: 60, belowSkillThreshold: 14, notes: [], sourceStatuses: [],
      borderline: [
        { title: 'Platform Engineer', company: 'Close GmbH', location: 'Berlin, Germany', source: 'Greenhouse', url: 'https://boards.example.com/close/1', skillCoveragePercent: 50 },
        { title: 'Engineer', company: 'Vague GmbH', location: '', source: 'Lever', url: 'https://jobs.example.com/vague/2', skillCoveragePercent: null }
      ]
    };
    const items = () => Array.from(page.querySelectorAll<HTMLElement>('[data-testid="borderline"] li'));

    beforeEach(async () => {
      await open('RELAXED');
      api['discoverJobs'].mockResolvedValue(result);
      await fixture.componentInstance.discover();
      await settle();
    });

    it('are shown with their share, counted in full, and said not to be stored', async () => {
      const card = page.querySelector<HTMLElement>('[data-testid="borderline"]')!;

      expect(card.textContent).toContain('14 posting(s) in scope were below 60%; the 2 closest are listed.');
      expect(card.textContent).toContain('They were not imported and are not stored.');
      expect(items().map(item => item.querySelector('b')!.textContent)).toEqual(['Platform Engineer', 'Engineer']);
      // A share that could not be worked out is not shown as a number.
      expect(items().map(item => item.querySelector('[data-testid="borderline-share"]')!.textContent)).toEqual(['50% of its skills', 'Share not measurable']);
      expect(items()[0].textContent).toContain('Close GmbH · Berlin, Germany · Greenhouse');
      expect(items()[1].textContent).toContain('Vague GmbH · Lever');
    });

    it('link to the posting in a new tab without handing it this page', async () => {
      const link = items()[0].querySelector<HTMLAnchorElement>('a')!;

      expect(link.getAttribute('href')).toBe('https://boards.example.com/close/1');
      expect(link.target).toBe('_blank');
      expect(link.rel).toContain('noopener');
      expect(link.rel).toContain('noreferrer');
    });

    it('can be put into the New job form, where nothing is saved until the user saves it', async () => {
      api['previewJobImport'] = vi.fn().mockResolvedValue({ url: 'https://boards.example.com/close/1', title: 'Platform Engineer', company: 'Close GmbH', location: 'Berlin, Germany', description: 'Kubernetes and Terraform.', source: 'Greenhouse', warnings: [] });

      items()[0].querySelector<HTMLButtonElement>('[data-testid="borderline-prefill"]')!.click();
      await settle();

      expect(api['previewJobImport']).toHaveBeenCalledWith('https://boards.example.com/close/1');
      expect(fixture.componentInstance.formOpen()).toBe(true);
      expect(fixture.componentInstance.form.title).toBe('Platform Engineer');
      expect(api['createJob']).not.toHaveBeenCalled();
      expect(notify.info).toHaveBeenCalledWith('Prefilled from the page. Review and save.');
    });

    it('are replaced by what the next discovery finds', async () => {
      api['discoverJobs'].mockResolvedValue({ ...result, belowSkillThreshold: 0, borderline: [] });

      await fixture.componentInstance.discover();
      await settle();

      expect(page.querySelector('[data-testid="borderline"]')).toBeNull();
    });
  });

  // Phase 2, step 2.6: a posting is one job, and a job whose source no longer lists its posting is marked, not hidden.
  describe('the posting at its source', () => {
    const listedAt = (lastSeenAt: string | null, lastCheckedAt: string | null): Job => ({ ...offer, id: `job-${lastSeenAt}-${lastCheckedAt}`, source: 'Greenhouse', lastSeenAt, lastCheckedAt });

    it('marks a job whose source no longer listed its posting when the source was last read, and still lists it', async () => {
      await open('OFF', [listedAt('2026-11-20T09:00:00Z', '2026-11-26T09:00:00Z'), { ...listedAt('2026-11-26T09:00:00Z', '2026-11-26T09:00:00Z'), company: 'Listed GmbH' }, { ...silent, company: 'By hand GmbH' }]);

      const marks = Array.from(page.querySelectorAll('article.job')).map(card => [card.querySelector('.meta span')!.textContent!.replace('apartment', '').trim(), !!card.querySelector('[data-testid="no-longer-listed"]')]);
      expect(marks).toEqual([['Offers GmbH', true], ['Listed GmbH', false], ['By hand GmbH', false]]);
      expect(page.querySelector('[data-testid="no-longer-listed"]')!.textContent).toContain('No longer listed');
    });

    it('leads to the job that a posting is already, when it is added again', async () => {
      await open('RELAXED', []);
      api['createJob'].mockRejectedValue(new HttpErrorResponse({
        status: 409, statusText: 'Conflict',
        error: { title: 'This posting is one of your jobs already', detail: 'You already have this posting as a job: Backend Engineer at Contoso GmbH.', existingJobId: 'job-7' }
      }));
      fixture.componentInstance.form = { title: 'Backend Engineer', company: 'Contoso GmbH', location: 'Berlin', source: 'Manual', url: 'https://careers.example.com/jobs/1?utm_source=x', description: 'C# and Azure.' };

      await fixture.componentInstance.create();
      await settle();

      expect(fixture.componentInstance.error()).toBe('You already have this posting as a job: Backend Engineer at Contoso GmbH.');
      expect(page.querySelector('[data-testid="open-existing"]')!.getAttribute('href')).toBe('/jobs/job-7');
      // The next error is about something else, and does not lead to that job.
      api['createJob'].mockRejectedValue(new HttpErrorResponse({ status: 400, statusText: 'Bad Request', error: { errors: { url: ['The address of a posting is a whole web address.'] } } }));
      await fixture.componentInstance.create();
      await settle();
      expect(fixture.componentInstance.error()).toBe('The address of a posting is a whole web address.');
      expect(page.querySelector('[data-testid="open-existing"]')).toBeNull();
    });
  });

  // Phase 2, step 2.5: a result is only as complete as the sources it rests on, so the page says how each answered.
  describe('the sources of a discovery', () => {
    const status = (source: string, more: Partial<JobSourceStatus>): JobSourceStatus => ({
      source, status: 'OK', asked: 1, answered: 1, postingsRead: 0, postingsKept: 0, problems: [], problemCount: 0, elapsedMilliseconds: 12, readAt: '2026-11-27T09:00:00Z', fromMemory: false, ...more
    });
    const result: JobDiscoveryResult = {
      jobs: [offer], imported: 1, updated: 0, skipped: 0, sources: ['Greenhouse', 'Lever'], sponsorshipMode: 'RELAXED', minimumSkillCoveragePercent: 60, belowSkillThreshold: 0, borderline: [], notes: [],
      sourceStatuses: [
        status('Greenhouse', { asked: 26, answered: 26, postingsRead: 1412, postingsKept: 37 }),
        status('Lever', { status: 'PARTIAL', asked: 6, answered: 4, postingsRead: 80, postingsKept: 5, problems: ['Account contoso was not found (404)', 'Account fabrikam did not answer within 30 seconds'], problemCount: 12 }),
        status('Arbeitnow', { status: 'FAILED', asked: 5, answered: 0, problems: ['Page 1 answered 503'], problemCount: 1 }),
        status('Remotive', { status: 'DISABLED', asked: 0, answered: 0, readAt: null }),
        status('Workable', { status: 'DISABLED', asked: 0, answered: 0, problems: ['Nothing to ask: no board is configured'], problemCount: 1 })
      ]
    };
    const rows = () => Array.from(page.querySelectorAll<HTMLElement>('[data-testid="source"]'));
    const part = (row: HTMLElement, id: string) => row.querySelector(`[data-testid="${id}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
    const problems = (row: HTMLElement) => Array.from(row.querySelectorAll('[data-testid="source-problems"] li')).map(item => item.textContent);

    async function discover(answer: JobDiscoveryResult): Promise<void> {
      await open('RELAXED');
      api['discoverJobs'].mockResolvedValue(answer);
      await fixture.componentInstance.discover();
      await settle();
    }

    it('are listed with how each answered, what it gave and what went wrong', async () => {
      await discover(result);

      expect(rows().map(row => row.querySelector('b')!.textContent)).toEqual(['Greenhouse', 'Lever', 'Arbeitnow', 'Remotive', 'Workable']);
      expect(rows().map(row => part(row, 'source-status'))).toEqual(['Read', 'Read in part', 'Not read', 'Switched off', 'Not asked']);
      expect(rows().map(row => row.querySelector('[data-testid="source-status"]')!.className.replace('chip', '').trim())).toEqual(['success', 'warn', 'danger', '', '']);
      expect(rows().map(row => part(row, 'source-numbers'))).toEqual([
        '26 of 26 request(s) answered. 1412 posting(s) listed, 37 kept.',
        '4 of 6 request(s) answered. 80 posting(s) listed, 5 kept.',
        // A source that could not be read listed nothing, and no number of postings is shown for it.
        '0 of 5 request(s) answered.',
        'Switched off in Settings, so it was not asked.',
        'It was not asked.'
      ]);
      // The problems the API names, and how many more there were.
      expect(problems(rows()[1])).toEqual(['Account contoso was not found (404)', 'Account fabrikam did not answer within 30 seconds', 'and 10 more']);
      expect(problems(rows()[2])).toEqual(['Page 1 answered 503']);
      expect(problems(rows()[4])).toEqual(['Nothing to ask: no board is configured']);
      expect(rows()[0].querySelector('[data-testid="source-problems"]')).toBeNull();
      // What "kept" means is said, so that the two numbers are not taken for postings found and postings imported.
      expect(page.querySelector('[data-testid="sources"]')!.textContent).toContain('those are kept whose title is close to one of your roles or that name one of your verified skills');
    });

    it('say when a source was not asked again, and from when its answer is', async () => {
      const readAt = '2026-11-27T09:00:00Z';
      await discover({ ...result, sourceStatuses: [status('Greenhouse', { asked: 26, answered: 26, postingsRead: 1412, postingsKept: 37, readAt, fromMemory: true }), status('Lever', { readAt })] });

      // The time as the page writes it, in the time zone of the machine. Its blank may be a narrow one; the page's text is compared with plain blanks.
      const time = formatDate(readAt, 'shortTime', 'en-US').replace(/\s+/g, ' ');
      expect(part(rows()[0], 'source-numbers')).toBe(`26 of 26 request(s) answered. 1412 posting(s) listed, 37 kept. Not asked again: this is its answer from ${time}.`);
      expect(part(rows()[1], 'source-numbers')).toBe('1 of 1 request(s) answered. 0 posting(s) listed, 0 kept.');
    });

    it('can be asked again, which asks every source anew', async () => {
      await discover(result);
      // The button of the page header asks as before: a source that answered the same search a moment ago is not asked again.
      expect(api['discoverJobs']).toHaveBeenLastCalledWith(20);

      page.querySelector<HTMLButtonElement>('[data-testid="ask-again"]')!.click();
      await settle();

      expect(api['discoverJobs']).toHaveBeenCalledTimes(2);
      expect(api['discoverJobs']).toHaveBeenLastCalledWith(20, true);
    });

    it('are not shown before a discovery, and a run that read no source says so instead of a count of postings', async () => {
      await open('RELAXED');
      expect(page.querySelector('[data-testid="sources"]')).toBeNull();

      api['discoverJobs'].mockResolvedValue({ ...result, jobs: [], imported: 0, sources: [], sourceStatuses: [status('Arbeitnow', { status: 'FAILED', asked: 5, answered: 0, problems: ['Page 1 answered 503'], problemCount: 1 })] });
      await fixture.componentInstance.discover();
      await settle();

      // Review 4: the page said "Found 0 posting(s) in scope…" and "Discovery finished." when no source could be read.
      expect(fixture.componentInstance.discoverySummary()).toBe('');
      expect(page.textContent).not.toContain('Found 0 posting(s)');
      expect(notify.error).toHaveBeenCalledWith('No source could be read, so this search found nothing. The notes say why.');
      expect(notify.success).not.toHaveBeenCalled();
      expect(rows().length).toBe(1);
    });

    it('say in the summary that postings may be missing when a source was read in part or not at all', async () => {
      await open('RELAXED');
      const partly = [status('Greenhouse', {}), status('Lever', { status: 'PARTIAL', asked: 6, answered: 4 })];
      const notAtAll = [status('Greenhouse', {}), status('Arbeitnow', { status: 'FAILED', asked: 5, answered: 0 })];

      for (const sourceStatuses of [result.sourceStatuses, partly, notAtAll]) {
        notify.info.mockClear();
        api['discoverJobs'].mockResolvedValue({ ...result, sourceStatuses });
        await fixture.componentInstance.discover();
        await settle();

        expect(fixture.componentInstance.discoverySummary()).toBe('Found 1 posting(s) in scope with at least 60% of their skills among your verified skills, from Greenhouse, Lever. Sponsorship setting: relaxed. Imported 1, updated 0, skipped 0. Not every source was read in full, so postings may be missing: see "Sources of this search".');
        expect(notify.info).toHaveBeenCalledWith('Imported 1 role(s). Not every source was read in full.');
      }
      expect(notify.success).not.toHaveBeenCalled();
    });

    it('say that nothing was asked when every source was switched off', async () => {
      await discover({ ...result, jobs: [], imported: 0, sources: [], sourceStatuses: [status('Greenhouse', { status: 'DISABLED', asked: 0, answered: 0 })] });

      expect(fixture.componentInstance.discoverySummary()).toBe('');
      expect(notify.info).toHaveBeenCalledWith('No source was asked, so this search found nothing. The notes say why.');
      expect(notify.success).not.toHaveBeenCalled();
    });

    it('call a run complete only when every source it asked was read in full', async () => {
      await discover({ ...result, sourceStatuses: [status('Greenhouse', {}), status('Lever', { status: 'DISABLED', asked: 0, answered: 0 })] });

      expect(fixture.componentInstance.discoverySummary()).toBe('Found 1 posting(s) in scope with at least 60% of their skills among your verified skills, from Greenhouse, Lever. Sponsorship setting: relaxed. Imported 1, updated 0, skipped 0.');
      expect(notify.success).toHaveBeenCalledWith('Imported 1 role(s).');
    });
  });

  describe('dismissing a job', () => {
    function dismissButton(company: string): HTMLButtonElement {
      const card = Array.from(page.querySelectorAll('article.job')).find(c => c.textContent!.includes(company))!;
      return card.querySelector<HTMLButtonElement>('button[aria-label="Dismiss"]')!;
    }

    it('asks for a reason from the API\'s list, which the user may leave out, and sends only what they chose', async () => {
      await open('OFF');
      api['dismissJob'].mockResolvedValue({ ...offer, status: 'DISMISSED' });
      notify.chooseReason.mockResolvedValueOnce({ code: 'PAY', note: 'Below my range.' }).mockResolvedValueOnce({ code: null, note: null });

      dismissButton('Offers GmbH').click();
      await settle();
      dismissButton('Hedges GmbH').click();
      await settle();

      expect(notify.chooseReason).toHaveBeenCalledWith({
        title: 'Dismiss job?', icon: 'visibility_off', confirmLabel: 'Dismiss', message: 'Backend Engineer at Offers GmbH will be hidden from the active list.',
        choices: [{ code: 'PAY', label: 'Pay' }, { code: 'SPONSORSHIP', label: 'No visa sponsorship' }]
      });
      expect(api['dismissJob'].mock.calls).toEqual([['offer', { code: 'PAY', note: 'Below my range.' }], ['hedged', { code: null, note: null }]]);
      expect(api['dismissalReasons']).toHaveBeenCalledTimes(1);
    });

    it('dismisses nothing when the user cancels, and asks without a list when the list cannot be read', async () => {
      await open('OFF');
      api['dismissalReasons'].mockRejectedValue(new Error('offline'));
      notify.chooseReason.mockResolvedValue(null);

      dismissButton('Offers GmbH').click();
      await settle();

      expect(notify.chooseReason).toHaveBeenCalledWith(expect.objectContaining({ choices: [] }));
      expect(api['dismissJob']).not.toHaveBeenCalled();
    });

    it('shows on a dismissed job the reason the user gave, in the words of the list', async () => {
      const dismissed: Job = { ...offer, status: 'DISMISSED', dismissal: { code: 'PAY', note: 'Below my range.', at: '2026-11-27T09:00:00Z' } };
      await open('OFF', [dismissed, silent]);
      fixture.componentInstance.filter.set('DISMISSED');
      await settle();

      expect(page.querySelector('[data-testid="dismissal-reason"]')!.textContent!.trim()).toBe('Dismissed: Pay · Below my range.');
      expect(api['dismissalReasons']).toHaveBeenCalledTimes(1);
    });
  });
});
