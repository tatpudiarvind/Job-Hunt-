import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { Dashboard } from '../../core/models';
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

  it('shows no review prompt when nothing is waiting', async () => {
    const page = await render(dashboard);

    expect(page.querySelector('.metric')).not.toBeNull();
    expect(page.querySelector('[data-testid="facts-review-prompt"]')).toBeNull();
  });
});
