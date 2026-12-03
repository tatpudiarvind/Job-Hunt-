import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { AnalyticsReport, GroupFigures, Ratio } from '../../core/models';
import { InsightsComponent } from './insights.component';

const ratio = (count: number, of: number, percent: number | null = null): Ratio => ({ count, of, percent });
const group = (label: string, found: number, jobIds: string[]): GroupFigures => ({ label, found, applied: 0, responses: ratio(0, 0), interviews: ratio(0, 0), offers: 0, jobIds });

function report(more: Partial<AnalyticsReport> = {}): AnalyticsReport {
  return {
    from: '2026-09-02T00:00:00Z', to: '2026-12-01T00:00:00Z', minimumForRate: 20, jobsFound: 3,
    funnel: [
      { key: 'FOUND', label: 'Found', reached: 3, stoppedHere: 1, fromPrevious: null, jobIds: ['j1', 'j2', 'j3'] },
      { key: 'APPLIED', label: 'Applied', reached: 2, stoppedHere: 1, fromPrevious: ratio(2, 3), jobIds: ['j1', 'j2'] },
      { key: 'INTERVIEW', label: 'Interview', reached: 1, stoppedHere: 1, fromPrevious: ratio(1, 2), jobIds: ['j1'] },
      { key: 'OFFER', label: 'Offer', reached: 0, stoppedHere: 0, fromPrevious: ratio(0, 1), jobIds: [] }
    ],
    responses: { applied: 2, responses: ratio(1, 2), replies: 1, rejections: 0, interviews: ratio(1, 2), offers: ratio(0, 2), replyJobIds: ['j1'], rejectionJobIds: [] },
    bySource: [{ ...group('Greenhouse', 2, ['j1', 'j2']), applied: 2, responses: ratio(1, 2), interviews: ratio(1, 2) }, group('Added by hand', 1, ['j3'])],
    byRoleFamily: [group('Backend Engineer', 2, ['j1', 'j2']), group('Not recorded', 1, ['j3'])],
    byCountry: [group('Germany', 3, ['j1', 'j2', 'j3'])],
    byResume: [group('No tailored resume', 3, ['j1', 'j2', 'j3'])],
    dismissalReasons: [{ code: 'PAY', label: 'Pay', count: 1, jobIds: ['j3'] }],
    closingReasons: [],
    rejectedAfter: [{ key: 'INTERVIEW', label: 'Interview', count: 1, jobIds: ['j1'] }],
    skillDemand: {
      postings: 3, postingsMatchingResume: 2, resumeSkills: ['C#'], countries: [], sponsorshipMode: 'RELAXED', minimumSkillCoveragePercent: 60,
      skills: [{ skill: 'C#', postings: 3, percentOfPostings: 100, onResume: true }, { skill: 'Kafka', postings: 1, percentOfPostings: 33, onResume: false }]
    },
    reconciliation: { applications: 3, moves: 9, events: 9, movesWithoutEventCount: 0, movesWithoutEvent: [], eventsWithoutMoveCount: 0, eventsWithoutMove: [], eventsOfApplicationsNoLongerStored: 0 },
    jobs: [
      { jobId: 'j1', applicationId: 'a1', title: 'Backend Engineer', company: 'Contoso', foundAt: '2026-11-01T09:00:00Z', status: 'QUALIFIED', applicationStatus: 'REJECTED', furthestStage: 'INTERVIEW' },
      { jobId: 'j2', applicationId: 'a2', title: 'Platform Engineer', company: 'Fabrikam', foundAt: '2026-11-02T09:00:00Z', status: 'QUALIFIED', applicationStatus: 'APPLIED', furthestStage: 'APPLIED' },
      { jobId: 'j3', applicationId: 'a3', title: 'Data Engineer', company: 'Northwind', foundAt: '2026-11-03T09:00:00Z', status: 'DISMISSED', applicationStatus: 'DISCOVERED', furthestStage: 'FOUND' }
    ],
    ...more
  };
}

