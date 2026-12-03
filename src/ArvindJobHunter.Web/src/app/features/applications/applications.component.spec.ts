import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { ApplicationTransitions, Job, JobApplication } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { ApplicationsComponent } from './applications.component';

const transitions: ApplicationTransitions = {
  moves: { MATCHED: ['SHORTLISTED', 'CLOSED'], SHORTLISTED: ['RESUME_PREPARED', 'WITHDRAWN', 'CLOSED'], AWAITING_APPROVAL: ['APPROVED', 'RESUME_PREPARED', 'WITHDRAWN'], CLOSED: [] },
  stages: [
    { key: 'FOUND', label: 'Found', statuses: ['DISCOVERED', 'MATCHED', 'SHORTLISTED'] },
    { key: 'PREPARING', label: 'Preparing', statuses: ['RESUME_PREPARED', 'AWAITING_APPROVAL', 'APPROVED'] },
    { key: 'CLOSED', label: 'Closed', statuses: ['REJECTED', 'WITHDRAWN', 'CLOSED'] }
  ],
  setByTheApp: { APPROVED: 'Set by the app when you approve the resume changes. Set by hand, no approval is recorded.' },
  closingReasons: [{ code: 'NO_RESPONSE', label: 'No response' }, { code: 'ANOTHER_OFFER', label: 'Took another offer' }]
};

const matched: JobApplication = {
  id: 'a1', jobId: 'j1', status: 'MATCHED', resumeVersionId: null, coverLetterDraftId: null, notes: null,
  createdAt: '2026-11-27T09:00:00Z', updatedAt: '2026-11-27T09:00:00Z', history: []
};

