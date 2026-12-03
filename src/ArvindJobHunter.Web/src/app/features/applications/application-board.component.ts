import { Component, ElementRef, Injector, LOCALE_ID, afterNextRender, computed, effect, inject, input, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { CdkDrag, CdkDragDrop, CdkDropList, CdkDropListGroup } from '@angular/cdk/drag-drop';
import { ButtonModule } from 'primeng/button';
import { ApplicationStage, ApplicationTransitions, Job, JobApplication, OfferNote } from '../../core/models';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { followUpDraftProposed } from './follow-up';
import { basePayText } from './offer-format';
import { statusLabel } from './status-label';

/** A move the user asked for: the application, and the status it is to move to. */
export interface ApplicationMove { application: JobApplication; to: string; }

/** The moves offered on one card: every allowed move, or after a drop, the allowed statuses of the stage it was dropped on. */
interface MoveChoices { id: string; options: string[]; stage: ApplicationStage | null; }

/**
 * The applications in the stages of the pipeline. A card can be dragged only onto a stage that holds a status the
 * state machine allows it to move to, and its Move button lists exactly those moves. The board decides nothing:
 * it asks for a move, and the page saves it.
 */
@Component({
  selector: 'app-application-board',
  standalone: true,
  imports: [DatePipe, RouterLink, CdkDropListGroup, CdkDropList, CdkDrag, ButtonModule, StatusChipComponent],
  template: `
    <div class="board" cdkDropListGroup>
      @for (column of columns(); track column.stage.key) {
        <section class="column" [attr.aria-labelledby]="'stage-' + column.stage.key" [attr.data-stage]="column.stage.key"
          [class.receives]="receives(column.stage)" [class.refuses]="refuses(column.stage)">
          <header class="column-head">
            <h2 [id]="'stage-' + column.stage.key">{{ column.stage.label }}</h2>
            <span class="count">{{ column.applications.length }}<span class="visually-hidden"> application(s)</span></span>
          </header>
          <div class="cards" cdkDropList [cdkDropListData]="column.stage" [cdkDropListEnterPredicate]="canEnter" [cdkDropListSortingDisabled]="true"
            (cdkDropListDropped)="dropped($event)">
            @for (app of column.applications; track app.id) {
              <article class="app-card" cdkDrag [cdkDragData]="app" [cdkDragDisabled]="disabled() || moving() === app.id"
                (cdkDragStarted)="dragStarted(app)" (cdkDragEnded)="dragged.set(null)" [class.saving]="moving() === app.id" [attr.data-application]="app.id">
                <div class="card-head">
                  <app-status-chip [status]="app.status" />
                  @if (app.followUpDueAt) {
                    <span class="due" [class.overdue]="isDue(app)" [title]="'Follow-up reminder: ' + (app.followUpDueAt | date:'medium')">
                      <span class="material-symbols-rounded" aria-hidden="true">alarm</span>{{ app.followUpDueAt | date:'MMM d' }}
                    </span>
                  }
                </div>
                <h3 class="card-title"><button type="button" class="title-link" (click)="details.emit(app)">{{ title(app) }}</button></h3>
                @if (company(app); as name) { <p class="company">{{ name }}</p> }
                @if (draftProposed(app)) {
                  <a class="proposed" routerLink="/emails" data-testid="follow-up-proposed"><span class="material-symbols-rounded" aria-hidden="true">drafts</span>Follow-up draft ready</a>
                }
                @if (offers()[app.id]; as offer) {
                  <span class="offer" data-testid="offer-noted"><span class="material-symbols-rounded" aria-hidden="true">handshake</span>Offer noted@if (pay(offer); as text) { · {{ text }} }</span>
                }
                @if (isClosed(app) && app.closingReason; as r) {
                  <span class="reason" data-testid="closing-reason">Reason: {{ reasonLabel(r.code) }}</span>
                }
                <div class="card-foot">
                  @if (isClosed(app)) {
                    <button pButton text type="button" class="reason-button" [disabled]="disabled() || moving() === app.id" (click)="reason.emit(app)">
                      {{ app.closingReason ? 'Change reason' : 'Add a reason' }}
                    </button>
                  }
                  <button pButton text type="button" class="move-toggle" [id]="'move-' + app.id"
                    [disabled]="disabled() || moving() === app.id || !movesFrom(app).length"
                    [attr.aria-expanded]="choices()?.id === app.id" [attr.aria-controls]="choices()?.id === app.id ? 'moves-' + app.id : null"
                    (click)="toggleMoves(app)">
                    Move<span class="material-symbols-rounded" aria-hidden="true">{{ choices()?.id === app.id ? 'expand_less' : 'expand_more' }}</span>
                  </button>
                </div>
                @if (choices(); as c) {
                  @if (c.id === app.id) {
                    <div class="moves" [id]="'moves-' + app.id" role="group" [attr.aria-label]="prompt(c)" (keydown.escape)="close(app)">
                      <span class="moves-prompt">{{ prompt(c) }}</span>
                      @for (option of c.options; track option) {
                        <button type="button" class="move-option" [attr.data-status]="option" (click)="choose(app, option)">
                          <span class="option-label">{{ label(option) }}</span>
                          @if (hint(option); as text) { <span class="option-hint">{{ text }}</span> }
                        </button>
                      }
                      <button pButton text type="button" class="cancel" (click)="close(app)">Cancel</button>
                    </div>
                  }
                }
              </article>
            } @empty {
              <p class="column-empty">No applications</p>
            }
          </div>
        </section>
      }
    </div>
  `,
  styles: [`
    :host { display: block; min-width: 0; }
    .board {
      display: grid; grid-auto-flow: column; grid-auto-columns: minmax(15rem, 1fr); gap: .75rem;
      overflow-x: auto; padding-bottom: .5rem; align-items: start;
    }
    .column {
      display: grid; grid-template-rows: auto 1fr; gap: .6rem; min-height: 12rem;
      background: #eaeef4; border-radius: 12px; padding: .75rem;
      transition: opacity .2s ease, background-color .2s ease;
    }
    .column.receives { background: var(--ajh-primary-soft); }
    .column.receives .cards { outline: 2px dashed #8fb0e3; outline-offset: 2px; }
    .column.refuses { opacity: .5; }
    .column-head { display: flex; align-items: baseline; justify-content: space-between; gap: .5rem; padding: 0 .2rem; }
    .column-head h2 { font-size: .95rem; }
    .count { position: relative; font-size: .8rem; font-weight: 600; color: #4f5b69; font-variant-numeric: tabular-nums; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    .cards { display: grid; gap: .5rem; align-content: start; min-height: 5rem; border-radius: 10px; }
    .app-card {
      background: var(--ajh-surface); border: 1px solid var(--ajh-border); border-radius: 10px;
      padding: .7rem .8rem .5rem; display: grid; gap: .3rem; cursor: grab;
      box-shadow: 0 1px 2px rgba(16, 24, 40, .05);
    }
    .app-card:active { cursor: grabbing; }
    .app-card.saving { opacity: .6; cursor: progress; }
    .card-head { display: flex; justify-content: space-between; align-items: center; gap: .5rem; min-width: 0; }
    .card-title { font-size: .95rem; line-height: 1.3; }
    .title-link {
      all: unset; cursor: pointer; color: var(--ajh-text); font-weight: 600; overflow-wrap: anywhere;
    }
    .title-link:hover { color: var(--ajh-primary); text-decoration: underline; }
    .title-link:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 2px; border-radius: 4px; }
    .company { color: var(--ajh-muted); font-size: .85rem; overflow-wrap: anywhere; }
    .due { display: inline-flex; align-items: center; gap: .2rem; font-size: .78rem; color: var(--ajh-muted); white-space: nowrap; }
    .due .material-symbols-rounded { font-size: 1rem; }
    .due.overdue { color: var(--ajh-danger); font-weight: 600; }
    .proposed { display: inline-flex; align-items: center; gap: .3rem; font-size: .82rem; font-weight: 600; width: fit-content; }
    .proposed .material-symbols-rounded { font-size: 1.05rem; }
    .offer { display: inline-flex; align-items: center; gap: .3rem; font-size: .82rem; font-weight: 600; color: var(--ajh-text); overflow-wrap: anywhere; }
    .offer .material-symbols-rounded { font-size: 1.05rem; color: var(--ajh-success); }
    .card-foot { display: flex; flex-wrap: wrap; justify-content: flex-end; align-items: center; gap: .25rem; margin-right: -.4rem; }
    .card-foot .reason-button { margin-right: auto; margin-left: -.6rem; white-space: nowrap; }
    .reason { font-size: .82rem; color: var(--ajh-text); overflow-wrap: anywhere; }
    .moves { display: grid; gap: .35rem; border-top: 1px solid var(--ajh-border); padding-top: .55rem; margin-bottom: .3rem; cursor: default; }
    .moves-prompt { font-size: .8rem; font-weight: 600; color: var(--ajh-muted); }
    .move-option {
      all: unset; display: grid; gap: .15rem; padding: .45rem .6rem; border-radius: 8px; cursor: pointer;
      border: 1px solid var(--ajh-border); background: var(--ajh-surface);
    }
    .move-option:hover { border-color: var(--ajh-primary); background: var(--ajh-primary-soft); }
    .move-option:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 1px; }
    .option-label { font-weight: 600; font-size: .88rem; }
    .option-hint { font-size: .78rem; color: var(--ajh-muted); line-height: 1.35; }
    .cancel { justify-self: end; }
    .column-empty {
      color: #4f5b69; font-size: .85rem; text-align: center; padding: 1.25rem .5rem;
      border: 1px dashed #c3ccd8; border-radius: 10px;
    }
    .app-card.cdk-drag-preview { box-shadow: 0 12px 28px rgba(16, 24, 40, .18); transform: rotate(1.5deg); cursor: grabbing; }
    .app-card.cdk-drag-placeholder { opacity: .35; }
    .app-card.cdk-drag-animating { transition: transform .25s cubic-bezier(.16, 1, .3, 1); }
    @media (max-width: 720px) {
      .board { grid-auto-flow: row; grid-auto-columns: auto; overflow-x: visible; }
      .column { min-height: 0; }
    }
    @media (prefers-reduced-motion: reduce) {
      .column, .app-card.cdk-drag-animating { transition: none; }
      .app-card.cdk-drag-preview { transform: none; }
    }
  `]
})
export class ApplicationBoardComponent {
  readonly applications = input.required<JobApplication[]>();
  readonly transitions = input.required<ApplicationTransitions>();
  readonly jobs = input<Job[]>([]);
  /** The offer notes, by application. */
  readonly offers = input<Record<string, OfferNote>>({});
  /** The application whose move is being saved: it cannot be moved again meanwhile. */
  readonly moving = input<string | null>(null);
  readonly disabled = input(false);
  readonly move = output<ApplicationMove>();
  /** The user wants the details of an application. */
  readonly details = output<JobApplication>();
  /** The user wants to give, or change, the reason a closed application closed. */
  readonly reason = output<JobApplication>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly locale = inject(LOCALE_ID);
  readonly choices = signal<MoveChoices | null>(null);
  readonly dragged = signal<JobApplication | null>(null);
  readonly label = statusLabel;
  readonly draftProposed = followUpDraftProposed;
  /** The card whose Move panel was used: the keyboard goes back to it once it can be used again. */
  private readonly refocus = signal<string | null>(null);

  constructor() {
    // While a move is saved the board cannot be used, and a disabled button takes no focus: it waits until then.
    effect(() => {
      const id = this.refocus();
      if (id === null || this.disabled() || this.moving() === id) return;
      this.refocus.set(null);
      afterNextRender(() => this.focusCard(id), { injector: this.injector });
    });
  }

  private readonly jobsById = computed(() => new Map(this.jobs().map(job => [job.id, job])));
  readonly columns = computed(() => this.transitions().stages.map(stage => ({
    stage, applications: this.applications().filter(application => stage.statuses.includes(application.status))
  })));

  title(app: JobApplication): string { return this.jobsById().get(app.jobId)?.title ?? 'Unknown job'; }
  company(app: JobApplication): string | null { return this.jobsById().get(app.jobId)?.company ?? null; }
  isDue(app: JobApplication): boolean { return !!app.followUpDueAt && new Date(app.followUpDueAt).getTime() <= Date.now(); }
  hint(status: string): string | null { return this.transitions().setByTheApp[status] ?? null; }
  pay(offer: OfferNote): string | null { return basePayText(offer, this.locale); }
  movesFrom(app: JobApplication): string[] { return this.transitions().moves[app.status] ?? []; }

  /** The statuses of the Closed stage: an application there can be given the reason it closed. */
  private readonly closedStatuses = computed(() => this.transitions().stages.find(stage => stage.key === 'CLOSED')?.statuses ?? []);
  isClosed(app: JobApplication): boolean { return this.closedStatuses().includes(app.status); }
  reasonLabel(code: string): string { return (this.transitions().closingReasons ?? []).find(choice => choice.code === code)?.label ?? code; }

  /** The statuses of a stage that an application may move to from where it is now. */
  optionsInto(app: JobApplication, stage: ApplicationStage): string[] {
    const moves = this.movesFrom(app);
    return stage.statuses.filter(status => moves.includes(status));
  }

  /** A card enters its own stage, or a stage holding a status it may move to; no other. */
  readonly canEnter = (drag: CdkDrag<JobApplication>, drop: CdkDropList<ApplicationStage>): boolean =>
    drop.data.statuses.includes(drag.data.status) || this.optionsInto(drag.data, drop.data).length > 0;

  receives(stage: ApplicationStage): boolean {
    const app = this.dragged();
    return app !== null && this.optionsInto(app, stage).length > 0;
  }

  refuses(stage: ApplicationStage): boolean {
    const app = this.dragged();
    return app !== null && !stage.statuses.includes(app.status) && this.optionsInto(app, stage).length === 0;
  }

  dragStarted(app: JobApplication): void {
    this.choices.set(null);
    this.dragged.set(app);
  }

  /** Dropped on another stage: one allowed status there is moved to at once; between several, the user chooses. */
  dropped(event: CdkDragDrop<ApplicationStage, ApplicationStage, JobApplication>): void {
    if (event.previousContainer === event.container) return;
    const app = event.item.data;
    const options = this.optionsInto(app, event.container.data);
    if (options.length === 1) this.move.emit({ application: app, to: options[0] });
    else if (options.length > 1) this.choices.set({ id: app.id, options, stage: event.container.data });
  }

  toggleMoves(app: JobApplication): void {
    this.choices.set(this.choices()?.id === app.id ? null : { id: app.id, options: this.movesFrom(app), stage: null });
  }

  choose(app: JobApplication, to: string): void {
    this.choices.set(null);
    this.refocus.set(app.id);
    this.move.emit({ application: app, to });
  }

  close(app: JobApplication): void {
    this.choices.set(null);
    this.refocus.set(app.id);
  }

  prompt(choices: MoveChoices): string {
    return choices.stage ? `Which status in ${choices.stage.label}?` : 'Move to';
  }

  // The card is drawn again where it now stands; the keyboard goes on from its Move button there, or from its title
  // when it can move no further.
  private focusCard(id: string): void {
    const card = this.host.nativeElement.querySelector<HTMLElement>(`[data-application="${id}"]`);
    const moveButton = card?.querySelector<HTMLButtonElement>('.move-toggle');
    (moveButton && !moveButton.disabled ? moveButton : card?.querySelector<HTMLElement>('.title-link'))?.focus();
  }
}
