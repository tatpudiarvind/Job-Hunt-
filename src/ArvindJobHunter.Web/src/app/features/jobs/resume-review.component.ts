import { Component, computed, input } from '@angular/core';
import { ResumeReview, ResumeReviewChange } from '../../core/models';

/** What became of a change in the copy, in words. */
export function outcomeLabel(change: Pick<ResumeReviewChange, 'outcome' | 'decision'>): string {
  switch (change.outcome) {
    case 'APPLIED': return 'In the copy';
    case 'NOT_FOUND': return 'Not in the copy: its text was not found';
    default: return change.decision === 'REJECTED' ? 'Rejected' : 'Not accepted yet';
  }
}

/** The estimate of the master and of the copy in one sentence, or null when there is none. */
export function beforeAndAfter(review: Pick<ResumeReview, 'before' | 'after'>): string | null {
  const { before, after } = review;
  if (!before || !after || before.score === null || after.score === null) return null;
  const parts: string[] = [];
  if (after.required.total) parts.push(`required terms ${before.required.found} → ${after.required.found} of ${after.required.total}`);
  if (after.preferred.total) parts.push(`preferred terms ${before.preferred.found} → ${after.preferred.found} of ${after.preferred.total}`);
  return `Estimate ${before.score}% for your master, ${after.score}% with the accepted changes: ${parts.join(', ')}.`;
}

@Component({
  selector: 'app-resume-review',
  standalone: true,
  template: `
    @let r = review();
    @if (estimates(); as line) {
      <p class="summary" data-testid="review-estimates">{{ line }}</p>
      <p class="small muted">{{ r.after!.disclaimer }}</p>
    } @else if (r.estimateUnavailable) {
      <p class="small muted" data-testid="review-estimates">{{ r.estimateUnavailable }}</p>
    }

    <ul class="outcomes" aria-label="What became of each change">
      @for (c of r.changes; track c.id) {
        <li [attr.data-change]="c.id">
          <span class="chip" [class.success]="c.outcome === 'APPLIED'" [class.danger]="c.outcome === 'NOT_FOUND'">{{ label(c) }}</span>
          <span class="small"> {{ c.id }}, {{ c.section }}@if (c.outcome === 'NOT_ACCEPTED' && c.paragraphIndex !== null) {: would change “{{ start(c) }}”}</span>
        </li>
      }
    </ul>

    <table class="side-by-side" aria-label="Your master and the tailored copy, paragraph by paragraph">
      <thead><tr><th scope="col">Your master</th><th scope="col">The tailored copy</th></tr></thead>
      <tbody>
        @for (p of r.paragraphs; track p.index) {
          <tr [class.changed]="p.changed" [attr.data-paragraph]="p.index">
            <td class="master"><span class="label" aria-hidden="true">Master</span><p class="pre">{{ p.master }}</p></td>
            <td class="tailored">
              <span class="label" aria-hidden="true">Tailored</span><p class="pre">{{ p.tailored }}</p>
              @if (p.changed) { <span class="visually-hidden">Changed by </span><span class="chip success">{{ p.changeIds.join(', ') }}</span> }
            </td>
          </tr>
        }
      </tbody>
    </table>
  `,
  styles: [`
    :host { display: grid; gap: .5rem; margin-top: 1rem; }
    p { margin: 0; }
    .summary { font-weight: 600; }
    .outcomes { list-style: none; margin: 0; padding: 0; display: grid; gap: .35rem; }
    .outcomes li { display: flex; flex-wrap: wrap; gap: .5rem; align-items: center; }
    .side-by-side { width: 100%; border-collapse: collapse; table-layout: fixed; font-size: .9rem; line-height: 1.5; margin-top: .5rem; }
    .side-by-side th { text-align: left; font-size: .72rem; text-transform: uppercase; letter-spacing: .05em; font-weight: 600; color: var(--ajh-muted); padding: 0 .75rem .4rem 0; }
    .side-by-side td { vertical-align: top; padding: .45rem .75rem .45rem 0; border-top: 1px solid var(--ajh-border); }
    .side-by-side tr:not(.changed) td { color: var(--ajh-muted); }
    .side-by-side tr.changed .master p { text-decoration: line-through; text-decoration-color: rgba(192,57,43,.4); }
    .side-by-side tr.changed .tailored p { background: var(--ajh-success-soft); border-radius: 8px; padding: .35rem .6rem; margin-bottom: .3rem; }
    .label { display: none; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    @media (max-width: 720px) {
      /* One column: an unchanged paragraph once, a changed one as it was and as it becomes. */
      .side-by-side thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
      .side-by-side, .side-by-side tbody, .side-by-side tr, .side-by-side td { display: block; width: 100%; }
      .side-by-side td { border-top: 0; padding: .2rem 0; }
      .side-by-side tr { border-top: 1px solid var(--ajh-border); padding: .35rem 0; }
      .side-by-side tr:not(.changed) td.tailored { display: none; }
      .side-by-side tr.changed .label { display: block; font-size: .72rem; text-transform: uppercase; letter-spacing: .05em; font-weight: 600; color: var(--ajh-muted); }
    }
  `]
})
export class ResumeReviewComponent {
  readonly review = input.required<ResumeReview>();
  readonly estimates = computed(() => beforeAndAfter(this.review()));

  label(change: ResumeReviewChange): string { return outcomeLabel(change); }

  /** The first words of the master paragraph a change not accepted would change. */
  start(change: ResumeReviewChange): string {
    const text = this.review().paragraphs.find(p => p.index === change.paragraphIndex)?.master ?? '';
    return text.length > 60 ? `${text.slice(0, 59)}…` : text;
  }
}