describe('InsightsComponent', () => {
  let api: { analytics: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<InsightsComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function stage(key: string): HTMLElement { return page().querySelector<HTMLElement>(`.funnel li[data-stage="${key}"]`)!; }
  function button(label: string): HTMLButtonElement {
    return Array.from(page().querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.trim() === label)!;
  }
  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
  }
  async function render(answer: AnalyticsReport = report()): Promise<void> {
    api.analytics.mockResolvedValue(answer);
    fixture = TestBed.createComponent(InsightsComponent);
    await settle();
  }

  beforeEach(() => {
    api = { analytics: vi.fn() };
    TestBed.configureTestingModule({ imports: [InsightsComponent], providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }] });
  });

  afterEach(() => vi.useRealTimers());

  it('asks for the last 90 days with today included, and shows how far applications got with the counts each share rests on', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date(2026, 10, 30, 15, 0));
    await render();

    expect(api.analytics).toHaveBeenCalledWith(new Date(2026, 8, 2), new Date(2026, 11, 1));
    expect(stage('APPLIED').querySelector('.count')!.textContent).toBe('2');
    expect(stage('APPLIED').querySelector('.share')!.textContent!.trim()).toBe('2 of 3 (too few to compare)');
    expect(stage('FOUND').querySelector('.share')!.textContent!.trim()).toBe('');
    expect(page().querySelector('[data-testid="range"]')!.textContent).toContain('3 jobs found from');
  });

  it('opens a figure to the jobs it counts, and a figure that counts none cannot be opened', async () => {
    await render();
    const toggle = stage('INTERVIEW').querySelector<HTMLButtonElement>('.toggle')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');

    toggle.click();
    fixture.detectChanges();

    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    const listed = stage('INTERVIEW').querySelector<HTMLElement>(`#${toggle.getAttribute('aria-controls')}`)!;
    expect(listed.querySelector('a')!.getAttribute('href')).toBe('/jobs/j1');
    expect(listed.textContent).toContain('Contoso');
    expect(listed.querySelector('app-status-chip')!.textContent).toBe('REJECTED');
    expect(stage('OFFER').querySelector<HTMLButtonElement>('.toggle')!.disabled).toBe(true);
  });

  it('groups the jobs by what the user chooses', async () => {
    await render();
    const firstGroup = () => page().querySelector('[data-testid="groups"] tbody th')!.textContent!.trim();
    expect(firstGroup()).toBe('Greenhouse');
    expect(page().querySelector('[data-testid="groups"] tbody tr')!.textContent).toContain('1 of 2 (too few)');

    button('Country').click();
    fixture.detectChanges();

    expect(firstGroup()).toBe('Germany');
    expect(page().querySelector('[data-testid="groups"] thead th')!.textContent).toBe('Country');
  });

  it('gives the share of the postings asking for a skill only of enough postings, and says which skills are verified', async () => {
    await render();
    const rows = Array.from(page().querySelectorAll('[data-testid="skills"] li'));

    expect(rows.map(row => row.querySelector('.share')!.textContent!.trim())).toEqual(['too few to compare', 'too few to compare']);
    expect(rows.map(row => row.querySelector('.chip')!.textContent)).toEqual(['Verified', 'Not in your verified skills']);
  });

  it('says when every move matches the audit log, and lists the moves and events that do not', async () => {
    await render();
    expect(page().querySelector('[data-testid="reconciled"]')!.textContent).toContain('All 9 moves of the 3 applications counted match the 9 events of the audit log.');

    await render(report({
      reconciliation: {
        applications: 3, moves: 9, events: 9, movesWithoutEventCount: 1, eventsWithoutMoveCount: 1, eventsOfApplicationsNoLongerStored: 2,
        movesWithoutEvent: [{ applicationId: 'a1', jobId: 'j1', from: 'INTERVIEW', to: 'REJECTED', at: '2026-11-20T09:00:00Z' }],
        eventsWithoutMove: [{ eventId: 'e1', applicationId: 'a2', jobId: 'j2', to: 'OFFER', at: '2026-11-21T09:00:00Z' }]
      }
    }));

    expect(page().querySelector('[data-testid="reconciled"]')).toBeNull();
    expect(page().querySelector('[data-testid="unreconciled"]')!.textContent).toContain('1 move(s) in the histories have no event in the audit log, and 1 event(s) no move.');
    const items = Array.from(page().querySelectorAll('.mismatches li')).map(item => item.textContent!.replace(/\s+/g, ' ').trim());
    expect(items[0]).toMatch(/^Backend Engineer · Contoso moved from interview to rejected on /);
    expect(items[1]).toMatch(/^Platform Engineer · Fabrikam: a move to offer on /);
    expect(page().querySelector('[data-testid="deleted-events"]')!.textContent).toContain('2 event(s) of applications deleted since');
  });

  it('says so when the range holds no job, and shows no figure', async () => {
    await render(report({ jobsFound: 0 }));

    expect(page().querySelector('[data-testid="empty"]')!.textContent).toContain('No job was found in this range.');
    expect(page().querySelector('.funnel')).toBeNull();
  });

  it('asks for a custom range of days with both included, and says what is wrong with one that ends before it starts', async () => {
    await render();
    button('Custom').click();
    fixture.detectChanges();
    const insights = fixture.componentInstance;
    insights.customFrom = '2026-10-01';
    insights.customTo = '2026-10-31';

    button('Show').click();
    await settle();

    expect(api.analytics).toHaveBeenLastCalledWith(new Date(2026, 9, 1), new Date(2026, 10, 1));
    insights.customTo = '2026-09-30';
    button('Show').click();
    await settle();
    expect(page().querySelector('[role="alert"]')!.textContent).toContain('The last day comes before the first.');
    expect(api.analytics).toHaveBeenCalledTimes(2);
  });
});
