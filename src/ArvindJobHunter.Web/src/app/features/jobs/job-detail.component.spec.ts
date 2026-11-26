import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { CountryProfile, Job, JobApplication, JobPipelineResult, ResumeVersion, Settings } from '../../core/models';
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
      analyzeJob: vi.fn(), prepareJob: vi.fn(), recruiterEmail: vi.fn()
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
});
