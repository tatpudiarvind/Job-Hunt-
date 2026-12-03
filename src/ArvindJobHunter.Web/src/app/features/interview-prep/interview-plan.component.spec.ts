import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { CandidateFact, InterviewPlan, Settings } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { InterviewPlanComponent } from './interview-plan.component';

const offline: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: '', masterResumeExists: false, dataDirectory: 'data'
};
const gateway: Settings = { ...offline, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmModel: 'llama3.1:8b', llmConfigured: true };

const plan: InterviewPlan = {
  jobId: 'j1', rulesVersion: 1, builtAt: '2026-11-30T09:00:00Z', updatedAt: '2026-11-30T09:00:00Z', wordedBy: 'Gateway', wordedByModel: 'llama3.1:8b',
  buildNotes: ['Gateway (llama3.1:8b) was sent 2 question(s) and the 2 verified fact(s) they rest on, and worded the outline of 1.'],
  interviews: [],
  questions: [
    {
      id: 'q-csharp', kind: 'SKILL', text: 'The posting asks for C#. Where have you used it, and what did you do with it?', restsOn: 'C#', userNotes: null,
      noLongerInPosting: false, isGap: false,
      outline: [{ text: 'I built payment services in C#.', factIds: ['f-exp', 'f-csharp'], source: 'AI' }]
    },
    {
      id: 'q-level', kind: 'SENIORITY', text: 'The posting is for a Senior role. What in your experience shows that you work at this level?', restsOn: 'Senior',
      userNotes: 'Lead the payments rewrite story.', noLongerInPosting: false, isGap: false,
      outline: [{ text: 'Backend Engineer at Contoso: Built payment services', factIds: ['f-exp'], source: 'RULES' }]
    },
    { id: 'q-k8s', kind: 'SKILL', text: 'The posting asks for Kubernetes. Where have you used it, and what did you do with it?', restsOn: 'Kubernetes', userNotes: 'Read up.', noLongerInPosting: true, isGap: true, outline: [] }
  ]
};

const facts = [
  { id: 'f-exp', factType: 'EXPERIENCE', name: 'Backend Engineer at Contoso' }, { id: 'f-csharp', factType: 'SKILL', name: 'C#' }
] as CandidateFact[];

