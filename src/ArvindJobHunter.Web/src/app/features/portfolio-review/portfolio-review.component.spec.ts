import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { PortfolioReview } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { PortfolioReviewComponent } from './portfolio-review.component';

const review: PortfolioReview = {
  id: 'review-1', createdAt: '2026-11-29T09:00:00Z', username: 'asha-verma', rulesVersion: 1,
  notes: ['Owning a repository does not show that you wrote all of it.'],
  pinOrder: ['asha-verma/job-hunter'],
  repositories: [{
    fullName: 'asha-verma/job-hunter', url: 'https://github.com/asha-verma/job-hunter', defaultBranch: 'main', description: '<b>Job</b> hunting assistant', homepage: null, topics: [],
    isFork: false, isArchived: false, pushedAt: '2026-11-27T09:00:00Z', languages: [{ language: 'C#', percent: 90 }], score: 50,
    checks: [{ key: 'tests', label: 'Tests', passed: true, evidence: 'tests/ApiTests.cs' }, { key: 'licence', label: 'A licence', passed: false, evidence: null }],
    gaps: ['No licence: without one, others may not reuse the code.']
  }],
  skills: [
    { id: 's1', name: '.NET', status: 'PROPOSED', factId: null, evidence: [{ repository: 'asha-verma/job-hunter', url: 'https://github.com/asha-verma/job-hunter', what: '.NET project file: src/Api/Api.csproj', path: 'src/Api/Api.csproj' }] },
    { id: 's2', name: 'C#', status: 'VERIFIED', factId: 'fact-1', evidence: [{ repository: 'asha-verma/job-hunter', url: 'https://github.com/asha-verma/job-hunter', what: 'C#: 90% of the code, as GitHub counts it', path: null }] },
    { id: 's3', name: 'Python', status: 'ON_PROFILE', factId: 'fact-2', evidence: [{ repository: 'asha-verma/job-hunter', url: 'https://github.com/asha-verma/job-hunter', what: 'Python: 10% of the code', path: null }] }
  ]
};

describe('PortfolioReviewComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; confirm: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<PortfolioReviewComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function render(reviews: PortfolioReview[] = []): Promise<void> {
    api['portfolioReviews'].mockResolvedValue(reviews.map(r => ({ id: r.id, createdAt: r.createdAt, username: r.username, repositories: r.repositories.length, skillsProposed: 1 })));
    api['portfolioReview'].mockImplementation((id: string) => Promise.resolve(reviews.find(r => r.id === id)));
    fixture = TestBed.createComponent(PortfolioReviewComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  }

  beforeEach(() => {
    api = {
      portfolioReviews: vi.fn(), portfolioReview: vi.fn(), reviewPortfolio: vi.fn().mockResolvedValue(review), deletePortfolioReview: vi.fn(),
      addPortfolioSkill: vi.fn().mockResolvedValue({ review: { ...review, skills: [{ ...review.skills[0], status: 'ADDED', factId: 'fact-9' }, ...review.skills.slice(1)] }, fact: { name: '.NET' } })
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn() };
    TestBed.configureTestingModule({
      imports: [PortfolioReviewComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  it('says what is read from GitHub, asks for nothing until told, and sends the account and the repositories named', async () => {
    await render();

    expect(page.querySelector('[data-testid="github-notice"]')!.textContent).toContain('without signing in, and nothing is changed on GitHub');
    expect(page.querySelector<HTMLButtonElement>('[data-testid="review"]')!.disabled).toBe(true);
    expect(api['reviewPortfolio']).not.toHaveBeenCalled();

    const user = page.querySelector<HTMLInputElement>('#gh-user')!;
    user.value = ' asha-verma ';
    user.dispatchEvent(new Event('input'));
    const repos = page.querySelector<HTMLTextAreaElement>('#gh-repos')!;
    repos.value = 'asha-verma/job-hunter\n\n https://github.com/asha-verma/infra ';
    repos.dispatchEvent(new Event('input'));
    await settle();
    page.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(api['reviewPortfolio']).toHaveBeenCalledWith({ username: 'asha-verma', repositories: ['asha-verma/job-hunter', 'https://github.com/asha-verma/infra'] });
    expect(page.querySelector('[data-testid="pin-order"]')!.textContent).toContain('asha-verma/job-hunter');
  });

  it('shows each skill with the file that shows it, adds one only when asked, and never offers to add a fact twice', async () => {
    await render([review]);

    const proposed = page.querySelector('[data-testid="skill-s1"]')!;
    const link = proposed.querySelector<HTMLAnchorElement>('a[target="_blank"]')!;
    expect(link.href).toBe('https://github.com/asha-verma/job-hunter/blob/main/src/Api/Api.csproj');
    expect(link.rel).toBe('noopener noreferrer');
    expect(page.querySelector('[data-testid="skill-s2"]')!.textContent).toContain('verified fact');
    expect(page.querySelector('[data-testid="skill-s2"] button')).toBeNull();
    expect(page.querySelector('[data-testid="skill-s3"]')!.textContent).toContain('On your profile, unverified');
    expect(page.querySelector('[data-testid="skill-s3"] button')).toBeNull();
    // What a repository says is shown as text, never as markup.
    expect(page.querySelector('[data-testid="repo-asha-verma/job-hunter"] .description')!.textContent).toBe('<b>Job</b> hunting assistant');
    expect(page.querySelector('[data-testid="repo-asha-verma/job-hunter"]')!.textContent).toContain('No licence: without one, others may not reuse the code.');
    expect(api['addPortfolioSkill']).not.toHaveBeenCalled();

    proposed.querySelector<HTMLButtonElement>('button')!.click();
    await settle();

    expect(api['addPortfolioSkill']).toHaveBeenCalledWith('review-1', 's1');
    expect(notify.success).toHaveBeenCalledWith('“.NET” added as an unverified fact. Verify it on the Profile page if it is yours.');
    expect(page.querySelector('[data-testid="skill-s1"]')!.textContent).toContain('Added, unverified');
    expect(page.querySelector('[data-testid="skill-s1"] button')).toBeNull();
  });

  it('shows a check GitHub did not answer for as not checked, not as missing, and says what the score rests on', async () => {
    const repo = review.repositories[0];
    const partial: PortfolioReview = {
      ...review, pinOrder: [],
      repositories: [{ ...repo, score: 100, checks: [{ key: 'tests', label: 'Tests', passed: null, evidence: null }, { key: 'licence', label: 'A licence', passed: true, evidence: 'MIT' }], gaps: [] }]
    };
    await render([partial]);

    const card = page.querySelector('[data-testid="repo-asha-verma/job-hunter"]')!;
    const items = Array.from(card.querySelectorAll('.checks li'));
    expect(items[0].textContent).toContain('Tests · not checked');
    expect(items[0].querySelector('[aria-label]')!.getAttribute('aria-label')).toBe('not checked');
    expect(items[0].classList.contains('passed')).toBe(false);
    expect(items[1].querySelector('[aria-label]')!.getAttribute('aria-label')).toBe('met');
    expect(card.querySelector('[data-testid="partial-score"]')!.textContent).toContain('from 1 of 2 checks');
    expect(page.querySelector('[data-testid="pin-order"]')).toBeNull();

    // A repository whose every check was made says nothing more about its score.
    await render([review]);
    expect(page.querySelector('[data-testid="partial-score"]')).toBeNull();
  });
});
