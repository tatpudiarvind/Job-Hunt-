import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { CandidateFact, InterviewPlan, InterviewQuestion, OutlinePoint, ScheduledInterview, Settings } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { usesRemoteModel } from '../../shared/llm-notice.component';

const KIND_LABELS: Record<string, string> = { SKILL: 'Required skill', RESPONSIBILITY: 'Responsibility', SENIORITY: 'Level' };
const INTERVIEW_KINDS = [
  { label: 'Screening', value: 'SCREENING' }, { label: 'Technical', value: 'TECHNICAL' }, { label: 'HR', value: 'HR' },
  { label: 'On-site', value: 'ONSITE' }, { label: 'Other', value: 'OTHER' }
];

interface InterviewForm { id: string | null; kind: string; at: string; notes: string; }

/**
 * The questions a job's interviews may ask, each with an outline made only of the user's verified facts or marked as
 * a gap, the user's notes on them, and the user's interviews for the job.
 */
@Component({
  selector: 'app-interview-plan',
  standalone: true,
  imports: [DatePipe, FormsModule, RouterLink, ButtonModule, InputTextModule, SelectModule, TextareaModule],
  template: `
    <section class="card" aria-labelledby="plan-title">
      <h2 class="card-title" id="plan-title"><span class="material-symbols-rounded" aria-hidden="true">quiz</span>Questions to prepare</h2>
      <p class="muted small intro">Built by fixed rules from the posting's required skills, responsibilities and level. Each outline is made only of your verified facts; a question that none of them supports is a gap, and nothing is suggested for it.</p>
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }

      @if (plan()?.builtAt) {
        @let p = plan()!;
        <p class="meta small">
          Built {{ p.builtAt | date:'medium' }} · {{ asked().length }} question(s) · {{ gaps() }} gap(s)@if (p.wordedBy) { · outlines worded by {{ p.wordedBy }} ({{ p.wordedByModel }}) }
        </p>
        @for (note of p.buildNotes ?? []; track note) { <p class="note small" data-testid="build-note">{{ note }}</p> }
        <ol class="questions">
          @for (q of p.questions; track q.id) {
            <li class="question" [class.gap]="q.isGap" [attr.data-question]="q.id">
              <div class="q-head">
                <span class="kind">{{ kindLabel(q) }}</span>
                @if (q.noLongerInPosting) { <span class="chip">No longer in the posting</span> }
              </div>
              <p class="q-text">{{ q.text }}</p>
              @if (q.isGap) {
                <p class="gap-text small" data-testid="gap">No verified fact supports an answer yet. If you have done this, <a routerLink="/profile">add it on the Profile page</a> and verify it.</p>
              } @else {
                <ul class="outline">
                  @for (point of q.outline; track $index) {
                    <li>
                      <span>{{ point.text }}</span>
                      <span class="cites">{{ point.source === 'AI' ? 'Worded by the AI provider from' : 'Your verified fact' }}@if (point.source === 'AI') {: {{ factNames(point) }}}</span>
                    </li>
                  }
                </ul>
              }
              <div class="field notes">
                <label class="field-label" [for]="'notes-' + q.id">Your notes</label>
                <textarea pTextarea [id]="'notes-' + q.id" rows="2" maxlength="2000" [ngModel]="noteDraft(q)" (ngModelChange)="noteDrafts[q.id] = $event" placeholder="What you want to say, in your words"></textarea>
                @if (noteChanged(q)) {
                  <div class="row"><button pButton outlined type="button" [disabled]="busy()" (click)="saveNotes(q)">Save notes</button></div>
                }
              </div>
            </li>
          }
        </ol>
      } @else if (loaded()) {
        <p class="muted small">No questions built for this job yet.</p>
      }

      @if (loaded()) {
        <div class="build">
          @if (settings(); as s) {
            @if (canWord(s)) {
              <div class="choice">
                <input id="plan-ai" type="checkbox" data-testid="word-with-ai" [checked]="wordWithAi()" [disabled]="busy()" (change)="wordWithAi.set(isChecked($event))" />
                <label class="main" for="plan-ai">
                  <b>Ask {{ s.llmDisplayName }} to word the outlines</b>
                  <span class="muted small">The questions and the verified facts they rest on are sent to {{ s.llmDisplayName }} ({{ s.llmModel }}). A point that states a number, a name, a technology or a title that its facts do not is left out.</span>
                </label>
              </div>
            }
          }
          <div class="row"><button pButton type="button" [disabled]="busy()" (click)="build()"><span class="material-symbols-rounded">quiz</span>{{ plan()?.builtAt ? 'Build again' : 'Build questions' }}</button></div>
        </div>
      }
    </section>

    <section class="card" aria-labelledby="interviews-title">
      <h2 class="card-title" id="interviews-title"><span class="material-symbols-rounded" aria-hidden="true">event</span>Your interviews</h2>
      <ul class="interviews">
        @for (i of interviews(); track i.id) {
          <li class="interview" [attr.data-interview]="i.id">
            <div class="i-main">
              <b>{{ interviewKind(i) }}</b>
              <span class="muted small">{{ i.at ? (i.at | date:'EEE, MMM d, y, HH:mm') : 'No time noted' }}</span>
              @if (i.notes) { <span class="small i-notes">{{ i.notes }}</span> }
            </div>
            <div class="row">
              <button pButton text type="button" [disabled]="busy()" (click)="editInterview(i)">Change</button>
              <button pButton text type="button" severity="danger" [disabled]="busy()" (click)="deleteInterview(i)">Delete</button>
            </div>
          </li>
        } @empty {
          <li class="muted small">No interview noted yet.</li>
        }
      </ul>
      @if (form(); as f) {
        <form class="i-form" (ngSubmit)="saveInterview()" aria-label="Interview">
          <div class="i-grid">
            <div class="field"><label class="field-label" for="i-kind">Kind</label>
              <p-select inputId="i-kind" name="kind" [(ngModel)]="f.kind" [options]="kinds" optionLabel="label" optionValue="value" appendTo="body" /></div>
            <div class="field"><label class="field-label" for="i-at">Date and time</label><input pInputText id="i-at" name="at" type="datetime-local" [(ngModel)]="f.at" /></div>
          </div>
          <div class="field"><label class="field-label" for="i-notes">Notes</label><textarea pTextarea id="i-notes" name="notes" rows="2" maxlength="1000" [(ngModel)]="f.notes" placeholder="Who you meet, what to bring"></textarea></div>
          <div class="row">
            <button pButton type="submit" [disabled]="busy()">{{ f.id ? 'Save changes' : 'Add interview' }}</button>
            <button pButton text type="button" [disabled]="busy()" (click)="form.set(null)">Cancel</button>
          </div>
        </form>
      } @else {
        <div class="row"><button pButton outlined type="button" [disabled]="busy() || !loaded()" (click)="newInterview()"><span class="material-symbols-rounded">add</span>Note an interview</button></div>
      }
    </section>
  `,
  styles: [`
    :host { display: grid; gap: 1.5rem; min-width: 0; }
    h2.card-title { margin-top: 0; }
    .intro, .meta { margin: -.5rem 0 1rem; max-width: 75ch; }
    .meta { color: var(--ajh-muted); margin: 0 0 .5rem; }
    .note { margin: 0 0 .5rem; padding: .6rem .8rem; border-radius: 8px; background: var(--ajh-primary-soft); color: var(--ajh-text); max-width: 75ch; }
    .questions { list-style: none; margin: 0; padding: 0; display: grid; }
    .question { display: grid; gap: .45rem; padding: 1rem 0; border-top: 1px solid var(--ajh-border); }
    .question:first-child { border-top: 0; padding-top: .25rem; }
    .q-head { display: flex; flex-wrap: wrap; gap: .5rem; align-items: center; }
    .kind { font-size: .75rem; font-weight: 600; letter-spacing: .02em; color: var(--ajh-primary); }
    .q-text { font-weight: 600; line-height: 1.45; max-width: 75ch; overflow-wrap: anywhere; }
    .outline { margin: 0; padding-left: 1.1rem; display: grid; gap: .45rem; max-width: 75ch; }
    .outline li { display: grid; gap: .1rem; overflow-wrap: anywhere; }
    .cites { font-size: .78rem; color: var(--ajh-muted); }
    .gap-text { margin: 0; color: var(--ajh-warn); max-width: 75ch; }
    .notes { max-width: 75ch; }
    .build { display: grid; gap: .75rem; margin-top: 1rem; padding-top: 1rem; border-top: 1px solid var(--ajh-border); }
    .choice { display: grid; grid-template-columns: auto 1fr; gap: .75rem; align-items: start; max-width: 75ch; }
    .choice input[type='checkbox'] { width: 1.1rem; height: 1.1rem; margin: .2rem 0 0; accent-color: var(--ajh-primary); cursor: pointer; }
    .choice .main { display: grid; gap: .3rem; cursor: pointer; }
    .interviews { list-style: none; margin: 0 0 1rem; padding: 0; display: grid; gap: .25rem; }
    .interview { display: flex; flex-wrap: wrap; justify-content: space-between; gap: .5rem; padding: .6rem 0; border-top: 1px solid var(--ajh-border); }
    .interview:first-child { border-top: 0; }
    .i-main { display: grid; gap: .15rem; min-width: 0; }
    .i-notes { white-space: pre-line; overflow-wrap: anywhere; }
    .i-form { display: grid; gap: .75rem; max-width: 40rem; }
    .i-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 12rem), 1fr)); gap: .75rem; }
  `]
})
export class InterviewPlanComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  readonly jobId = input.required<string>();
  readonly plan = signal<InterviewPlan | null>(null);
  readonly facts = signal<CandidateFact[]>([]);
  readonly settings = signal<Settings | null>(null);
  readonly loaded = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly wordWithAi = signal(false);
  readonly form = signal<InterviewForm | null>(null);
  readonly kinds = INTERVIEW_KINDS;
  /** What the user typed in each question's notes, while unsaved. */
  noteDrafts: Record<string, string> = {};

  readonly asked = computed(() => (this.plan()?.questions ?? []).filter(q => !q.noLongerInPosting));
  readonly gaps = computed(() => this.asked().filter(q => q.isGap).length);
  readonly interviews = computed(() => [...(this.plan()?.interviews ?? [])].sort((a, b) => (a.at ?? '9999').localeCompare(b.at ?? '9999')));
  private readonly factsById = computed(() => new Map(this.facts().map(fact => [fact.id, fact])));

  constructor() {
    effect(() => {
      const jobId = this.jobId();
      untracked(() => void this.load(jobId));
    });
  }

  kindLabel(q: InterviewQuestion): string { return KIND_LABELS[q.kind] ?? q.kind; }
  interviewKind(i: ScheduledInterview): string { return INTERVIEW_KINDS.find(kind => kind.value === i.kind)?.label ?? i.kind; }
  factNames(point: OutlinePoint): string { return point.factIds.map(id => this.factsById().get(id)?.name ?? 'a verified fact').join(', '); }
  canWord(s: Settings): boolean { return usesRemoteModel(s); }
  isChecked(event: Event): boolean { return (event.target as HTMLInputElement).checked; }
  noteDraft(q: InterviewQuestion): string { return this.noteDrafts[q.id] ?? q.userNotes ?? ''; }
  noteChanged(q: InterviewQuestion): boolean { return q.id in this.noteDrafts && this.noteDrafts[q.id].trim() !== (q.userNotes ?? ''); }

  async load(jobId: string): Promise<void> {
    this.loaded.set(false); this.error.set(''); this.noteDrafts = {}; this.form.set(null);
    try {
      const [plan, facts, settings] = await Promise.all([
        this.api.interviewPlan(jobId).catch(e => { if (e instanceof HttpErrorResponse && e.status === 404) return null; throw e; }),
        this.api.facts().catch(() => []),
        this.api.settings().catch(() => null)
      ]);
      if (jobId !== this.jobId()) return;
      this.plan.set(plan); this.facts.set(facts); this.settings.set(settings);
    } catch (e) { this.plan.set(null); this.error.set(describeError(e)); } finally { this.loaded.set(true); }
  }

  build(): Promise<void> {
    const s = this.settings();
    // Only what the page offered can be sent: no provider, no checkbox, nothing sent.
    const wordWithAi = this.wordWithAi() && !!s && this.canWord(s);
    return this.run(jobId => this.api.buildInterviewPlan(jobId, wordWithAi), () => this.notify.success('Questions built.'));
  }

  saveNotes(q: InterviewQuestion): Promise<void> {
    const text = this.noteDrafts[q.id]?.trim() ?? '';
    return this.run(jobId => this.api.saveInterviewNotes(jobId, q.id, text || null), () => {
      delete this.noteDrafts[q.id];
      this.notify.success('Notes saved.');
    });
  }

  newInterview(): void { this.form.set({ id: null, kind: 'TECHNICAL', at: '', notes: '' }); }

  editInterview(i: ScheduledInterview): void {
    this.form.set({ id: i.id, kind: i.kind, at: i.at ? InterviewPlanComponent.toLocalInput(i.at) : '', notes: i.notes ?? '' });
  }

  saveInterview(): Promise<void> {
    const f = this.form();
    if (!f) return Promise.resolve();
    const request = { kind: f.kind, at: f.at ? new Date(f.at).toISOString() : null, notes: f.notes.trim() || null };
    return this.run(jobId => f.id ? this.api.updateInterview(jobId, f.id, request) : this.api.addInterview(jobId, request), () => {
      this.form.set(null);
      this.notify.success(f.id ? 'Interview changed.' : 'Interview noted.');
    });
  }

  async deleteInterview(i: ScheduledInterview): Promise<void> {
    const confirmed = await this.notify.confirm({ title: 'Delete this interview?', message: 'The interview and its notes are deleted from this computer.', confirmLabel: 'Delete', danger: true });
    if (!confirmed) return;
    await this.run(jobId => this.api.deleteInterview(jobId, i.id), () => this.notify.info('Interview deleted.'));
  }

  /** Runs an action on the plan of the job shown. Once another job is shown, neither its result nor its error is. */
  private async run(action: (jobId: string) => Promise<InterviewPlan>, done: () => void): Promise<void> {
    const jobId = this.jobId();
    this.busy.set(true); this.error.set('');
    try {
      const plan = await action(jobId);
      if (jobId !== this.jobId()) return;
      this.plan.set(plan);
      done();
    } catch (e) {
      if (jobId === this.jobId()) this.error.set(describeError(e));
    } finally { this.busy.set(false); }
  }

  private static toLocalInput(iso: string): string {
    const d = new Date(iso); const pad = (n: number) => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
  }
}