describe('ApplicationsComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: Record<string, ReturnType<typeof vi.fn>>;
  let fixture: ComponentFixture<ApplicationsComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function stageOf(id: string): string | null { return page().querySelector(`article[data-application="${id}"]`)?.closest('section')?.getAttribute('data-stage') ?? null; }
  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
  }

  async function render(view: 'board' | 'list' = 'board'): Promise<void> {
    localStorage.setItem('ajh.applications.view', view);
    fixture = TestBed.createComponent(ApplicationsComponent);
    await settle();
  }

  beforeEach(() => {
    api = {
      applications: vi.fn().mockResolvedValue([matched]),
      applicationTransitions: vi.fn().mockResolvedValue(transitions),
      jobs: vi.fn().mockResolvedValue([{ id: 'j1', title: 'Backend Engineer', company: 'Contoso' } as Job]),
      submissions: vi.fn().mockResolvedValue([]),
      offers: vi.fn().mockResolvedValue([]),
      applicationTimeline: vi.fn().mockResolvedValue({ applicationId: 'a1', jobId: 'j1', entries: [] }),
      transitionApplication: vi.fn(),
      setClosingReason: vi.fn().mockResolvedValue(matched)
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), chooseReason: vi.fn() };
    TestBed.configureTestingModule({
      imports: [ApplicationsComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  afterEach(() => localStorage.removeItem('ajh.applications.view'));

  it('offers in the list only the moves allowed from where an application stands, in words', async () => {
    await render('list');

    expect(fixture.componentInstance.statusOptions('AWAITING_APPROVAL')).toEqual([
      { label: 'Approved', value: 'APPROVED' }, { label: 'Resume prepared', value: 'RESUME_PREPARED' }, { label: 'Withdrawn', value: 'WITHDRAWN' }
    ]);
    expect(fixture.componentInstance.statusOptions('CLOSED')).toEqual([]);
  });

  it('shows the board, and remembers when the list is chosen instead', async () => {
    await render();
    expect(stageOf('a1')).toBe('FOUND');

    (Array.from(page().querySelectorAll<HTMLButtonElement>('.view-switch button')).find(b => b.textContent!.includes('List'))!).click();
    await settle();

    expect(page().querySelector('app-application-board')).toBeNull();
    expect(page().querySelector('p-accordion')).not.toBeNull();
    expect(localStorage.getItem('ajh.applications.view')).toBe('list');
  });

  it('puts a card in its new stage while the move is saved, and keeps it there once saved', async () => {
    await render();
    let save!: (value: JobApplication) => void;
    api['transitionApplication'].mockReturnValue(new Promise<JobApplication>(resolve => save = resolve));

    const moving = fixture.componentInstance.move({ application: matched, to: 'CLOSED' });
    fixture.detectChanges();
    expect(stageOf('a1')).toBe('CLOSED');
    expect(api['transitionApplication']).toHaveBeenCalledWith('a1', 'CLOSED', 'Moved on the board.');

    save({ ...matched, status: 'CLOSED' });
    await moving;
    fixture.detectChanges();

    expect(stageOf('a1')).toBe('CLOSED');
    expect(notify['success']).toHaveBeenCalledWith('Moved to Closed.');
  });

  it('puts a card back where it stood when the move is refused, and says why', async () => {
    await render();
    api['transitionApplication'].mockRejectedValue(new HttpErrorResponse({
      status: 409, statusText: 'Conflict', error: { title: 'Invalid transition', detail: 'Application cannot move from MATCHED to CLOSED.' }
    }));

    await fixture.componentInstance.move({ application: matched, to: 'CLOSED' });
    fixture.detectChanges();

    expect(stageOf('a1')).toBe('FOUND');
    expect(page().querySelector('.alert.error')!.textContent).toContain('Application cannot move from MATCHED to CLOSED.');
    expect(notify['success']).not.toHaveBeenCalled();
  });

  it('opens the details of a card in the list', async () => {
    await render();

    (page().querySelector<HTMLButtonElement>('article[data-application="a1"] .title-link')!).click();
    await settle();

    expect(fixture.componentInstance.view()).toBe('list');
    expect(fixture.componentInstance.openPanels).toEqual(['a1']);
    expect(page().querySelector('#application-a1')).not.toBeNull();
  });

  it('shows the noted offers side by side in the Offers view, and the offer on its card', async () => {
    api['offers'].mockResolvedValue([{
      applicationId: 'a1', jobId: 'j1', basePay: 85000, currency: 'EUR', payPeriod: 'YEAR', bonus: null, equity: null, location: null, workMode: null,
      startDate: null, respondBy: null, benefits: null, notes: null, createdAt: '2026-11-30T09:00:00Z', updatedAt: '2026-11-30T09:00:00Z'
    }]);
    await render();
    expect(page().querySelector('article[data-application="a1"] [data-testid="offer-noted"]')!.textContent).toContain('Offer noted · EUR 85,000 a year');

    (Array.from(page().querySelectorAll<HTMLButtonElement>('.view-switch button')).find(b => b.textContent!.includes('Offers'))!).click();
    await settle();

    expect(page().querySelector('app-application-board')).toBeNull();
    expect(page().querySelector('app-offer-comparison thead')!.textContent).toContain('Backend Engineer');
    expect(page().querySelector('.view-switch .count')!.textContent).toBe('1');
  });

  describe('the reason an application closed', () => {
    const rejected: JobApplication = { ...matched, id: 'a5', status: 'REJECTED' };
    const given = { code: 'ANOTHER_OFFER', note: 'Signed elsewhere.', at: '2026-11-28T09:00:00Z' };

    it('is asked for from the card on the board, from the reasons the API lists, and saved as the user gave it', async () => {
      api['applications'].mockResolvedValue([matched, rejected]);
      notify['chooseReason'].mockResolvedValue({ code: 'NO_RESPONSE', note: 'Two weeks of silence.' });
      await render();

      page().querySelector<HTMLButtonElement>('article[data-application="a5"] .reason-button')!.click();
      await settle();

      expect(notify['chooseReason']).toHaveBeenCalledWith(expect.objectContaining({
        title: 'Why did it close?', message: 'Backend Engineer · Contoso was rejected.', choices: transitions.closingReasons, current: null
      }));
      expect(api['setClosingReason']).toHaveBeenCalledWith('a5', 'NO_RESPONSE', 'Two weeks of silence.');
      expect(notify['success']).toHaveBeenCalledWith('Reason saved.');
      expect(api['applications']).toHaveBeenCalledTimes(2);
    });

    it('is shown in the list, and nothing is saved when the user cancels or changes nothing, while clearing it is saved', async () => {
      const closedWithReason = { ...rejected, closingReason: given };
      api['applications'].mockResolvedValue([closedWithReason]);
      await render('list');
      fixture.componentInstance.openPanels = ['a5'];
      fixture.detectChanges();
      expect(page().querySelector('[data-testid="closing-reason"]')!.textContent).toContain('Reason it closed: Took another offer · Signed elsewhere.');

      notify['chooseReason'].mockResolvedValueOnce(null).mockResolvedValueOnce({ code: 'ANOTHER_OFFER', note: 'Signed elsewhere.' });
      await fixture.componentInstance.giveClosingReason(closedWithReason);
      await fixture.componentInstance.giveClosingReason(closedWithReason);
      expect(notify['chooseReason']).toHaveBeenLastCalledWith(expect.objectContaining({ title: 'Change the reason it closed', current: given }));
      expect(api['setClosingReason']).not.toHaveBeenCalled();

      notify['chooseReason'].mockResolvedValueOnce({ code: null, note: null });
      await fixture.componentInstance.giveClosingReason(closedWithReason);
      expect(api['setClosingReason']).toHaveBeenCalledWith('a5', null, null);
      expect(notify['success']).toHaveBeenCalledWith('Reason cleared.');
    });
  });
});
