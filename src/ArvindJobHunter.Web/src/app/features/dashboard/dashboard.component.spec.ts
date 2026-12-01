import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { Dashboard, Job, JobApplication } from '../../core/models';
import { DashboardComponent } from './dashboard.component';

const dashboard: Dashboard = {
  jobs: 3, qualifiedJobs: 1, applications: 1, pendingApprovals: 0, agentRuns: 2, externalActions: 0, verifiedFacts: 4, mode: 'DEMO', llmProvider: 'Demo', factsNeedingReview: 0
};

describe('DashboardComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;

  async function render(current: Dashboard): Promise<HTMLElement> {
    api['dashboard'].mockResolvedValue(current);
    const fixture: ComponentFixture<DashboardComponent> = TestBed.createComponent(DashboardComponent);
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  beforeEach(() => {
    api = {
      dashboard: vi.fn(),
      approvals: vi.fn().mockResolvedValue([]),
      jobs: vi.fn().mockResolvedValue([]),
      dueFollowUps: vi.fn().mockResolvedValue([]),
      settings: vi.fn().mockResolvedValue({ masterResumeExists: true })
    };
    TestBed.configureTestingModule({
      imports: [DashboardComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }]
    });
  });

  it('asks for a review while resume facts are waiting for one, and links to them', async () => {
    const page = await render({ ...dashboard, factsNeedingReview: 3 });

    const prompt = page.querySelector('[data-testid="facts-review-prompt"]')!;
    expect(prompt.textContent).toContain('3 fact(s) read from your resume are waiting for your review');
    expect(prompt.querySelector('a[href="/profile?filter=review"]')).not.toBeNull();
  });

  it('lists the jobs with the highest scores, and none that has no score', async () => {
    const job = (id: string, title: string, match: Job['match']): Job => ({
      id, title, company: 'Contoso', location: 'Berlin', source: 'Manual', url: null, description: 'C#', status: 'ANALYZED',
      createdAt: '2026-11-27T09:00:00Z', updatedAt: '2026-11-27T09:00:00Z', analysis: null, match
    } as Job);
    const match = (score: number, evaluatedWeight?: number): Job['match'] => ({
      score, matchedSkills: [], missingSkills: [], reason: '', matchedAt: '2026-11-27T09:00:00Z',
      ...(evaluatedWeight === undefined ? {} : { fit: { rulesVersion: 1, evaluatedWeight, warnings: [], components: [] } })
    });
    api['jobs'].mockResolvedValue([
      job('a', 'Scored by the rules', match(72, 80)),
      // Nothing of it could be evaluated: its number is 0, which is no score.
      job('b', 'Nothing evaluated', match(0, 0)),
      job('c', 'Scored by an earlier version', match(91)),
      job('d', 'Not analysed', null)
    ]);

    const page = await render(dashboard);

    const items = Array.from(page.querySelectorAll('.item')).filter(item => item.querySelector('.score'));
    expect(items.map(item => [item.querySelector('.title')!.textContent, item.querySelector('.score')!.textContent])).toEqual([['Scored by an earlier version', '91%'], ['Scored by the rules', '72%']]);
  });

  it('shows no review prompt when nothing is waiting', async () => {
    const page = await render(dashboard);

    expect(page.querySelector('.metric')).not.toBeNull();
    expect(page.querySelector('[data-testid="facts-review-prompt"]')).toBeNull();
  });

  it('links a due reminder to the draft the app proposed for it, and offers to draft one for a reminder moved since', async () => {
    const reminder = (id: string, followUpDueAt: string, followUpProposedFor: string | null): JobApplication => ({
      id, jobId: `job-${id}`, status: 'APPLIED', resumeVersionId: null, coverLetterDraftId: null, notes: null,
      createdAt: '2026-11-20T09:00:00Z', updatedAt: '2026-11-20T09:00:00Z', history: [], followUpDueAt, followUpProposedFor
    });
    api['dueFollowUps'].mockResolvedValue([
      reminder('proposed', '2026-11-27T09:00:00+00:00', '2026-11-27T09:00:00+00:00'),
      reminder('moved', '2026-11-28T09:00:00+00:00', '2026-11-27T09:00:00+00:00')
    ]);

    const page = await render(dashboard);

    const items = Array.from(page.querySelectorAll('.item')).filter(item => item.querySelector('app-status-chip'));
    const [proposed, moved] = items;
    expect(proposed.querySelector('a[data-testid="follow-up-proposed"]')!.getAttribute('href')).toBe('/emails');
    expect(proposed.textContent).toContain('Nothing is sent until you approve it.');
    expect(Array.from(proposed.querySelectorAll('button')).some(b => b.textContent!.includes('Draft email'))).toBe(false);
    expect(moved.querySelector('[data-testid="follow-up-proposed"]')).toBeNull();
    expect(Array.from(moved.querySelectorAll('button')).some(b => b.textContent!.includes('Draft email'))).toBe(true);
  });
});