describe('InterviewPlanComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: Record<string, ReturnType<typeof vi.fn>>;
  let fixture: ComponentFixture<InterviewPlanComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function button(text: string): HTMLButtonElement { return Array.from(page().querySelectorAll('button')).find(b => b.textContent!.includes(text))!; }
  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function render(stored: InterviewPlan | null, settings: Settings = offline): Promise<void> {
    api['interviewPlan'].mockImplementation(() => stored ? Promise.resolve(stored) : Promise.reject(new HttpErrorResponse({ status: 404 })));
    api['settings'].mockResolvedValue(settings);
    fixture = TestBed.createComponent(InterviewPlanComponent);
    fixture.componentRef.setInput('jobId', 'j1');
    fixture.detectChanges();
    await settle();
  }

  beforeEach(() => {
    api = {
      interviewPlan: vi.fn(), settings: vi.fn(), facts: vi.fn().mockResolvedValue(facts),
      buildInterviewPlan: vi.fn().mockResolvedValue(plan), saveInterviewNotes: vi.fn().mockResolvedValue(plan),
      addInterview: vi.fn(), updateInterview: vi.fn(), deleteInterview: vi.fn()
    };
    notify = { success: vi.fn(), info: vi.fn(), confirm: vi.fn() };
    TestBed.configureTestingModule({
      imports: [InterviewPlanComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  it('offers to build the questions of a job that has none, and sends nothing to an AI provider without one', async () => {
    await render(null);

    expect(page().textContent).toContain('No questions built for this job yet.');
    expect(page().querySelector('[data-testid="word-with-ai"]')).toBeNull();
    button('Build questions').click();
    await settle();

    expect(api['buildInterviewPlan']).toHaveBeenCalledWith('j1', false);
    expect(page().querySelectorAll('.question').length).toBe(3);
  });

  it('shows each outline with the verified facts it is made of, a gap without any suggestion, and a question kept for its notes', async () => {
    await render(plan);

    const csharp = page().querySelector('[data-question="q-csharp"]')!;
    expect(csharp.querySelector('.outline')!.textContent).toContain('I built payment services in C#.');
    expect(csharp.querySelector('.cites')!.textContent).toBe('Worded by the AI provider from: Backend Engineer at Contoso, C#');
    expect(page().querySelector('[data-question="q-level"] .cites')!.textContent).toBe('Your verified fact');
    const gap = page().querySelector('[data-question="q-k8s"]')!;
    expect(gap.querySelector('.outline')).toBeNull();
    expect(gap.querySelector('[data-testid="gap"] a')!.getAttribute('href')).toBe('/profile');
    expect(gap.textContent).toContain('No longer in the posting');
    expect(page().querySelector('.meta')!.textContent).toContain('2 question(s) · 0 gap(s) · outlines worded by Gateway (llama3.1:8b)');
    expect(page().querySelector('[data-testid="build-note"]')!.textContent).toContain('worded the outline of 1');
  });

  it('asks the AI provider to word the outlines only when the user ticks the box', async () => {
    await render(plan, gateway);

    button('Build again').click();
    await settle();
    expect(api['buildInterviewPlan']).toHaveBeenLastCalledWith('j1', false);

    page().querySelector<HTMLInputElement>('[data-testid="word-with-ai"]')!.click();
    await settle();
    button('Build again').click();
    await settle();
    expect(api['buildInterviewPlan']).toHaveBeenLastCalledWith('j1', true);
  });

  it('saves the notes of a question once they are changed', async () => {
    await render(plan);
    expect(button('Save notes')).toBeUndefined();

    const notes = page().querySelector<HTMLTextAreaElement>('#notes-q-csharp')!;
    notes.value = '  The payments rewrite.  ';
    notes.dispatchEvent(new Event('input'));
    await settle();
    button('Save notes').click();
    await settle();

    expect(api['saveInterviewNotes']).toHaveBeenCalledWith('j1', 'q-csharp', 'The payments rewrite.');
  });

  it('notes an interview with its time, and deletes one only once the user confirms', async () => {
    const interview = { id: 'i1', kind: 'TECHNICAL', at: '2026-12-03T09:00:00Z', notes: 'With the platform team', createdAt: '2026-11-30T09:00:00Z' } as const;
    api['addInterview'].mockResolvedValue({ ...plan, interviews: [interview] });
    api['deleteInterview'].mockResolvedValue(plan);
    await render(plan);

    button('Note an interview').click();
    await settle();
    const at = page().querySelector<HTMLInputElement>('#i-at')!;
    at.value = '2026-12-03T10:00';
    at.dispatchEvent(new Event('input'));
    await settle();
    page().querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(api['addInterview']).toHaveBeenCalledWith('j1', { kind: 'TECHNICAL', at: new Date('2026-12-03T10:00').toISOString(), notes: null });
    expect(page().querySelector('[data-interview="i1"]')!.textContent).toContain('With the platform team');

    notify['confirm'].mockResolvedValue(false);
    button('Delete').click();
    await settle();
    expect(api['deleteInterview']).not.toHaveBeenCalled();
  });

  it('shows nothing of a build that ends once another job is shown', async () => {
    let finish!: (built: InterviewPlan) => void;
    api['buildInterviewPlan'].mockReturnValue(new Promise<InterviewPlan>(resolve => finish = resolve));
    await render(null);
    button('Build questions').click();
    await settle();

    // The page now shows another job, which has no questions yet; then the build of the first ends.
    fixture.componentRef.setInput('jobId', 'j2');
    await settle();
    finish(plan);
    await settle();

    expect(api['buildInterviewPlan']).toHaveBeenCalledWith('j1', false);
    expect(page().querySelectorAll('.question').length).toBe(0);
    expect(page().textContent).toContain('No questions built for this job yet.');
    expect(notify['success']).not.toHaveBeenCalled();
  });
});
