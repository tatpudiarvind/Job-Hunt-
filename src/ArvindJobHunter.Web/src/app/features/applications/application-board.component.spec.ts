import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CdkDrag, CdkDragDrop, CdkDropList } from '@angular/cdk/drag-drop';
import { providePrimeNG } from 'primeng/config';
import { ApplicationStage, ApplicationTransitions, Job, JobApplication } from '../../core/models';
import { ApplicationBoardComponent, ApplicationMove } from './application-board.component';

const stages: ApplicationStage[] = [
  { key: 'FOUND', label: 'Found', statuses: ['DISCOVERED', 'MATCHED', 'SHORTLISTED'] },
  { key: 'PREPARING', label: 'Preparing', statuses: ['RESUME_PREPARED', 'AWAITING_APPROVAL', 'APPROVED'] },
  { key: 'APPLIED', label: 'Applied', statuses: ['APPLIED', 'RECRUITER_CONTACTED', 'RECRUITER_REPLIED'] },
  { key: 'INTERVIEWING', label: 'Interviewing', statuses: ['INTERVIEW', 'TECHNICAL_INTERVIEW', 'HR_INTERVIEW'] },
  { key: 'OFFER', label: 'Offer', statuses: ['OFFER'] },
  { key: 'CLOSED', label: 'Closed', statuses: ['REJECTED', 'WITHDRAWN', 'CLOSED'] }
];
const [found, , , interviewing, offer, closed] = stages;

const transitions: ApplicationTransitions = {
  moves: {
    MATCHED: ['SHORTLISTED', 'CLOSED'],
    AWAITING_APPROVAL: ['APPROVED', 'RESUME_PREPARED', 'WITHDRAWN'],
    APPLIED: ['RECRUITER_CONTACTED', 'RECRUITER_REPLIED', 'INTERVIEW', 'REJECTED', 'WITHDRAWN'],
    CLOSED: []
  },
  stages,
  setByTheApp: { APPROVED: 'Set by the app when you approve the resume changes. Set by hand, no approval is recorded.' },
  closingReasons: [{ code: 'NO_RESPONSE', label: 'No response' }, { code: 'ANOTHER_OFFER', label: 'Took another offer' }]
};

function application(id: string, status: string): JobApplication {
  return {
    id, jobId: `job-${id}`, status, resumeVersionId: null, coverLetterDraftId: null, notes: null,
    createdAt: '2026-11-27T09:00:00Z', updatedAt: '2026-11-27T09:00:00Z', history: []
  };
}

const matched = application('a1', 'MATCHED');
const awaiting = application('a2', 'AWAITING_APPROVAL');
const applied = application('a3', 'APPLIED');
const closedOne = application('a4', 'CLOSED');
const jobs = [matched, awaiting, applied, closedOne].map(a => ({ id: a.jobId, title: `Role ${a.id}`, company: 'Contoso' }) as Job);

