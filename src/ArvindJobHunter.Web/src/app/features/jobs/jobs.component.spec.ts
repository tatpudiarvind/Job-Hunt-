import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { Job, JobDiscoveryResult, JobFitBreakdown, JobSearchPreferences, Settings, SkillDemandReport, SponsorshipEvidence, SponsorshipMode, SponsorshipStatus } from '../../core/models';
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
    includeRemoteWithoutArea: null, locationKeywords: [], knownCountries: [],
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
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; confirm: ReturnType<typeof vi.fn> };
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
      createJob: vi.fn(), discoverJobs: vi.fn(), analyzeJob: vi.fn(), prepareJob: vi.fn(), dismissJob: vi.fn()
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn().mockResolvedValue(true) };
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
    const fit: JobFitBreakdown = {
      rulesVersion: 1, evaluatedWeight: 80, warnings: [],
      components: [
        { key: 'REQUIRED_SKILLS', label: 'Required skills', weight: 45, points: 23, detail: '1 of 2 are covered by your verified skills.', matched: ['C#'], missing: ['Kafka'] },
        { key: 'ROLE', label: 'Role', weight: 15, points: 15, detail: 'The title matches "Backend Engineer".', matched: ['Backend Engineer'], missing: [] },
        { key: 'LOCATION', label: 'Location', weight: 10, points: 10, detail: 'Berlin is in Germany. Germany is one of your priority countries.', matched: [], missing: [] },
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

      expect(reasons()).toBe('The title matches "Backend Engineer". Berlin is in Germany. Germany is one of your priority countries.');
      expect(fixture.componentInstance.scoreTip(scored({ fit }))).toBe('Fit score, worked out by fixed rules from 80 of 100 points. The job page shows how.');
    });

    it('gives no reasons for a score of an earlier version, and says that a model gave it', async () => {
      await open('OFF', [scored()]);

      expect(reasons()).toBeNull();
      expect(fixture.componentInstance.scoreTip(scored())).toContain('given by an AI model in an earlier version');
      expect(fixture.componentInstance.scoreTip(silent)).toBe('Not analyzed yet');
    });

    it('says that there is no score when nothing could be evaluated', async () => {
      const nothing: JobFitBreakdown = { ...fit, evaluatedWeight: 0, components: fit.components.map(part => ({ ...part, points: null })) };
      await open('OFF', [scored({ score: 0, fit: nothing })]);

      expect(reasons()).toBeNull();
      expect(fixture.componentInstance.scoreTip(scored({ score: 0, fit: nothing }))).toBe('Nothing could be evaluated, so there is no score.');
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
      minimumSkillCoveragePercent: 45, belowSkillThreshold: 0, borderline: [],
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
      jobs: [offer], imported: 1, updated: 0, skipped: 0, sources: ['Greenhouse'], sponsorshipMode: 'RELAXED', minimumSkillCoveragePercent: 60, belowSkillThreshold: 14, notes: [],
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
});
