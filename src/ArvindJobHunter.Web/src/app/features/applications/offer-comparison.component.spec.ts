import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Job, JobApplication, OfferNote } from '../../core/models';
import { OfferComparisonComponent } from './offer-comparison.component';

function offer(applicationId: string, jobId: string, changes: Partial<OfferNote>): OfferNote {
  return {
    applicationId, jobId, basePay: null, currency: null, payPeriod: null, bonus: null, equity: null, location: null, workMode: null,
    startDate: null, respondBy: null, benefits: null, notes: null, createdAt: '2026-11-30T09:00:00Z', updatedAt: '2026-11-30T09:00:00Z', ...changes
  };
}

describe('OfferComparisonComponent', () => {
  let fixture: ComponentFixture<OfferComparisonComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function row(label: string): string[] {
    const cells = Array.from(page().querySelectorAll('tbody tr')).find(tr => tr.querySelector('th')!.textContent === label)!.querySelectorAll('td');
    return Array.from(cells).map(cell => cell.textContent!.trim());
  }

  function render(offers: OfferNote[]): void {
    fixture = TestBed.createComponent(OfferComparisonComponent);
    fixture.componentRef.setInput('offers', offers);
    fixture.componentRef.setInput('jobs', [
      { id: 'j1', title: 'Backend Engineer', company: 'Contoso GmbH' }, { id: 'j2', title: 'Platform Engineer', company: 'Fabrikam Pte' }
    ] as Job[]);
    fixture.componentRef.setInput('applications', [{ id: 'a1', status: 'OFFER' }, { id: 'a2', status: 'HR_INTERVIEW' }] as JobApplication[]);
    fixture.detectChanges();
  }

  it('shows offers side by side, each in its own currency and period, the one to answer first coming first', () => {
    render([
      offer('a1', 'j1', { basePay: 85000, currency: 'EUR', payPeriod: 'YEAR', respondBy: '2026-12-14', workMode: 'HYBRID' }),
      offer('a2', 'j2', { basePay: 9800, currency: 'SGD', payPeriod: 'MONTH', respondBy: '2026-12-07', bonus: 'Two months' })
    ]);

    expect(Array.from(page().querySelectorAll('thead th .title-link')).map(th => th.textContent)).toEqual(['Platform Engineer', 'Backend Engineer']);
    expect(row('Base pay')).toEqual(['SGD 9,800 a month', 'EUR 85,000 a year']);
    expect(row('Bonus')).toEqual(['Two months', 'Not noted']);
    expect(row('Work mode')).toEqual(['Not noted', 'Hybrid']);
    expect(row('Respond by')).toEqual(['Dec 7, 2026', 'Dec 14, 2026']);
    expect(page().textContent).toContain('nothing is converted or compared with a market');
  });

  it('says how to note an offer when none is noted', () => {
    render([]);

    expect(page().querySelector('table')).toBeNull();
    expect(page().querySelector('.empty')!.textContent).toContain('No offer noted yet.');
  });
});
