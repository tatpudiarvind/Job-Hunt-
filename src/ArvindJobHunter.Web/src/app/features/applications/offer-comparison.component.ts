import { Component, LOCALE_ID, computed, inject, input, output } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Job, JobApplication, OfferNote } from '../../core/models';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { basePayText, workModeText } from './offer-format';

interface Row { label: string; value: (offer: OfferNote) => string | null; date?: boolean; }

/**
 * The offers the user noted, side by side, each in its own currency and for its own period: nothing is converted,
 * and no offer is ranked above another. The one to answer first comes first.
 */
@Component({
  selector: 'app-offer-comparison',
  standalone: true,
  imports: [DatePipe, StatusChipComponent],
  template: `
    @if (columns().length) {
      <div class="scroll" role="region" aria-label="Offers side by side" tabindex="0">
        <table>
          <thead>
            <tr>
              <td></td>
              @for (column of columns(); track column.offer.applicationId) {
                <th scope="col">
                  <button type="button" class="title-link" (click)="details.emit(column.offer.applicationId)">{{ column.title }}</button>
                  <span class="company">{{ column.company }}</span>
                  @if (column.status) { <app-status-chip [status]="column.status" /> }
                </th>
              }
            </tr>
          </thead>
          <tbody>
            @for (row of rows; track row.label) {
              <tr>
                <th scope="row">{{ row.label }}</th>
                @for (column of columns(); track column.offer.applicationId) {
                  @if (row.value(column.offer); as value) {
                    <td>{{ row.date ? (value | date:'mediumDate') : value }}</td>
                  } @else {
                    <td class="none">Not noted</td>
                  }
                }
              </tr>
            }
          </tbody>
        </table>
      </div>
      <p class="muted small">As you entered them. Amounts are in the currency and for the period you noted; nothing is converted or compared with a market.</p>
    } @else {
      <div class="card empty"><span class="material-symbols-rounded">handshake</span>No offer noted yet. Note an offer in the details of its application, in the list.</div>
    }
  `,
  styles: [`
    :host { display: grid; gap: .75rem; min-width: 0; }
    .scroll { overflow-x: auto; background: var(--ajh-surface); border: 1px solid var(--ajh-border); border-radius: var(--ajh-radius); box-shadow: var(--ajh-shadow); }
    .scroll:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 2px; }
    table { border-collapse: collapse; width: 100%; min-width: 36rem; }
    th, td { text-align: left; vertical-align: top; padding: .75rem 1rem; border-top: 1px solid var(--ajh-border); overflow-wrap: anywhere; white-space: pre-line; }
    thead th, thead td { border-top: 0; }
    thead th { display: table-cell; min-width: 12rem; }
    thead th > * { display: block; width: fit-content; }
    thead th > * + * { margin-top: .3rem; }
    tbody th { font-size: .8rem; font-weight: 600; color: var(--ajh-muted); white-space: nowrap; width: 9rem; }
    tbody tr:first-child td { font-weight: 600; }
    .none { color: var(--ajh-muted); font-style: italic; }
    .company { color: var(--ajh-muted); font-size: .85rem; font-weight: 400; }
    .title-link { all: unset; cursor: pointer; font-weight: 600; color: var(--ajh-text); }
    .title-link:hover { color: var(--ajh-primary); text-decoration: underline; }
    .title-link:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 2px; border-radius: 4px; }
  `]
})
export class OfferComparisonComponent {
  private readonly locale = inject(LOCALE_ID);
  readonly offers = input.required<OfferNote[]>();
  readonly jobs = input<Job[]>([]);
  readonly applications = input<JobApplication[]>([]);
  /** The user wants the details of the application of an offer. */
  readonly details = output<string>();

  readonly rows: Row[] = [
    { label: 'Base pay', value: offer => basePayText(offer, this.locale) },
    { label: 'Bonus', value: offer => offer.bonus },
    { label: 'Equity', value: offer => offer.equity },
    { label: 'Location', value: offer => offer.location },
    { label: 'Work mode', value: offer => workModeText(offer) },
    { label: 'Start', value: offer => offer.startDate, date: true },
    { label: 'Respond by', value: offer => offer.respondBy, date: true },
    { label: 'Benefits', value: offer => offer.benefits },
    { label: 'Notes', value: offer => offer.notes }
  ];

  readonly columns = computed(() => {
    const jobs = new Map(this.jobs().map(job => [job.id, job]));
    const statuses = new Map(this.applications().map(application => [application.id, application.status]));
    return [...this.offers()]
      .sort((a, b) => (a.respondBy ?? '9999-12-31').localeCompare(b.respondBy ?? '9999-12-31') || b.updatedAt.localeCompare(a.updatedAt))
      .map(offer => ({
        offer, title: jobs.get(offer.jobId)?.title ?? 'Unknown job', company: jobs.get(offer.jobId)?.company ?? '', status: statuses.get(offer.applicationId) ?? null
      }));
  });
}
