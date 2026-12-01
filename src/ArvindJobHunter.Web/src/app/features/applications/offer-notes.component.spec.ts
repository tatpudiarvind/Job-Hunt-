import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { OfferNote } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { OfferNotesComponent } from './offer-notes.component';

const noted: OfferNote = {
  applicationId: 'a1', jobId: 'j1', basePay: 72500.55, currency: 'SGD', payPeriod: 'YEAR', bonus: null, equity: null, location: 'Singapore',
  workMode: 'ONSITE', startDate: '2027-03-01', respondBy: null, benefits: 'Medical cover', notes: null,
  createdAt: '2026-11-30T09:00:00Z', updatedAt: '2026-11-30T09:00:00Z'
};

describe('OfferNotesComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: Record<string, ReturnType<typeof vi.fn>>;
  let fixture: ComponentFixture<OfferNotesComponent>;
  let changes: (OfferNote | null)[];

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function button(text: string): HTMLButtonElement { return Array.from(page().querySelectorAll('button')).find(b => b.textContent!.includes(text))!; }
  function type(field: string, value: string): void {
    const input = page().querySelector<HTMLInputElement | HTMLTextAreaElement>(`#offer-a1-${field}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }
  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  function render(offer: OfferNote | null): void {
    fixture = TestBed.createComponent(OfferNotesComponent);
    fixture.componentRef.setInput('applicationId', 'a1');
    fixture.componentRef.setInput('offer', offer);
    changes = [];
    fixture.componentInstance.changed.subscribe(change => changes.push(change));
    fixture.detectChanges();
  }

  beforeEach(() => {
    api = { saveOffer: vi.fn(), deleteOffer: vi.fn().mockResolvedValue(undefined) };
    notify = { success: vi.fn(), info: vi.fn(), confirm: vi.fn() };
    TestBed.configureTestingModule({
      imports: [OfferNotesComponent],
      providers: [providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  it('saves what the user entered, and an empty field as nothing', async () => {
    render(null);
    api['saveOffer'].mockResolvedValue({ ...noted, basePay: 85000, currency: 'EUR' });
    button('Note an offer').click();
    await settle();

    type('pay', '85000');
    type('currency', 'eur');
    type('benefits', '30 days of leave');
    await settle();
    page().querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(api['saveOffer']).toHaveBeenCalledWith('a1', {
      basePay: 85000, currency: 'eur', payPeriod: null, bonus: null, equity: null, location: null, workMode: null,
      startDate: null, respondBy: null, benefits: '30 days of leave', notes: null
    });
    expect(changes).toEqual([{ ...noted, basePay: 85000, currency: 'EUR' }]);
    expect(page().querySelector('form')).toBeNull();
  });

  it('keeps the form open with the reason when the API refuses the note', async () => {
    render(null);
    api['saveOffer'].mockRejectedValue(new HttpErrorResponse({
      status: 400, error: { title: 'One or more validation errors occurred.', errors: { currency: ['Name the currency of the base pay, such as EUR, GBP or USD.'] } }
    }));
    button('Note an offer').click();
    await settle();
    type('pay', '85000');
    await settle();

    page().querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(page().querySelector('form')).not.toBeNull();
    expect(page().querySelector('.alert.error')!.textContent).toContain('Name the currency of the base pay, such as EUR, GBP or USD.');
    expect(changes).toEqual([]);
  });

  it('shows a note in its own currency and words, and deletes it only once the user confirms', async () => {
    render(noted);

    const summary = page().querySelector('[data-testid="offer-summary"]')!.textContent!;
    expect(summary).toContain('SGD 72,500.55 a year');
    expect(summary).toContain('On-site');
    expect(summary).toContain('Medical cover');

    notify['confirm'].mockResolvedValue(false);
    button('Delete notes').click();
    await settle();
    expect(api['deleteOffer']).not.toHaveBeenCalled();

    notify['confirm'].mockResolvedValue(true);
    button('Delete notes').click();
    await settle();
    expect(api['deleteOffer']).toHaveBeenCalledWith('a1');
    expect(changes).toEqual([null]);
  });
});
