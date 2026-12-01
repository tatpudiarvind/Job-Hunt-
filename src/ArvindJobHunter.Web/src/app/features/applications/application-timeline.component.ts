import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { TimelineEntry } from '../../core/models';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';

const SOURCES: Record<string, string> = {
  Job: 'the job', JobApplication: 'the application', ResumeVersion: 'a resume version', ApprovalRequest: 'an approval', ExecutionReceipt: 'a receipt',
  EmailDraft: 'an e-mail draft', ApplicationPackage: 'a frozen package', SubmissionPackage: 'a filled form', InterviewPlan: 'the interview plan', OfferNote: 'the offer note'
};

/**
 * What happened to an application, and what is still to come, in time order: put together by the API from the
 * records that exist, each entry naming the record it comes from.
 */
@Component({
  selector: 'app-application-timeline',
  standalone: true,
  imports: [DatePipe, LoadingSkeletonComponent],
  template: `
    @if (error()) {
      <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div>
    } @else if (entries(); as list) {
      <ol class="timeline">
        @for (e of list; track $index) {
          <li class="entry" [class.upcoming]="e.upcoming" [attr.data-kind]="e.kind">
            <span class="dot" aria-hidden="true"></span>
            <div class="body">
              <div class="head"><span class="title">{{ e.title }}</span>@if (e.upcoming) { <span class="chip warn">Upcoming</span> }</div>
              <time class="when" [attr.datetime]="e.at">{{ e.at | date:'medium' }}</time>
              @if (e.detail) { <span class="detail">{{ e.detail }}</span> }
              <span class="source">From {{ source(e) }}</span>
            </div>
          </li>
        } @empty {
          <li class="muted small">Nothing recorded yet.</li>
        }
      </ol>
    } @else {
      <app-loading-skeleton variant="list" [rows]="3" label="Loading the timeline" />
    }
  `,
  styles: [`
    :host { display: block; min-width: 0; }
    .timeline { list-style: none; margin: 0; padding: 0; display: grid; }
    .entry { display: grid; grid-template-columns: 1.25rem 1fr; gap: .6rem; position: relative; padding-bottom: .9rem; }
    .entry:not(:last-child)::before { content: ''; position: absolute; left: calc(.625rem - 1px); top: 1.1rem; bottom: 0; width: 2px; background: var(--ajh-border); }
    .dot { width: 10px; height: 10px; border-radius: 50%; background: var(--ajh-primary); margin: .4rem auto 0; position: relative; }
    .upcoming .dot { background: var(--ajh-surface); border: 2px solid var(--ajh-warn); }
    .body { display: grid; gap: .1rem; min-width: 0; }
    .head { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; }
    .title { font-weight: 600; overflow-wrap: anywhere; }
    .when { font-size: .82rem; color: var(--ajh-muted); }
    .detail { font-size: .88rem; overflow-wrap: anywhere; white-space: pre-line; max-width: 75ch; }
    .source { font-size: .75rem; color: var(--ajh-muted); }
  `]
})
export class ApplicationTimelineComponent {
  private readonly api = inject(ApiService);
  readonly applicationId = input.required<string>();
  /** A value that changes when the application does, such as its time of change, so that the timeline is read again. */
  readonly refreshKey = input<string | null>(null);
  readonly entries = signal<TimelineEntry[] | null>(null);
  readonly error = signal('');

  constructor() {
    effect(() => {
      const id = this.applicationId();
      this.refreshKey();
      untracked(() => void this.load(id));
    });
  }

  source(entry: TimelineEntry): string { return SOURCES[entry.source] ?? entry.source; }

  private async load(id: string): Promise<void> {
    this.error.set('');
    try {
      const timeline = await this.api.applicationTimeline(id);
      if (id === this.applicationId()) this.entries.set(timeline.entries);
    } catch (e) { this.error.set(describeError(e)); }
  }
}
