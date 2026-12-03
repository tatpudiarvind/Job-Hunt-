import { Component, computed, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { AtsCheck, AtsEstimate, AtsTerm } from '../../core/models';

/** The estimate in one sentence: the share, and the terms it is made of. */
export function estimateSummary(estimate: Pick<AtsEstimate, 'score' | 'required' | 'preferred'>): string {
  if (estimate.score === null) return 'The analysis names no skill to look for, so there is no estimate.';
  const parts: string[] = [];
  if (estimate.required.total) parts.push(`${estimate.required.found} of ${estimate.required.total} required term(s)`);
  if (estimate.preferred.total) parts.push(`${estimate.preferred.found} of ${estimate.preferred.total} preferred term(s)`);
  return `Estimate ${estimate.score}%: the resume has ${parts.join(' and ')} of the posting.`;
}

/** Where a found term stands, in words: "as “CI CD”, under Experience". */
export function whereFound(term: Pick<AtsTerm, 'term' | 'foundAs' | 'sections'>): string {
  const forms = term.foundAs.filter(form => form.toLowerCase() !== term.term.toLowerCase());
  const as = forms.length ? `as ${forms.map(form => `“${form}”`).join(', ')}, ` : '';
  return `${as}under ${term.sections.join(', ')}`;
}

@Component({
  selector: 'app-ats-estimate',
  standalone: true,
  imports: [DatePipe],
  template: `
    @let e = estimate();
    <p class="summary" data-testid="ats-summary">{{ summary() }}</p>
    @if (e.required.total && e.preferred.total) {
      <p class="small muted">Required terms count for 75% and preferred terms for 25%. A term counts once, however often it stands.</p>
    }
    <p class="small muted" data-testid="ats-disclaimer">{{ e.disclaimer }} Rules {{ e.rulesVersion }}, read from {{ e.resumeFile }} on {{ e.estimatedAt | date:'medium' }}.</p>

    @if (e.terms.length) {
      <table class="terms" aria-label="The terms of the posting in your resume">
        <thead><tr><th scope="col">Term</th><th scope="col">In your resume</th><th scope="col">Your verified facts</th></tr></thead>
        <tbody>
          @for (t of e.terms; track t.term) {
            <tr [class.missing]="!t.found" [attr.data-term]="t.term">
              <th scope="row">{{ t.term }} <span class="kind">{{ t.importance === 'REQUIRED' ? 'required' : 'preferred' }}</span></th>
              <td>
                @if (t.found) {
                  <span class="found"><span class="material-symbols-rounded" aria-hidden="true">check</span>Yes,</span> {{ where(t) }}
                  @if (t.repeated) { <span class="chip warn" data-testid="repeated">{{ t.occurrences }} times</span> }
                } @else {
                  <span class="absent">Not found</span>
                }
              </td>
              <td>
                @if (t.evidence.length) { <span class="small">{{ t.evidence.join(', ') }}</span> }
                @if (t.advice) { <p class="small advice" [class.caution]="!t.evidence.length" data-testid="advice">{{ t.advice }}</p> }
                @if (!t.evidence.length && !t.advice) { <span class="small muted">none states it</span> }
              </td>
            </tr>
          }
        </tbody>
      </table>
    }

    <h4 class="mt">Structure</h4>
    <ul class="checks">
      @for (c of e.checks; track c.key) {
        <li [class]="'check ' + c.outcome.toLowerCase()" [attr.data-check]="c.key">
          <span class="material-symbols-rounded" aria-hidden="true">{{ icon(c) }}</span>
          <div>
            <strong>{{ c.label }}</strong><span class="visually-hidden"> ({{ word(c) }})</span>: {{ c.detail }}
            <span class="muted small rests">Reads {{ lowerFirst(c.restsOn) }}</span>
          </div>
        </li>
      }
    </ul>
  `,
  styles: [`
    :host { display: grid; gap: .5rem; }
    .summary { font-weight: 600; margin: 0; }
    p { margin: 0; }
    h4 { font-size: .85rem; text-transform: uppercase; letter-spacing: .05em; color: var(--ajh-muted); margin: .75rem 0 .25rem; }
    .terms { width: 100%; border-collapse: collapse; font-size: .9rem; line-height: 1.45; margin-top: .25rem; }
    .terms th, .terms td { text-align: left; vertical-align: top; padding: .5rem .75rem .5rem 0; border-top: 1px solid var(--ajh-border); }
    .terms thead th { border-top: 0; font-size: .72rem; text-transform: uppercase; letter-spacing: .05em; font-weight: 600; color: var(--ajh-muted); }
    .terms tbody th { font-weight: 600; white-space: nowrap; }
    .kind { font-weight: 400; font-size: .75rem; color: var(--ajh-muted); margin-left: .25rem; }
    .found { display: inline-flex; align-items: center; gap: .2rem; color: var(--ajh-success); font-weight: 600; }
    .found .material-symbols-rounded { font-size: 1rem; }
    .absent { font-weight: 600; }
    .advice { margin-top: .2rem; }
    .advice.caution { font-weight: 600; }
    .checks { list-style: none; margin: 0; padding: 0; display: grid; gap: .5rem; }
    .check { display: flex; gap: .5rem; align-items: flex-start; font-size: .9rem; line-height: 1.45; }
    .check .material-symbols-rounded { font-size: 1.15rem; flex: none; margin-top: .05rem; }
    .check.ok .material-symbols-rounded { color: var(--ajh-success); }
    .check.warn .material-symbols-rounded { color: var(--ajh-warn); }
    .check.info .material-symbols-rounded { color: var(--ajh-muted); }
    .rests { display: block; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    @media (max-width: 720px) {
      .terms thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
      .terms tr { display: grid; grid-template-columns: 1fr; padding: .5rem 0; border-top: 1px solid var(--ajh-border); }
      .terms th, .terms td { border-top: 0; padding: 0; }
      .terms tbody th { white-space: normal; }
    }
  `]
})
export class AtsEstimateComponent {
  readonly estimate = input.required<AtsEstimate>();
  readonly summary = computed(() => estimateSummary(this.estimate()));

  where(term: AtsTerm): string { return whereFound(term); }
  icon(check: AtsCheck): string { return check.outcome === 'OK' ? 'check_circle' : check.outcome === 'WARN' ? 'warning' : 'info'; }
  word(check: AtsCheck): string { return check.outcome === 'OK' ? 'fine' : check.outcome === 'WARN' ? 'worth a look' : 'for your information'; }
  lowerFirst(text: string): string { return text ? text[0].toLowerCase() + text.slice(1) : text; }
}
