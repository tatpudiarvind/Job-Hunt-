import { Component, LOCALE_ID, inject, input, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { OfferNote, OfferNoteRequest } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { PAY_PERIOD_OPTIONS, WORK_MODE_OPTIONS, basePayText, workModeText } from './offer-format';

interface OfferForm {
  basePay: number | null; currency: string; payPeriod: string | null; bonus: string; equity: string; location: string;
  workMode: string | null; startDate: string; respondBy: string; benefits: string; notes: string;
}

/** The notes of an offer for one application: shown, entered, changed and deleted by the user. */
@Component({
  selector: 'app-offer-notes',
  standalone: true,
  imports: [DatePipe, FormsModule, ButtonModule, InputTextModule, SelectModule, TextareaModule],
  template: `
    @if (!editing()) {
      @if (offer(); as o) {
        <dl class="summary" data-testid="offer-summary">
          @if (pay(o); as text) { <div><dt>Base pay</dt><dd>{{ text }}</dd></div> }
          @if (o.bonus) { <div><dt>Bonus</dt><dd>{{ o.bonus }}</dd></div> }
          @if (o.equity) { <div><dt>Equity</dt><dd>{{ o.equity }}</dd></div> }
          @if (o.location) { <div><dt>Location</dt><dd>{{ o.location }}</dd></div> }
          @if (workMode(o); as text) { <div><dt>Work mode</dt><dd>{{ text }}</dd></div> }
          @if (o.startDate) { <div><dt>Start</dt><dd>{{ o.startDate | date:'mediumDate' }}</dd></div> }
          @if (o.respondBy) { <div><dt>Respond by</dt><dd>{{ o.respondBy | date:'mediumDate' }}</dd></div> }
          @if (o.benefits) { <div class="wide"><dt>Benefits</dt><dd>{{ o.benefits }}</dd></div> }
          @if (o.notes) { <div class="wide"><dt>Notes</dt><dd>{{ o.notes }}</dd></div> }
        </dl>
        <div class="row">
          <button pButton outlined type="button" [disabled]="busy()" (click)="edit()"><span class="material-symbols-rounded">edit</span>Change notes</button>
          <button pButton text type="button" severity="danger" [disabled]="busy()" (click)="remove()">Delete notes</button>
        </div>
      } @else {
        <span class="muted small">Note the terms of an offer as you receive them, to keep them beside the application and compare offers.</span>
        <div class="row"><button pButton outlined type="button" [disabled]="busy()" (click)="edit()"><span class="material-symbols-rounded">add</span>Note an offer</button></div>
      }
    } @else {
      <form class="form" (ngSubmit)="save()" [attr.aria-label]="'Offer notes'">
        <div class="pay">
          <div class="field"><label class="field-label" [for]="id('pay')">Base pay</label>
            <input pInputText [id]="id('pay')" name="basePay" type="number" min="0" step="any" inputmode="decimal" [(ngModel)]="form.basePay" /></div>
          <div class="field"><label class="field-label" [for]="id('currency')">Currency</label>
            <input pInputText [id]="id('currency')" name="currency" maxlength="3" placeholder="EUR" autocapitalize="characters" [(ngModel)]="form.currency" /></div>
          <div class="field"><label class="field-label" [for]="id('period')">For</label>
            <p-select [inputId]="id('period')" name="payPeriod" [(ngModel)]="form.payPeriod" [options]="periods" optionLabel="label" optionValue="value" [showClear]="true" placeholder="Period" appendTo="body" /></div>
        </div>
        <div class="grid">
          <div class="field"><label class="field-label" [for]="id('bonus')">Bonus</label><input pInputText [id]="id('bonus')" name="bonus" [(ngModel)]="form.bonus" /></div>
          <div class="field"><label class="field-label" [for]="id('equity')">Equity</label><input pInputText [id]="id('equity')" name="equity" [(ngModel)]="form.equity" /></div>
          <div class="field"><label class="field-label" [for]="id('location')">Location</label><input pInputText [id]="id('location')" name="location" [(ngModel)]="form.location" /></div>
          <div class="field"><label class="field-label" [for]="id('mode')">Work mode</label>
            <p-select [inputId]="id('mode')" name="workMode" [(ngModel)]="form.workMode" [options]="workModes" optionLabel="label" optionValue="value" [showClear]="true" placeholder="Choose" appendTo="body" /></div>
          <div class="field"><label class="field-label" [for]="id('start')">Start date</label><input pInputText [id]="id('start')" name="startDate" type="date" [(ngModel)]="form.startDate" /></div>
          <div class="field"><label class="field-label" [for]="id('respond')">Respond by</label><input pInputText [id]="id('respond')" name="respondBy" type="date" [(ngModel)]="form.respondBy" /></div>
        </div>
        <div class="field"><label class="field-label" [for]="id('benefits')">Benefits</label><textarea pTextarea [id]="id('benefits')" name="benefits" rows="2" [(ngModel)]="form.benefits"></textarea></div>
        <div class="field"><label class="field-label" [for]="id('notes')">Notes</label><textarea pTextarea [id]="id('notes')" name="notes" rows="2" [(ngModel)]="form.notes"></textarea></div>
        <span class="muted small">Kept as you enter it, on this computer. Nothing is converted or compared with a market.</span>
        @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }
        <div class="row">
          <button pButton type="submit" [disabled]="busy()">Save notes</button>
          <button pButton text type="button" [disabled]="busy()" (click)="cancel()">Cancel</button>
        </div>
      </form>
    }
  `,
  styles: [`
    :host { display: grid; gap: .75rem; }
    .summary { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 11rem), 1fr)); gap: .75rem 1.25rem; margin: 0; }
    .summary .wide { grid-column: 1 / -1; }
    dt { font-size: .78rem; font-weight: 600; color: var(--ajh-muted); }
    dd { margin: .15rem 0 0; overflow-wrap: anywhere; white-space: pre-line; }
    .form { display: grid; gap: .9rem; }
    .pay { display: grid; grid-template-columns: minmax(0, 2fr) minmax(5.5rem, 1fr) minmax(0, 1.4fr); gap: .75rem; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 13rem), 1fr)); gap: .75rem; }
    @media (max-width: 480px) { .pay { grid-template-columns: 1fr 1fr; } .pay > :first-child { grid-column: 1 / -1; } }
  `]
})
export class OfferNotesComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly locale = inject(LOCALE_ID);
  readonly applicationId = input.required<string>();
  readonly offer = input<OfferNote | null>(null);
  /** The note as saved, or null once deleted. */
  readonly changed = output<OfferNote | null>();
  readonly editing = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly periods = PAY_PERIOD_OPTIONS;
  readonly workModes = WORK_MODE_OPTIONS;
  form: OfferForm = OfferNotesComponent.blank();

  id(field: string): string { return `offer-${this.applicationId()}-${field}`; }
  pay(offer: OfferNote): string | null { return basePayText(offer, this.locale); }
  workMode(offer: OfferNote): string | null { return workModeText(offer); }

  edit(): void {
    const o = this.offer();
    this.form = o ? {
      basePay: o.basePay, currency: o.currency ?? '', payPeriod: o.payPeriod, bonus: o.bonus ?? '', equity: o.equity ?? '', location: o.location ?? '',
      workMode: o.workMode, startDate: o.startDate ?? '', respondBy: o.respondBy ?? '', benefits: o.benefits ?? '', notes: o.notes ?? ''
    } : OfferNotesComponent.blank();
    this.error.set('');
    this.editing.set(true);
  }

  cancel(): void { this.editing.set(false); this.error.set(''); }

  async save(): Promise<void> {
    const f = this.form;
    // An empty number field reads as null or as an empty string; both mean no amount.
    const basePay = f.basePay === null || (f.basePay as unknown) === '' ? null : Number(f.basePay);
    const request: OfferNoteRequest = {
      basePay, currency: f.currency || null, payPeriod: f.payPeriod, bonus: f.bonus || null, equity: f.equity || null, location: f.location || null,
      workMode: f.workMode, startDate: f.startDate || null, respondBy: f.respondBy || null, benefits: f.benefits || null, notes: f.notes || null
    };
    this.busy.set(true); this.error.set('');
    try {
      const saved = await this.api.saveOffer(this.applicationId(), request);
      this.editing.set(false);
      this.changed.emit(saved);
      this.notify.success('Offer notes saved.');
    } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }

  async remove(): Promise<void> {
    const confirmed = await this.notify.confirm({
      title: 'Delete the offer notes?', message: 'The notes of this offer are deleted from this computer. A backup made earlier still holds them.',
      confirmLabel: 'Delete notes', danger: true
    });
    if (!confirmed) return;
    this.busy.set(true); this.error.set('');
    try {
      await this.api.deleteOffer(this.applicationId());
      this.changed.emit(null);
      this.notify.info('Offer notes deleted.');
    } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }

  private static blank(): OfferForm {
    return { basePay: null, currency: '', payPeriod: null, bonus: '', equity: '', location: '', workMode: null, startDate: '', respondBy: '', benefits: '', notes: '' };
  }
}