describe('ApplicationBoardComponent', () => {
  let fixture: ComponentFixture<ApplicationBoardComponent>;
  let moves: ApplicationMove[];

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function column(key: string): HTMLElement { return page().querySelector(`section[data-stage="${key}"]`)!; }
  function options(): string[] { return Array.from(page().querySelectorAll<HTMLElement>('.move-option')).map(option => option.dataset['status']!); }
  function drop(app: JobApplication, from: ApplicationStage, to: ApplicationStage): void {
    const source = { data: from };
    const target = from === to ? source : { data: to };
    fixture.componentInstance.dropped({ item: { data: app }, previousContainer: source, container: target } as unknown as CdkDragDrop<ApplicationStage, ApplicationStage, JobApplication>);
    fixture.detectChanges();
  }

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [ApplicationBoardComponent], providers: [provideRouter([]), providePrimeNG()] });
    fixture = TestBed.createComponent(ApplicationBoardComponent);
    fixture.componentRef.setInput('applications', [matched, awaiting, applied, closedOne]);
    fixture.componentRef.setInput('transitions', transitions);
    fixture.componentRef.setInput('jobs', jobs);
    moves = [];
    fixture.componentInstance.move.subscribe(move => moves.push(move));
    fixture.detectChanges();
  });

  it('shows each application in the column of its stage, with the number in each', () => {
    expect(Array.from(page().querySelectorAll('section h2')).map(h => h.textContent)).toEqual(['Found', 'Preparing', 'Applied', 'Interviewing', 'Offer', 'Closed']);
    expect(column('FOUND').querySelector('article .title-link')!.textContent).toBe('Role a1');
    expect(column('PREPARING').querySelector('article')!.getAttribute('data-application')).toBe('a2');
    expect(column('OFFER').querySelector('article')).toBeNull();
    expect(column('OFFER').querySelector('.column-empty')!.textContent).toBe('No applications');
    expect(column('CLOSED').querySelector('.count')!.textContent).toBe('1 application(s)');
  });

  it('lists only the moves the state machine allows, says what setting one by hand does not do, and asks for the one chosen', () => {
    (page().querySelector<HTMLButtonElement>('#move-a2')!).click();
    fixture.detectChanges();

    expect(options()).toEqual(['APPROVED', 'RESUME_PREPARED', 'WITHDRAWN']);
    const approved = page().querySelector('.move-option[data-status="APPROVED"]')!;
    expect(approved.querySelector('.option-label')!.textContent).toBe('Approved');
    expect(approved.querySelector('.option-hint')!.textContent).toBe('Set by the app when you approve the resume changes. Set by hand, no approval is recorded.');
    expect(page().querySelector('#move-a2')!.getAttribute('aria-expanded')).toBe('true');

    (page().querySelector<HTMLButtonElement>('.move-option[data-status="WITHDRAWN"]')!).click();
    fixture.detectChanges();

    expect(moves).toEqual([{ application: awaiting, to: 'WITHDRAWN' }]);
    expect(options()).toEqual([]);
  });

  it('offers no move from a status that has none', () => {
    expect(page().querySelector<HTMLButtonElement>('#move-a4')!.disabled).toBe(true);
  });

  it('moves at once on a drop where one status is allowed, lets the user choose where several are, and does nothing on its own stage', () => {
    drop(matched, found, closed);
    expect(moves).toEqual([{ application: matched, to: 'CLOSED' }]);

    drop(applied, stages[2], closed);
    expect(moves.length).toBe(1);
    expect(page().querySelector('#moves-a3 .moves-prompt')!.textContent).toBe('Which status in Closed?');
    expect(options()).toEqual(['REJECTED', 'WITHDRAWN']);

    drop(matched, found, found);
    expect(moves.length).toBe(1);
  });

  it('lets a card onto its own stage and onto stages it may move to, and onto no other', () => {
    const canEnter = (app: JobApplication, stage: ApplicationStage) =>
      fixture.componentInstance.canEnter({ data: app } as CdkDrag<JobApplication>, { data: stage } as CdkDropList<ApplicationStage>);

    expect(canEnter(matched, found)).toBe(true);
    expect(canEnter(matched, closed)).toBe(true);
    expect(canEnter(matched, offer)).toBe(false);
    expect(canEnter(applied, interviewing)).toBe(true);
    expect(canEnter(closedOne, found)).toBe(false);
  });

  it('cannot move a card again while its move is being saved', () => {
    fixture.componentRef.setInput('moving', 'a2');
    fixture.detectChanges();

    expect(page().querySelector<HTMLButtonElement>('#move-a2')!.disabled).toBe(true);
    expect(page().querySelector<HTMLButtonElement>('#move-a1')!.disabled).toBe(false);
  });

  describe('after a choice in the Move panel', () => {
    /** Chooses a move as the user does; the page then saves it, and the board cannot be used meanwhile. */
    async function chooseAndSave(app: JobApplication, to: string): Promise<void> {
      page().querySelector<HTMLButtonElement>(`#move-${app.id}`)!.click();
      fixture.detectChanges();
      page().querySelector<HTMLButtonElement>(`.move-option[data-status="${to}"]`)!.click();
      fixture.componentRef.setInput('moving', app.id);
      fixture.componentRef.setInput('disabled', true);
      fixture.detectChanges();
      await fixture.whenStable();
    }

    async function saved(applications: JobApplication[]): Promise<void> {
      fixture.componentRef.setInput('applications', applications);
      fixture.componentRef.setInput('moving', null);
      fixture.componentRef.setInput('disabled', false);
      fixture.detectChanges();
      await fixture.whenStable();
    }

    it('gives the keyboard back to the Move button of the card once the board can be used again', async () => {
      await chooseAndSave(awaiting, 'WITHDRAWN');
      expect(document.activeElement?.id).not.toBe('move-a2');

      // The move was refused, so the card stands where it stood.
      await saved([matched, awaiting, applied, closedOne]);

      expect(document.activeElement?.id).toBe('move-a2');
    });

    it('gives it to the title of a card that can move no further', async () => {
      await chooseAndSave(awaiting, 'WITHDRAWN');

      await saved([matched, { ...awaiting, status: 'WITHDRAWN' }, applied, closedOne]);

      expect(document.activeElement).toBe(column('CLOSED').querySelector('article[data-application="a2"] .title-link'));
    });

    it('gives it back at once when the panel is cancelled', async () => {
      page().querySelector<HTMLButtonElement>('#move-a3')!.click();
      fixture.detectChanges();
      page().querySelector<HTMLButtonElement>('#moves-a3 .cancel')!.click();
      fixture.detectChanges();
      await fixture.whenStable();

      expect(document.activeElement?.id).toBe('move-a3');
    });
  });

  it('links to the follow-up draft the app proposed for the reminder as it stands, and to none for a reminder moved since', () => {
    const due = '2026-11-27T09:00:00+00:00';
    fixture.componentRef.setInput('applications', [
      { ...applied, followUpDueAt: due, followUpProposedFor: '2026-11-27T09:00:00Z' },
      { ...awaiting, followUpDueAt: '2026-12-04T09:00:00+00:00', followUpProposedFor: due }
    ]);
    fixture.detectChanges();

    const link = page().querySelector<HTMLAnchorElement>('article[data-application="a3"] [data-testid="follow-up-proposed"]')!;
    expect(link.textContent).toContain('Follow-up draft ready');
    expect(link.getAttribute('href')).toBe('/emails');
    expect(page().querySelector('article[data-application="a2"] [data-testid="follow-up-proposed"]')).toBeNull();
  });

  it('shows on a closed card the reason the user gave, in the words of the list, and asks for one only there', () => {
    const asked: JobApplication[] = [];
    fixture.componentInstance.reason.subscribe(app => asked.push(app));
    const rejected = { ...application('a5', 'REJECTED'), closingReason: { code: 'ANOTHER_OFFER', note: 'Signed elsewhere.', at: '2026-11-28T09:00:00Z' } };
    const retired = { ...application('a6', 'WITHDRAWN'), closingReason: { code: 'RETIRED_CODE', note: null, at: '2026-11-28T09:00:00Z' } };
    fixture.componentRef.setInput('applications', [matched, closedOne, rejected, retired]);
    fixture.detectChanges();
    const card = (id: string) => page().querySelector<HTMLElement>(`article[data-application="${id}"]`)!;

    expect(card('a5').querySelector('[data-testid="closing-reason"]')!.textContent!.trim()).toBe('Reason: Took another offer');
    expect(card('a6').querySelector('[data-testid="closing-reason"]')!.textContent!.trim()).toBe('Reason: RETIRED_CODE');
    expect(card('a4').querySelector('[data-testid="closing-reason"]')).toBeNull();
    expect(card('a5').querySelector('.reason-button')!.textContent!.trim()).toBe('Change reason');
    expect(card('a1').querySelector('.reason-button')).toBeNull();

    card('a4').querySelector<HTMLButtonElement>('.reason-button')!.click();

    expect(card('a4').querySelector('.reason-button')!.textContent!.trim()).toBe('Add a reason');
    expect(asked).toEqual([closedOne]);
  });
});
