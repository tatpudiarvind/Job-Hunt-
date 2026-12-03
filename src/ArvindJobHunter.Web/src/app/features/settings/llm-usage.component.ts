import { Component, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { LlmPrice, LlmUsageReport } from '../../core/models';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';

/** A price as edited: both amounts empty for a model that is not priced. */
export interface PriceRow { provider: string; model: string; input: number | null; output: number | null; currency: string; }

/** The models a price can be entered for: those with a price, and those the usage shows, each once. */
export function priceRows(report: LlmUsageReport): PriceRow[] {
  const rows = new Map<string, PriceRow>();
  const key = (provider: string, model: string) => `${provider.trim().toLowerCase()}\n${model.trim().toLowerCase()}`;
  for (const price of report.prices) {
    rows.set(key(price.provider, price.model), { provider: price.provider, model: price.model, input: price.inputPerMillion, output: price.outputPerMillion, currency: price.currency });
  }
  for (const line of report.months.flatMap(month => month.lines)) {
    if (!rows.has(key(line.provider, line.model))) rows.set(key(line.provider, line.model), { provider: line.provider, model: line.model, input: null, output: null, currency: 'USD' });
  }
  return [...rows.values()].sort((a, b) => a.provider.localeCompare(b.provider) || a.model.localeCompare(b.model));
}

/** The prices to save, or what is wrong: a model with only one of its two amounts. */
export function pricesToSave(rows: PriceRow[]): LlmPrice[] | string {
  const half = rows.find(row => (row.input === null) !== (row.output === null));
  if (half) return `Enter both amounts for ${half.provider} ${half.model}, or neither.`;
  return rows.filter(row => row.input !== null && row.output !== null)
    .map(row => ({ provider: row.provider, model: row.model, inputPerMillion: row.input!, outputPerMillion: row.output!, currency: row.currency.trim() }));
}

/**
 * The calls to the AI provider by month, model and prompt, with the tokens the provider counted, as kept on this
 * computer; and the prices the user pays, from which alone a cost is worked out.
 */
@Component({
  selector: 'app-llm-usage',
  standalone: true,
  imports: [DatePipe, DecimalPipe, FormsModule, ButtonModule, InputTextModule, LoadingSkeletonComponent],
  template: `
    <section class="card" aria-labelledby="llm-usage-title">
      <h2 class="card-title" id="llm-usage-title"><span class="material-symbols-rounded" aria-hidden="true">data_usage</span>AI usage</h2>
      <p class="lead">Every call to an AI provider is counted here, on this computer: by month, model and prompt, with the tokens the provider counted. The offline Demo provider is not counted. A cost is shown only for a model you enter a price for; the app keeps no price list.</p>
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded" aria-hidden="true">error</span><span>{{ error() }}</span></div> }
      @if (report(); as r) {
        @for (m of r.months; track m.month) {
          <div class="month" [attr.data-month]="m.month">
            <h3>{{ monthOf(m.month) | date:'MMMM y' }}</h3>
            <p class="summary">{{ m.calls }} call{{ m.calls === 1 ? '' : 's' }} · {{ m.promptTokens | number }} tokens sent · {{ m.completionTokens | number }} received@for (c of m.costs; track c.currency) { · <strong>{{ c.currency }} {{ c.amount | number:'1.2-4' }}</strong> }@if (m.unpricedLines) {<span class="muted"> · {{ m.unpricedLines }} line{{ m.unpricedLines === 1 ? '' : 's' }} without a price</span>}</p>
            <div class="table-wrap">
              <table class="usage">
                <thead><tr>
                  <th scope="col">Prompt</th><th scope="col" class="num">Calls</th><th scope="col" class="num">Unusable</th><th scope="col" class="num">Failed</th>
                  <th scope="col" class="num">Tried again</th><th scope="col" class="num">Tokens sent</th><th scope="col" class="num">Tokens received</th><th scope="col" class="num">Cost</th>
                </tr></thead>
                <tbody>
                  @for (l of m.lines; track l.provider + l.model + l.prompt) {
                    <tr>
                      <th scope="row"><span class="prompt">{{ l.prompt }}</span><span class="model">{{ l.provider }} · {{ l.model }}</span></th>
                      <td class="num">{{ l.calls }}</td><td class="num">{{ l.unusable }}</td><td class="num">{{ l.failed }}</td><td class="num">{{ l.retries }}</td>
                      <td class="num">{{ l.promptTokens | number }}</td><td class="num">{{ l.completionTokens | number }}</td>
                      <td class="num">@if (l.cost !== null) { {{ l.currency }} {{ l.cost | number:'1.2-4' }} } @else { <span class="muted">no price</span> }</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        } @empty {
          <p class="muted" data-testid="no-usage">No call to an AI provider has been counted yet.</p>
        }

        @if (rows.length) {
          <form class="prices" (ngSubmit)="savePrices()">
            <h3>Prices</h3>
            <p class="lead">What you pay per million tokens, as your provider's price list says. Leave both amounts empty for a model you do not want priced.</p>
            @for (row of rows; track row.provider + row.model; let i = $index) {
              <fieldset class="price-row">
                <legend>{{ row.provider }} · {{ row.model }}</legend>
                <div class="field"><label class="field-label" [for]="'price-in-' + i">Sent, per million</label>
                  <input pInputText type="number" min="0" step="any" inputmode="decimal" [id]="'price-in-' + i" [name]="'in' + i" [(ngModel)]="row.input" /></div>
                <div class="field"><label class="field-label" [for]="'price-out-' + i">Received, per million</label>
                  <input pInputText type="number" min="0" step="any" inputmode="decimal" [id]="'price-out-' + i" [name]="'out' + i" [(ngModel)]="row.output" /></div>
                <div class="field currency"><label class="field-label" [for]="'price-cur-' + i">Currency</label>
                  <input pInputText maxlength="8" [id]="'price-cur-' + i" [name]="'cur' + i" [(ngModel)]="row.currency" /></div>
              </fieldset>
            }
            <div class="row end"><button pButton type="submit" [disabled]="busy()">Save prices</button></div>
          </form>
        }
      } @else if (!error()) {
        <app-loading-skeleton variant="list" [rows]="2" label="Loading the AI usage" />
      }
    </section>
  `,
  styles: [`
    :host { display: block; min-width: 0; }
    .lead { color: var(--ajh-muted); font-size: .88rem; line-height: 1.5; max-width: 75ch; margin: -.35rem 0 1rem; }
    .month + .month { margin-top: 1.5rem; }
    h3 { font-size: .95rem; margin-bottom: .25rem; }
    .summary { font-size: .88rem; margin-bottom: .6rem; font-variant-numeric: tabular-nums; }
    .table-wrap { overflow-x: auto; }
    .usage { width: 100%; border-collapse: collapse; font-size: .88rem; }
    .usage th, .usage td { padding: .5rem .65rem; text-align: left; border-top: 1px solid var(--ajh-border); vertical-align: top; }
    .usage thead th { border-top: 0; color: var(--ajh-muted); font-size: .74rem; font-weight: 600; text-transform: uppercase; letter-spacing: .04em; white-space: nowrap; }
    .usage tbody th { display: grid; gap: .1rem; font-weight: 400; min-width: 11rem; }
    .usage .prompt { font-weight: 600; }
    .usage .model { color: var(--ajh-muted); font-size: .8rem; overflow-wrap: anywhere; }
    .usage .num { text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
    .prices { margin-top: 1.75rem; padding-top: 1.25rem; border-top: 1px solid var(--ajh-border); display: grid; gap: .75rem; }
    .price-row { border: 0; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(2, minmax(8rem, 12rem)) minmax(5rem, 7rem); gap: .35rem 1rem; align-items: end; }
    .price-row legend { padding: 0; margin-bottom: .35rem; font-weight: 600; font-size: .9rem; overflow-wrap: anywhere; }
    @media (max-width: 640px) { .price-row { grid-template-columns: 1fr 1fr; } .price-row .currency { grid-column: 1 / -1; } }
  `]
})
export class LlmUsageComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  readonly report = signal<LlmUsageReport | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);
  rows: PriceRow[] = [];

  constructor() { void this.load(); }

  monthOf(month: string): Date {
    const [year, number] = month.split('-').map(Number);
    return new Date(year, number - 1, 1);
  }

  async load(): Promise<void> {
    try {
      this.show(await this.api.llmUsage());
    } catch (e) {
      this.error.set(describeError(e));
    }
  }

  async savePrices(): Promise<void> {
    const prices = pricesToSave(this.rows);
    if (typeof prices === 'string') { this.error.set(prices); return; }
    this.busy.set(true);
    this.error.set('');
    try {
      this.show(await this.api.saveLlmPrices(prices));
      this.notify.success(prices.length ? `Prices saved for ${prices.length} model${prices.length === 1 ? '' : 's'}.` : 'Prices cleared.');
    } catch (e) {
      this.error.set(describeError(e));
    } finally {
      this.busy.set(false);
    }
  }

  private show(report: LlmUsageReport): void {
    this.report.set(report);
    this.rows = priceRows(report);
  }
}
