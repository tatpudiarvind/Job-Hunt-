import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { ApiService } from '../../core/api.service';
import { TimelineEntry } from '../../core/models';
import { ApplicationTimelineComponent } from './application-timeline.component';

const entries: TimelineEntry[] = [
  { at: '2026-11-02T09:00:00Z', kind: 'FOUND', title: 'Job found on Greenhouse', detail: 'Backend Engineer at Contoso GmbH', source: 'Job', sourceId: 'j1', upcoming: false },
  { at: '2026-11-03T09:00:00Z', kind: 'APPROVAL_DECIDED', title: 'Approval given', detail: null, source: 'ApprovalRequest', sourceId: 'p1', upcoming: false },
  { at: '2026-12-03T09:00:00Z', kind: 'INTERVIEW', title: 'Technical interview', detail: 'With the platform team', source: 'InterviewPlan', sourceId: 'j1', upcoming: true }
];

describe('ApplicationTimelineComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let fixture: ComponentFixture<ApplicationTimelineComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
  }

  beforeEach(() => {
    api = { applicationTimeline: vi.fn().mockResolvedValue({ applicationId: 'a1', jobId: 'j1', entries }) };
    TestBed.configureTestingModule({ imports: [ApplicationTimelineComponent], providers: [{ provide: ApiService, useValue: api }] });
    fixture = TestBed.createComponent(ApplicationTimelineComponent);
    fixture.componentRef.setInput('applicationId', 'a1');
    fixture.detectChanges();
  });

  it('shows what happened in the order given, each entry with the record it comes from, and what is still to come', async () => {
    await settle();

    const items = Array.from(page().querySelectorAll('.entry'));
    expect(items.map(item => item.querySelector('.title')!.textContent)).toEqual(['Job found on Greenhouse', 'Approval given', 'Technical interview']);
    expect(items.map(item => item.querySelector('.source')!.textContent)).toEqual(['From the job', 'From an approval', 'From the interview plan']);
    expect(items[1].querySelector('.detail')).toBeNull();
    expect(items.filter(item => item.classList.contains('upcoming')).map(item => item.getAttribute('data-kind'))).toEqual(['INTERVIEW']);
    expect(items[2].textContent).toContain('Upcoming');
  });

  it('reads the timeline again when the application changes, and says why when it cannot', async () => {
    await settle();
    api['applicationTimeline'].mockRejectedValue(new HttpErrorResponse({ status: 404, statusText: 'Not Found' }));

    fixture.componentRef.setInput('refreshKey', '2026-11-30T10:00:00Z');
    fixture.detectChanges();
    await settle();

    expect(api['applicationTimeline']).toHaveBeenCalledTimes(2);
    expect(page().querySelector('.alert.error')!.textContent).toContain('404 Not Found');
  });
});
