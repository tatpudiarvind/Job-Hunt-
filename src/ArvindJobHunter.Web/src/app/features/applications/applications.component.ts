import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { SelectModule } from 'primeng/select';
import { AccordionModule } from 'primeng/accordion';
import { ApiService } from '../../core/api.service';
import { ApplicationReview, ApplicationTransitions, Job, JobApplication, OfferNote, SponsorshipStatus, SubmissionPackage } from '../../core/models';
import { sponsorshipDisplay } from '../jobs/sponsorship';
import { describeError } from '../../core/auth.interceptor';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TooltipModule } from 'primeng/tooltip';
import { ProgressBarModule } from 'primeng/progressbar';
import { ApplicationBoardComponent, ApplicationMove } from './application-board.component';
import { ApplicationTimelineComponent } from './application-timeline.component';
import { followUpDraftProposed } from './follow-up';
import { OfferComparisonComponent } from './offer-comparison.component';
import { OfferNotesComponent } from './offer-notes.component';
import { statusLabel } from './status-label';

type ApplicationsView = 'board' | 'list' | 'offers';
const VIEW_KEY = 'ajh.applications.view';
const VIEWS: readonly ApplicationsView[] = ['board', 'list', 'offers'];

@Component({
  selector: 'app-applications',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TooltipModule, ProgressBarModule, FormsModule, RouterLink, DatePipe, SelectModule, AccordionModule, PageHeaderComponent, StatusChipComponent, LoadingSkeletonComponent,
    ApplicationBoardComponent, OfferNotesComponent, OfferComparisonComponent, ApplicationTimelineComponent],
  template: `
    <div class="page">
      <app-page-header eyebrow="Tracking" title="Applications" icon="assignment_turned_in" subtitle="Move applications through your pipeline and schedule follow-up reminders. Status changes are local bookkeeping — they never trigger external actions.">
        <div class="view-switch" role="group" aria-label="Show applications as">
          <button type="button" [attr.aria-pressed]="view() === 'board'" (click)="setView('board')"><span class="material-symbols-rounded" aria-hidden="true">view_kanban</span>Board</button>
          <button type="button" [attr.aria-pressed]="view() === 'list'" (click)="setView('list')"><span class="material-symbols-rounded" aria-hidden="true">view_agenda</span>List</button>
          <button type="button" [attr.aria-pressed]="view() === 'offers'" (click)="setView('offers')"><span class="material-symbols-rounded" aria-hidden="true">handshake</span>Offers@if (offers().length) { <span class="count">{{ offers().length }}</span> }</button>
        </div>
        <button pButton outlined (click)="load()" [disabled]="busy()"><span class="material-symbols-rounded">refresh</span>Refresh</button>
      </app-page-header>

      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }

      @if (due().length) {
        <div class="alert warn"><span class="material-symbols-rounded">notifications_active</span><span>{{ due().length }} follow-up{{ due().length === 1 ? '' : 's' }} due now.</span></div>
      }

      @switch (shownView()) {
      @case ('offers') {
        <app-offer-comparison [offers]="offers()" [jobs]="jobs()" [applications]="applications()" (details)="showDetails($event)" />
      }
      @case ('board') {
        <app-application-board [applications]="applications()" [transitions]="transitions()!" [jobs]="jobs()" [offers]="offersById()" [moving]="moving()" [disabled]="busy() || moving() !== null"
          (move)="move($event)" (details)="showDetails($event.id)" (reason)="giveClosingReason($event)" />
      }
      @default {
      <p-accordion [multiple]="true" [(value)]="openPanels">
        @for (app of applications(); track app.id) {
          <p-accordion-panel [value]="app.id" [attr.id]="'application-' + app.id">
            <p-accordion-header>
              <span class="panel-title title">
                <span class="job">{{ jobTitle(app.jobId) }}</span>
                <app-status-chip [status]="app.status" />
              </span>
              <span class="panel-desc desc">
                @if (app.followUpDueAt) {
                  <span class="row small" [class.overdue]="isDue(app)"><span class="material-symbols-rounded">alarm</span>{{ app.followUpDueAt | date:'MMM d, HH:mm' }}</span>
                }
                <span class="muted small">updated {{ app.updatedAt | date:'mediumDate' }}</span>
              </span>
            </p-accordion-header><p-accordion-content>

            <div class="body">
              <div class="grid-2">
                <div class="stack">
                  <h4>Status</h4>
                  <div class="row">
                    <div class="field">
                      <label class="field-label" [for]="'move-' + app.id">Move to</label>
                      <p-select [inputId]="'move-' + app.id" [ngModel]="nextStatus[app.id] ?? ''" (ngModelChange)="nextStatus[app.id] = $event" [options]="statusOptions(app.status)" optionLabel="label" optionValue="value" [placeholder]="statusOptions(app.status).length ? 'Choose status' : 'No further moves'" [disabled]="!statusOptions(app.status).length" appendTo="body" />
                    </div>
                    <button pButton [disabled]="busy() || !nextStatus[app.id]" (click)="transition(app)">Update</button>
                  </div>
                  @if (nextStatus[app.id] && setByTheApp(nextStatus[app.id]); as hint) { <span class="muted small" data-testid="move-hint">{{ hint }}</span> }
                  @if (isClosed(app)) {
                    <div class="row wrap closing" data-testid="closing-reason">
                      @if (app.closingReason; as r) {
                        <span class="small">Reason it closed: <strong>{{ closingLabel(r.code) }}</strong>@if (r.note) { · {{ r.note }} }</span>
                      } @else { <span class="small muted">No reason recorded.</span> }
                      <button pButton text type="button" [disabled]="busy()" (click)="giveClosingReason(app)">{{ app.closingReason ? 'Change reason' : 'Add a reason' }}</button>
                    </div>
                  }
                  <div class="row wrap">
                    <a pButton text [routerLink]="['/jobs', app.jobId]">Open job<span class="material-symbols-rounded">arrow_forward</span></a>
                    @if (app.resumeVersionId) {
                      <button pButton outlined type="button" [disabled]="busy()" (click)="previewResume(app.resumeVersionId)"><span class="material-symbols-rounded">preview</span>Preview resume</button>
                    }
                  </div>
                </div>
                <div class="stack">
                  <h4>Follow-up reminder</h4>
                  <div class="field">
                    <label class="field-label" for="f-field0">Due</label>
                    <input id="f-field0" pInputText type="datetime-local" [ngModel]="followUpAt[app.id] ?? ''" (ngModelChange)="followUpAt[app.id] = $event" />
                  </div>
                  <div class="field">
                    <label class="field-label" for="f-field1">Note</label>
                    <input id="f-field1" pInputText [ngModel]="followUpNote[app.id] ?? ''" (ngModelChange)="followUpNote[app.id] = $event" placeholder="e.g. Nudge recruiter about next steps" />
                  </div>
                  <div class="row">
                    <button pButton outlined [disabled]="busy() || !followUpAt[app.id]" (click)="schedule(app)"><span class="material-symbols-rounded">alarm_add</span>Schedule</button>
                    <button pButton text [disabled]="busy()" (click)="quickFollowUp(app)">+7 days</button>
                    <button pButton text [disabled]="busy()" (click)="draftFollowUp(app)" pTooltip="Creates a draft on the Emails page; sending still needs approval">Draft email</button>
                    @if (app.followUpDueAt) { <button pButton text [disabled]="busy()" (click)="clearFollowUp(app)">Clear</button> }
                  </div>
                  @if (app.followUpNote) { <span class="muted small">Current note: {{ app.followUpNote }}</span> }
                  @if (draftProposed(app)) {
                    <span class="small" data-testid="follow-up-proposed">A follow-up draft was proposed for this reminder. <a routerLink="/emails">Review it on the Emails page</a>; nothing is sent until you approve it.</span>
                  }
                </div>
              </div>
              <h4 class="mt">Review package</h4>
              <div class="stack">
                @if (reviews[app.id]; as r) {
                  @if (r.job.sponsorship; as s) {
                    <span class="small" data-testid="review-sponsorship">Sponsorship: <strong>{{ sponsorshipLabel(s.status) }}</strong>@if (s.correction) { · set by you on {{ s.correction.correctedAt | date:'mediumDate' }} } @else { @if (s.snippet) { · “{{ s.snippet }}” } · read from the posting ({{ s.source }}) on {{ s.checkedAt | date:'mediumDate' }} }</span>
                  } @else { <span class="small muted">Sponsorship: not read yet</span> }
                  @if (r.job.recruiter; as c) {
                    <span class="small">Recruiter: <strong>{{ c.status }}</strong>@if (c.email) { · {{ c.email }} } @if (c.source) { · from {{ c.source }} }</span>
                  } @else { <span class="small muted">Recruiter contact: not recorded</span> }
                  @for (issue of r.issues; track issue) { <span class="small overdue">⚠ {{ issue }}</span> }
                  @if (r.latestPackage; as p) {
                    <span class="small">Package v{{ p.version }} · {{ p.packageHash.slice(0, 12) }} · {{ r.packageIsCurrent ? 'current' : 'out of date — content changed' }}</span>
                  } @else { <span class="small muted">No package frozen yet.</span> }
                  <div class="row">
                    <button pButton [disabled]="busy() || r.issues.length > 0 || r.packageIsCurrent" (click)="freeze(app)"><span class="material-symbols-rounded">inventory_2</span>Freeze package</button>
                  </div>
                } @else {
                  <button pButton outlined [disabled]="busy()" (click)="review(app)"><span class="material-symbols-rounded">fact_check</span>Review before submitting</button>
                }
              </div>
              <h4 class="mt">Browser apply</h4>
              <div class="stack">
                <span class="small muted">Opens a visible browser, fills the form and stops before Submit. Final submit only runs after you approve it on the Approvals page.</span>
                @for (s of submissionsFor(app); track s.id) {
                  <div class="card stack">
                    <div class="row wrap"><app-status-chip [status]="s.status" /><span class="small">{{ s.adapter }} · {{ s.updatedAt | date:'medium' }}</span>
                      @if (s.screenshotPath) { <button pButton text (click)="screenshot(s.id)"><span class="material-symbols-rounded">image</span>Screenshot</button> }
                    </div>
                    <span class="small">Resume: {{ s.resumeFilePath }}</span>
                    @for (f of s.fields; track f.label) { <span class="small">{{ f.label }}: <strong>{{ f.value || '—' }}</strong> <span class="muted">({{ f.source }})</span></span> }
                    @if (s.confirmationText) { <span class="small">{{ s.confirmationText }}</span> }
                    @if (s.unansweredFields.length && s.status !== 'SUBMITTED') {
                      @for (q of s.unansweredFields; track q) {
                        <div class="field"><label class="field-label" for="f-field2">{{ q }}</label>
                          <input id="f-field2" pInputText [ngModel]="answerDraft(s.id)[q] ?? ''" (ngModelChange)="answerDraft(s.id)[q] = $event" />
                        </div>
                      }
                      <div class="row"><button pButton [disabled]="busy()" (click)="answer(s.id)">Save answers</button></div>
                    }
                    @if (s.status === 'AWAITING_APPROVAL') { <a pButton text routerLink="/approvals">Review approval<span class="material-symbols-rounded">arrow_forward</span></a> }
                  </div>
                }
                <div class="row"><button pButton outlined [disabled]="busy()" (click)="prepare(app)"><span class="material-symbols-rounded">open_in_browser</span>Fill application in browser</button></div>
              </div>
              <h4 class="mt">Offer</h4>
              <app-offer-notes [applicationId]="app.id" [offer]="offersById()[app.id] ?? null" (changed)="offerChanged(app.id, $event)" />
              <h4 class="mt">History</h4>
              @if (openPanels.includes(app.id)) {
                <app-application-timeline [applicationId]="app.id" [refreshKey]="app.updatedAt + (offersById()[app.id]?.updatedAt ?? '')" />
              }
            </div>
          </p-accordion-content></p-accordion-panel>
        } @empty {
          @if (!loaded()) {
            <app-loading-skeleton variant="list" [rows]="4" label="Loading applications" />
          } @else {
          <div class="card empty"><span class="material-symbols-rounded">assignment</span>No applications yet. Prepare an application from a job to start tracking it.</div>
          }
        }
      </p-accordion>
      }
      }
    </div>
  `,
  styles: [`
    /* The board scrolls sideways within the page instead of widening it. */
    .page { grid-template-columns: minmax(0, 1fr); }
    .view-switch { display: inline-flex; border: 1px solid var(--ajh-border); border-radius: 10px; background: var(--ajh-surface); padding: 3px; gap: 2px; }
    .view-switch button {
      all: unset; display: inline-flex; align-items: center; gap: .35rem; padding: .4rem .75rem; border-radius: 7px;
      font-size: .9rem; font-weight: 500; color: var(--ajh-muted); cursor: pointer;
    }
    .view-switch button .material-symbols-rounded { font-size: 1.15rem; }
    .view-switch button:hover { color: var(--ajh-text); }
    .view-switch button[aria-pressed='true'] { background: var(--ajh-primary-soft); color: var(--ajh-primary); font-weight: 600; }
    .view-switch button:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 1px; }
    .view-switch .count { font-size: .75rem; font-weight: 600; padding: 0 .4rem; border-radius: 999px; background: var(--ajh-bg); color: var(--ajh-text); font-variant-numeric: tabular-nums; }
    .title { display: flex; gap: .75rem; align-items: center; min-width: 0; }
    .job { font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .desc { justify-content: flex-end; gap: 1rem; align-items: center; }
    .overdue { color: var(--ajh-danger); font-weight: 600; }
    .body { display: grid; gap: 1rem; padding-top: .5rem; }
    h4 { font-size: .8rem; text-transform: uppercase; letter-spacing: .05em; color: var(--ajh-muted); }
  `]
})
export class ApplicationsComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  readonly applications = signal<JobApplication[]>([]);
  readonly transitions = signal<ApplicationTransitions | null>(null);
  readonly jobs = signal<Job[]>([]);
  readonly view = signal<ApplicationsView>(this.storedView());
  /** What is shown: while the page loads, and while there is nothing for the board, the list says so. */
  readonly shownView = computed<ApplicationsView>(() => {
    if (!this.loaded()) return 'list';
    if (this.view() === 'offers') return 'offers';
    return this.view() === 'board' && this.applications().length && this.transitions() ? 'board' : 'list';
  });
  readonly offers = signal<OfferNote[]>([]);
  readonly offersById = computed(() => Object.fromEntries(this.offers().map(offer => [offer.applicationId, offer])) as Record<string, OfferNote>);
  /** The panels open in the list. */
  openPanels: string[] = [];
  /** The application whose move on the board is being saved. */
  readonly moving = signal<string | null>(null);
  readonly draftProposed = followUpDraftProposed;

  /** Only the moves the state machine allows from where the application stands. */
  statusOptions(current: string): { label: string; value: string }[] {
    return (this.transitions()?.moves[current] ?? []).map(status => ({ label: statusLabel(status), value: status }));
  }

  /** When the app also sets this status by itself, and what setting it by hand does not do. */
  setByTheApp(status: string): string | null { return this.transitions()?.setByTheApp[status] ?? null; }

  /** Whether the application stands in the Closed stage, where it can be given the reason it closed. */
  isClosed(app: JobApplication): boolean {
    return (this.transitions()?.stages.find(stage => stage.key === 'CLOSED')?.statuses ?? []).includes(app.status);
  }

  closingLabel(code: string): string { return (this.transitions()?.closingReasons ?? []).find(choice => choice.code === code)?.label ?? code; }

  /** Asks the user why the application closed. Nothing is saved when they cancel or change nothing. */
  async giveClosingReason(app: JobApplication): Promise<void> {
    const before = app.closingReason ?? null;
    const answer = await this.notify.chooseReason({
      title: before ? 'Change the reason it closed' : 'Why did it close?', icon: 'sell', confirmLabel: 'Save reason',
      message: `${this.jobTitle(app.jobId)} was ${statusLabel(app.status).toLowerCase()}.`,
      choices: this.transitions()?.closingReasons ?? [], current: before
    });
    if (!answer || (answer.code === (before?.code ?? null) && answer.note === (before?.note ?? null))) return;
    await this.run(async () => {
      await this.api.setClosingReason(app.id, answer.code, answer.note);
      this.notify.success(answer.code ? 'Reason saved.' : 'Reason cleared.');
    });
  }
  readonly error = signal('');
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly due = computed(() => this.applications().filter(a => this.isDue(a)));
  nextStatus: Record<string, string> = {};
  followUpAt: Record<string, string> = {};
  followUpNote: Record<string, string> = {};
  reviews: Record<string, ApplicationReview> = {};

  sponsorshipLabel(status: SponsorshipStatus): string { return sponsorshipDisplay(status).label; }
  readonly submissions = signal<SubmissionPackage[]>([]);
  private answers: Record<string, Record<string, string>> = {};

  submissionsFor(app: JobApplication): SubmissionPackage[] { return this.submissions().filter(s => s.applicationId === app.id); }
  answerDraft(id: string): Record<string, string> { return this.answers[id] ??= {}; }
  prepare(app: JobApplication): Promise<void> {
    return this.run(async () => { const s = await this.api.prepareSubmission(app.jobId); this.notify.info(s.status === 'AWAITING_APPROVAL' ? 'Form filled — approve it to submit.' : 'Form filled — some questions need answers.'); });
  }
  answer(id: string): Promise<void> {
    return this.run(async () => { await this.api.answerSubmission(id, this.answerDraft(id)); delete this.answers[id]; this.notify.success('Answers saved.'); });
  }
  async screenshot(id: string): Promise<void> {
    try { window.open(URL.createObjectURL(await this.api.submissionScreenshot(id)), '_blank'); } catch (e) { this.error.set(describeError(e)); }
  }

  constructor() { void this.load(); }

  jobTitle(jobId: string): string { const j = this.jobs().find(x => x.id === jobId); return j ? `${j.title} · ${j.company}` : jobId; }
  isDue(app: JobApplication): boolean { return !!app.followUpDueAt && new Date(app.followUpDueAt).getTime() <= Date.now(); }

  async load(): Promise<void> {
    try {
      const [apps, transitions, jobs] = await Promise.all([this.api.applications(), this.api.applicationTransitions(), this.api.jobs()]);
      this.applications.set(apps); this.transitions.set(transitions); this.jobs.set(jobs);
      this.submissions.set(await this.api.submissions().catch(() => []));
      this.offers.set(await this.api.offers().catch(() => []));
      for (const a of apps) {
        if (a.followUpDueAt && !this.followUpAt[a.id]) this.followUpAt[a.id] = this.toLocalInput(a.followUpDueAt);
        if (a.followUpNote && !this.followUpNote[a.id]) this.followUpNote[a.id] = a.followUpNote;
      }
    } catch (e) { this.error.set(describeError(e)); } finally { this.loaded.set(true); }
  }

  setView(view: ApplicationsView): void {
    this.view.set(view);
    try { localStorage.setItem(VIEW_KEY, view); } catch { /* the choice is kept for this visit only */ }
  }

  /** The note as saved, or null once deleted. */
  offerChanged(applicationId: string, offer: OfferNote | null): void {
    this.offers.update(list => [...list.filter(o => o.applicationId !== applicationId), ...(offer ? [offer] : [])]);
  }

  /** Opens the details of an application in the list. */
  showDetails(id: string): void {
    if (!this.openPanels.includes(id)) this.openPanels = [...this.openPanels, id];
    this.setView('list');
    setTimeout(() => document.getElementById(`application-${id}`)?.scrollIntoView({ block: 'start' }));
  }

  /**
   * Moves an application on the board. The card stands in its new place at once; when the move is refused, it goes
   * back to where it stood, and the reason is shown.
   */
  async move({ application, to }: ApplicationMove): Promise<void> {
    this.error.set('');
    this.moving.set(application.id);
    this.applications.update(list => list.map(a => a.id === application.id ? { ...a, status: to } : a));
    try {
      const updated = await this.api.transitionApplication(application.id, to, 'Moved on the board.');
      this.applications.update(list => list.map(a => a.id === updated.id ? updated : a));
      this.notify.success(`Moved to ${statusLabel(to)}.`);
    } catch (e) {
      this.applications.update(list => list.map(a => a.id === application.id ? application : a));
      this.error.set(describeError(e));
    } finally {
      this.moving.set(null);
    }
  }

  transition(app: JobApplication): Promise<void> {
    const status = this.nextStatus[app.id];
    return this.run(async () => { await this.api.transitionApplication(app.id, status, null); delete this.nextStatus[app.id]; this.notify.success(`Moved to ${statusLabel(status)}.`); });
  }
  schedule(app: JobApplication): Promise<void> {
    return this.run(async () => { await this.api.scheduleFollowUp(app.id, new Date(this.followUpAt[app.id]).toISOString(), this.followUpNote[app.id] || null); this.notify.success('Follow-up scheduled.'); });
  }
  quickFollowUp(app: JobApplication): Promise<void> {
    const due = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000);
    this.followUpAt[app.id] = this.toLocalInput(due.toISOString());
    return this.run(async () => { await this.api.scheduleFollowUp(app.id, due.toISOString(), this.followUpNote[app.id] || 'Follow up on application'); this.notify.success('Follow-up set for one week from now.'); });
  }
  draftFollowUp(app: JobApplication): Promise<void> {
    return this.run(async () => { await this.api.draftFollowUpEmail(app.id); this.notify.success('Follow-up draft created on the Emails page.'); }, false);
  }
  clearFollowUp(app: JobApplication): Promise<void> {
    return this.run(async () => { await this.api.clearFollowUp(app.id); delete this.followUpAt[app.id]; delete this.followUpNote[app.id]; this.notify.info('Reminder cleared.'); });
  }
  review(app: JobApplication): Promise<void> {
    return this.run(async () => { this.reviews[app.id] = await this.api.applicationReview(app.id); }, false);
  }
  freeze(app: JobApplication): Promise<void> {
    return this.run(async () => {
      const p = await this.api.createApplicationPackage(app.id);
      this.reviews[app.id] = await this.api.applicationReview(app.id);
      this.notify.success(`Package v${p.version} frozen.`);
    }, false);
  }
  previewResume(resumeVersionId: string): Promise<void> {
    return this.run(async () => { this.notify.previewResume(await this.api.resumePreview(resumeVersionId)); }, false);
  }

  private toLocalInput(iso: string): string {
    const d = new Date(iso); const pad = (n: number) => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
  }

  private storedView(): ApplicationsView {
    try {
      const stored = localStorage.getItem(VIEW_KEY) as ApplicationsView | null;
      return stored && VIEWS.includes(stored) ? stored : 'board';
    } catch { return 'board'; }
  }

  private async run(action: () => Promise<void>, reload = true): Promise<void> {
    this.busy.set(true); this.error.set('');
    try { await action(); if (reload) await this.load(); } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }
}
