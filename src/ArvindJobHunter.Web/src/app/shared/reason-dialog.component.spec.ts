import { ComponentFixture, TestBed } from '@angular/core/testing';
import { providePrimeNG } from 'primeng/config';
import { DynamicDialogConfig, DynamicDialogRef } from 'primeng/dynamicdialog';
import { ReasonDialogComponent, ReasonDialogData } from './reason-dialog.component';

describe('ReasonDialogComponent', () => {
  const choices = [{ code: 'PAY', label: 'Pay' }, { code: 'ROLE', label: 'Not a role I want' }];
  let fixture: ComponentFixture<ReasonDialogComponent>;
  let close: ReturnType<typeof vi.fn>;

  function render(data: ReasonDialogData): ReasonDialogComponent {
    close = vi.fn();
    TestBed.configureTestingModule({
      imports: [ReasonDialogComponent],
      providers: [providePrimeNG(), { provide: DynamicDialogConfig, useValue: { data } }, { provide: DynamicDialogRef, useValue: { close } }]
    });
    fixture = TestBed.createComponent(ReasonDialogComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function button(label: string): HTMLButtonElement {
    return Array.from(page().querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.trim() === label)!;
  }

  it('starts with no reason, takes a note only with a reason, and gives back the reason with the note tidied', async () => {
    const dialog = render({ title: 'Dismiss job?', message: 'It will be hidden.', choices, confirmLabel: 'Dismiss' });
    await fixture.whenStable();
    expect(page().querySelector<HTMLTextAreaElement>('#reason-note')!.disabled).toBe(true);
    expect(page().querySelector('[data-testid="note-hint"]')!.textContent).toBe('Choose a reason to add a note.');

    dialog.code = 'PAY';
    dialog.note = '  Below my range.  ';
    fixture.detectChanges();
    await fixture.whenStable();
    expect(page().querySelector<HTMLTextAreaElement>('#reason-note')!.disabled).toBe(false);
    button('Dismiss').click();

    expect(close).toHaveBeenCalledWith({ code: 'PAY', note: 'Below my range.' });
  });

  it('gives back no note without a reason, and nothing when cancelled', () => {
    const dialog = render({ title: 'Dismiss job?', message: 'It will be hidden.', choices, confirmLabel: 'Dismiss' });
    dialog.note = 'Written, then the reason was cleared';

    button('Dismiss').click();
    button('Cancel').click();

    expect(close.mock.calls).toEqual([[{ code: null, note: null }], [undefined]]);
  });

  it('starts from the reason given before, and from none when the list no longer has it', () => {
    expect(render({ title: 'Change', message: '', choices, current: { code: 'ROLE', note: 'Too much travel', at: '2026-11-27T09:00:00Z' } }))
      .toEqual(expect.objectContaining({ code: 'ROLE', note: 'Too much travel' }));
    TestBed.resetTestingModule();
    expect(render({ title: 'Change', message: '', choices, current: { code: 'RETIRED_CODE', note: 'Old', at: '2026-11-27T09:00:00Z' } }))
      .toEqual(expect.objectContaining({ code: null, note: '' }));
  });

  it('only asks to confirm when there is no list to choose from', () => {
    render({ title: 'Dismiss job?', message: 'It will be hidden.', choices: [], confirmLabel: 'Dismiss' });

    expect(page().querySelector('p-select')).toBeNull();
    button('Dismiss').click();
    expect(close).toHaveBeenCalledWith({ code: null, note: null });
  });
});
