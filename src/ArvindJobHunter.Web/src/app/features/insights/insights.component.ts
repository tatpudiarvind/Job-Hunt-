import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { AnalyticsJob, AnalyticsReport, GroupFigures } from '../../core/models';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { statusLabel } from '../applications/status-label';
import { DateRange, RangePreset, barWidth, customRange, presetRange, rateText, tooFew } from './insights';

type RangeChoice = RangePreset | 'custom';
type GroupBy = 'bySource' | 'byRoleFamily' | 'byCountry' | 'byResume';

/** The most jobs listed under a figure. */
const LISTED = 50;

/**
 * Figures of the job search over a range of time, counted by the API from the records on this computer each time:
 * how far applications got, what came back, the groups they fall in, the reasons the user gave, the skills the
 * postings asked for, and a check of the moves against the audit log. Every figure opens to the jobs it counts.
 */
@Component({
  selector: 'app-insights',
  standalone: true,
  imports: [DatePipe, NgTemplateOutlet, FormsModule, RouterLink, ButtonModule, InputTextModule, ProgressBarModule, PageHeaderComponent, StatusChipComponent, LoadingSkeletonComponent],
  template: `
    <div class="page">
      <app-page-header eyebrow="Tracking" title="Insights" icon="insights"
        subtitle="Counted from the records on this computer each time you open this page. Nothing is estimated, stored or sent anywhere.">
        <div class="switch" role="group" aria-label="Jobs found in">
          @for (option of ranges; track option.value) {
            <button type="button" [attr.aria-pressed]="choice() === option.value" (click)="choose(option.value)">{{ option.label }}</button>
          }
        </div>
        <button pButton outlined type="button" [disabled]="busy()" (click)="load()"><span class="material-symbols-rounded" aria-hidden="true">refresh</span>Refresh</button>
      </app-page-header>

      @if (choice() === 'custom') {
        <form class="card custom" (ngSubmit)="applyCustom()" data-testid="custom-range">
          <div class="field"><label class="field-label" for="insights-from">First day</label><input pInputText id="insights-from" name="from" type="date" [(ngModel)]="customFrom" /></div>
          <div class="field"><label class="field-label" for="insights-to">Last day</label><input pInputText id="insights-to" name="to" type="date" [(ngModel)]="customTo" /></div>
          <button pButton type="submit" [disabled]="busy()">Show</button>
        </form>
      }

      @if (busy() && report()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded" aria-hidden="true">error</span><span>{{ error() }}</span></div> }

      @if (report(); as r) {
        <p class="range" data-testid="range">
          <strong>{{ r.jobsFound }} job{{ r.jobsFound === 1 ? '' : 's' }}</strong> found from {{ r.from | date:'mediumDate' }} to {{ lastDay(r) | date:'mediumDate' }}.
          A share is shown once it rests on {{ r.minimumForRate }} or more; below that you see the counts, marked too few to compare.
        </p>

        @if (r.jobsFound === 0) {
          <div class="card empty" data-testid="empty">
            <span class="material-symbols-rounded" aria-hidden="true">query_stats</span>
            <span>No job was found in this range. Choose a longer one, or find jobs on the <a routerLink="/jobs">Jobs page</a>.</span>
          </div>
        } @else {
          <section class="card" aria-labelledby="funnel-title">
            <h2 class="card-title" id="funnel-title"><span class="material-symbols-rounded" aria-hidden="true">filter_alt</span>How far applications got</h2>
            <p class="lead">Each stage counts the applications that got at least that far, wherever they stand now. The share is of the stage before.</p>
            <ol class="rows funnel">
              @for (stage of r.funnel; track stage.key) {
                <li [attr.data-stage]="stage.key">
                  <div class="figure-row">
                    <span class="name">{{ stage.label }}</span>
                    <span class="bar" aria-hidden="true"><span class="fill" [style.width.%]="width(stage.reached, r.jobsFound)"></span></span>
                    <span class="count">{{ stage.reached }}</span>
                    <span class="share">@if (stage.fromPrevious; as p) { {{ rate(p) }}@if (few(p)) {<span class="few"> (too few to compare)</span>} }</span>
                    <ng-container *ngTemplateOutlet="toggle; context: { key: 'funnel:' + stage.key, ids: stage.jobIds, name: stage.label }" />
                  </div>
                  <ng-container *ngTemplateOutlet="records; context: { key: 'funnel:' + stage.key, ids: stage.jobIds }" />
                </li>
              }
            </ol>
          </section>

          <div class="grid-2">
            <section class="card" aria-labelledby="answers-title">
              <h2 class="card-title" id="answers-title"><span class="material-symbols-rounded" aria-hidden="true">forum</span>What came back</h2>
              @if (r.responses.applied === 0) {
                <p class="muted" data-testid="none-applied">No application of this range was sent yet.</p>
              } @else {
                <ul class="rows answers" data-testid="answers">
                  <li><div class="figure-row plain"><span class="name">Applied</span><span class="value">{{ r.responses.applied }}</span></div></li>
                  <li><div class="figure-row plain"><span class="name">Answered</span><span class="value">{{ rate(r.responses.responses) }}@if (few(r.responses.responses)) {<span class="few"> (too few to compare)</span>}</span></div></li>
                  <li class="sub">
                    <div class="figure-row plain"><span class="name">A reply, an interview or an offer</span><span class="value">{{ r.responses.replies }}</span>
                      <ng-container *ngTemplateOutlet="toggle; context: { key: 'answers:replies', ids: r.responses.replyJobIds, name: 'the replies' }" /></div>
                    <ng-container *ngTemplateOutlet="records; context: { key: 'answers:replies', ids: r.responses.replyJobIds }" />
                  </li>
                  <li class="sub">
                    <div class="figure-row plain"><span class="name">A rejection, with nothing before it</span><span class="value">{{ r.responses.rejections }}</span>
                      <ng-container *ngTemplateOutlet="toggle; context: { key: 'answers:rejections', ids: r.responses.rejectionJobIds, name: 'the rejections' }" /></div>
                    <ng-container *ngTemplateOutlet="records; context: { key: 'answers:rejections', ids: r.responses.rejectionJobIds }" />
                  </li>
                  <li><div class="figure-row plain"><span class="name">Interviews</span><span class="value">{{ rate(r.responses.interviews) }}</span></div></li>
                  <li><div class="figure-row plain"><span class="name">Offers</span><span class="value">{{ rate(r.responses.offers) }}</span></div></li>
                </ul>
              }
            </section>

            <section class="card" aria-labelledby="rejections-title">
              <h2 class="card-title" id="rejections-title"><span class="material-symbols-rounded" aria-hidden="true">block</span>Where rejections came</h2>
              <p class="lead">The furthest stage each rejected application reached before it was rejected.</p>
              <ng-container *ngTemplateOutlet="counts; context: { prefix: 'rejected', items: r.rejectedAfter, none: 'No application of this range was rejected.' }" />
            </section>
          </div>

          <section class="card" aria-labelledby="groups-title">
            <div class="card-head">
              <h2 class="card-title" id="groups-title"><span class="material-symbols-rounded" aria-hidden="true">table_chart</span>By {{ group().label.toLowerCase() }}</h2>
              <div class="switch" role="group" aria-label="Group the jobs by">
                @for (option of groupOptions; track option.value) {
                  <button type="button" [attr.aria-pressed]="groupBy() === option.value" (click)="groupBy.set(option.value)">{{ option.label }}</button>
                }
              </div>
            </div>
            <div class="table-wrap">
              <table class="groups" data-testid="groups">
                <thead><tr>
                  <th scope="col">{{ group().column }}</th><th scope="col" class="num">Found</th><th scope="col" class="num">Applied</th>
                  <th scope="col" class="num">Answered</th><th scope="col" class="num">Interviews</th><th scope="col" class="num">Offers</th>
                  <th scope="col"><span class="visually-hidden">Jobs</span></th>
                </tr></thead>
                <tbody>
                  @for (g of groupsOf(r); track g.label) {
                    <tr>
                      <th scope="row">{{ g.label }}</th>
                      <td class="num">{{ g.found }}</td>
                      <td class="num">{{ g.applied }}</td>
                      <td class="num">{{ rate(g.responses) }}@if (few(g.responses)) {<span class="few"> (too few)</span>}</td>
                      <td class="num">{{ rate(g.interviews) }}@if (few(g.interviews)) {<span class="few"> (too few)</span>}</td>
                      <td class="num">{{ g.offers }}</td>
                      <td class="end"><ng-container *ngTemplateOutlet="toggle; context: { key: groupKey(g), ids: g.jobIds, name: g.label }" /></td>
                    </tr>
                    @if (isOpen(groupKey(g))) {
                      <tr class="records-row"><td colspan="7"><ng-container *ngTemplateOutlet="records; context: { key: groupKey(g), ids: g.jobIds }" /></td></tr>
                    }
                  }
                </tbody>
              </table>
            </div>
            <p class="foot">Answered and interviews are of the applications sent. A group with fewer than {{ r.minimumForRate }} sent shows the counts alone, marked too few.</p>
          </section>

          <div class="grid-2">
            <section class="card" aria-labelledby="dismissed-title">
              <h2 class="card-title" id="dismissed-title"><span class="material-symbols-rounded" aria-hidden="true">visibility_off</span>Why jobs were dismissed</h2>
              <ng-container *ngTemplateOutlet="counts; context: { prefix: 'dismissed', items: r.dismissalReasons, none: 'No job of this range was dismissed.' }" />
            </section>
            <section class="card" aria-labelledby="closed-title">
              <h2 class="card-title" id="closed-title"><span class="material-symbols-rounded" aria-hidden="true">sell</span>Why applications closed</h2>
              <ng-container *ngTemplateOutlet="counts; context: { prefix: 'closed', items: r.closingReasons, none: 'No application of this range closed.' }" />
            </section>
          </div>

          <section class="card" aria-labelledby="skills-title">
            <h2 class="card-title" id="skills-title"><span class="material-symbols-rounded" aria-hidden="true">psychology</span>Skills the postings asked for</h2>
            @let demand = r.skillDemand;
            @if (!demand.postings) {
              <p class="muted" data-testid="no-postings">No posting of this range is in your target countries and passes your sponsorship setting.</p>
            } @else {
              <p class="lead">From the {{ demand.postings }} posting(s) of this range in your target countries that pass your sponsorship setting. {{ demand.postingsMatchingResume }} of them name skills of which at least {{ demand.minimumSkillCoveragePercent }}% are among your verified skills.</p>
              <ul class="rows skills" data-testid="skills">
                @for (s of demand.skills.slice(0, 15); track s.skill) {
                  <li><div class="figure-row">
                    <span class="name">{{ s.skill }}</span>
                    <span class="bar" aria-hidden="true"><span class="fill" [style.width.%]="width(s.postings, demand.skills[0].postings)"></span></span>
                    <span class="count">{{ s.postings }}</span>
                    <span class="share">@if (demand.postings >= r.minimumForRate) { {{ s.percentOfPostings }}% of postings } @else { <span class="few">too few to compare</span> }</span>
                    <span class="chip" [class.success]="s.onResume">{{ s.onResume ? 'Verified' : 'Not in your verified skills' }}</span>
                  </div></li>
                }
              </ul>
            }
          </section>

          <section class="card" aria-labelledby="check-title">
            <h2 class="card-title" id="check-title"><span class="material-symbols-rounded" aria-hidden="true">rule</span>Checked against the audit log</h2>
            @let check = r.reconciliation;
            @if (!check.movesWithoutEventCount && !check.eventsWithoutMoveCount) {
              <p class="reconciled" data-testid="reconciled"><span class="material-symbols-rounded" aria-hidden="true">check_circle</span>
                All {{ check.moves }} moves of the {{ check.applications }} applications counted match the {{ check.events }} events of the audit log.</p>
            } @else {
              <div class="alert warn" data-testid="unreconciled"><span class="material-symbols-rounded" aria-hidden="true">warning</span>
                <span>{{ check.movesWithoutEventCount }} move(s) in the histories have no event in the audit log, and {{ check.eventsWithoutMoveCount }} event(s) no move.
                  A move made by an earlier version of the app, or data restored without its audit log, has no event. The figures above count the histories.</span></div>
              @if (check.movesWithoutEvent.length) {
                <h3 class="list-title">Moves without an event</h3>
                <ul class="mismatches">
                  @for (m of check.movesWithoutEvent; track $index) {
                    <li><a [routerLink]="['/jobs', m.jobId]">{{ titleOf(m.jobId) }}</a> moved from {{ statusText(m.from) }} to {{ statusText(m.to) }} on {{ m.at | date:'medium' }}</li>
                  }
                </ul>
              }
              @if (check.eventsWithoutMove.length) {
                <h3 class="list-title">Events without a move</h3>
                <ul class="mismatches">
                  @for (e of check.eventsWithoutMove; track e.eventId) {
                    <li><a [routerLink]="['/jobs', e.jobId]">{{ titleOf(e.jobId) }}</a>: a move to {{ statusText(e.to) }} on {{ e.at | date:'medium' }}</li>
                  }
                </ul>
              }
              @if (check.movesWithoutEventCount > check.movesWithoutEvent.length || check.eventsWithoutMoveCount > check.eventsWithoutMove.length) {
                <p class="foot">The latest {{ listed }} of each are listed.</p>
              }
            }
            @if (check.eventsOfApplicationsNoLongerStored) {
              <p class="foot" data-testid="deleted-events">The audit log also holds {{ check.eventsOfApplicationsNoLongerStored }} event(s) of applications deleted since. They are not counted.</p>
            }
          </section>
        }
      } @else if (!error()) {
        <app-loading-skeleton variant="dashboard" label="Counting" />
      }
    </div>

    <ng-template #toggle let-key="key" let-ids="ids" let-name="name">
      <button type="button" class="toggle" [disabled]="!ids.length" [attr.aria-expanded]="isOpen(key)" [attr.aria-controls]="isOpen(key) ? domId(key) : null"
        [attr.aria-label]="(isOpen(key) ? 'Hide the jobs of ' : 'Show the jobs of ') + name" (click)="toggleOpen(key)">
        Jobs<span class="material-symbols-rounded" aria-hidden="true">{{ isOpen(key) ? 'expand_less' : 'expand_more' }}</span>
      </button>
    </ng-template>

    <ng-template #records let-key="key" let-ids="ids">
      @if (isOpen(key)) {
        <ul class="records" [id]="domId(key)">
          @for (job of jobsOf(ids); track job.jobId) {
            <li><a [routerLink]="['/jobs', job.jobId]">{{ job.title }}</a><span class="muted"><span class="visually-hidden">, </span>{{ job.company }}</span><app-status-chip [status]="job.applicationStatus ?? job.status" /></li>
          }
          @if (ids.length > listed) { <li class="muted">and {{ ids.length - listed }} more</li> }
        </ul>
      }
    </ng-template>

    <ng-template #counts let-prefix="prefix" let-items="items" let-none="none">
      <ul class="rows" [attr.data-testid]="prefix">
        @for (item of items; track item.label) {
          <li>
            <div class="figure-row">
              <span class="name">{{ item.label }}</span>
              <span class="bar" aria-hidden="true"><span class="fill" [style.width.%]="width(item.count, items[0].count)"></span></span>
              <span class="count">{{ item.count }}</span>
              <ng-container *ngTemplateOutlet="toggle; context: { key: prefix + ':' + item.label, ids: item.jobIds, name: item.label }" />
            </div>
            <ng-container *ngTemplateOutlet="records; context: { key: prefix + ':' + item.label, ids: item.jobIds }" />
          </li>
        } @empty {
          <li class="muted">{{ none }}</li>
        }
      </ul>
    </ng-template>
  `,
  styles: [`
    .page { grid-template-columns: minmax(0, 1fr); }
    .switch { display: inline-flex; flex-wrap: wrap; border: 1px solid var(--ajh-border); border-radius: 10px; background: var(--ajh-surface); padding: 3px; gap: 2px; }
    .switch button {
      all: unset; padding: .4rem .7rem; border-radius: 7px; font-size: .88rem; font-weight: 500; color: var(--ajh-muted); cursor: pointer; white-space: nowrap;
    }
    .switch button:hover { color: var(--ajh-text); }
    .switch button[aria-pressed='true'] { background: var(--ajh-primary-soft); color: var(--ajh-primary); font-weight: 600; }
    .switch button:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 1px; }
    .custom { display: flex; flex-wrap: wrap; align-items: flex-end; gap: .75rem 1rem; padding: 1rem 1.25rem; }
    .custom .field { width: auto; flex: 0 1 12rem; }
    .range { max-width: 75ch; color: var(--ajh-muted); line-height: 1.55; }
    .range strong { color: var(--ajh-text); }
    .empty { justify-items: center; }
    .card-head { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: .75rem; margin-bottom: 1rem; }
    .card-head .card-title { margin-bottom: 0; }
    .lead { color: var(--ajh-muted); font-size: .88rem; line-height: 1.5; max-width: 75ch; margin: -.35rem 0 1rem; }
    .foot { color: var(--ajh-muted); font-size: .82rem; line-height: 1.5; margin-top: .85rem; max-width: 75ch; }
    .rows { list-style: none; margin: 0; padding: 0; display: grid; }
    .rows > li { border-top: 1px solid var(--ajh-border); padding: .55rem 0; }
    .rows > li:first-child { border-top: 0; padding-top: 0; }
    .rows > li.muted { font-size: .9rem; }
    .figure-row {
      display: grid; align-items: center; gap: .35rem .85rem;
      grid-template-columns: minmax(7rem, 11rem) minmax(4rem, 1fr) 3rem minmax(0, 14rem) auto;
      grid-template-areas: 'name bar count share action';
    }
    .figure-row.plain { grid-template-columns: minmax(0, 1fr) auto auto; grid-template-areas: 'name value action'; }
    .rows:not(.funnel):not(.skills) .figure-row:not(.plain) { grid-template-columns: minmax(7rem, 14rem) minmax(4rem, 1fr) 3rem auto; grid-template-areas: 'name bar count action'; }
    .name { grid-area: name; font-weight: 500; overflow-wrap: anywhere; }
    .bar { grid-area: bar; height: .6rem; border-radius: 999px; background: #e9edf3; overflow: hidden; }
    .fill { display: block; height: 100%; border-radius: inherit; background: var(--ajh-primary); }
    .count { grid-area: count; text-align: right; font-weight: 600; font-variant-numeric: tabular-nums; }
    .value { grid-area: value; font-weight: 600; font-variant-numeric: tabular-nums; text-align: right; }
    .share { grid-area: share; font-size: .85rem; color: var(--ajh-text); font-variant-numeric: tabular-nums; }
    .figure-row > .toggle, .figure-row > .chip { grid-area: action; justify-self: end; }
    .answers .sub .name { padding-left: 1rem; color: var(--ajh-muted); font-weight: 400; }
    .few { font-size: .78rem; color: var(--ajh-muted); white-space: nowrap; }
    .toggle {
      all: unset; display: inline-flex; align-items: center; gap: .1rem; padding: .25rem .4rem; border-radius: 6px;
      font-size: .85rem; font-weight: 600; color: var(--ajh-primary); cursor: pointer;
    }
    .toggle .material-symbols-rounded { font-size: 1.15rem; }
    .toggle:hover:not(:disabled) { background: var(--ajh-primary-soft); }
    .toggle:focus-visible { outline: 2px solid var(--ajh-primary); outline-offset: 1px; }
    .toggle:disabled { color: var(--ajh-muted); cursor: default; opacity: .6; }
    .records { list-style: none; margin: .55rem 0 .2rem; padding: .5rem .75rem; display: grid; gap: .1rem; background: var(--ajh-bg); border-radius: 10px; }
    .records li { display: flex; flex-wrap: wrap; align-items: center; gap: .2rem .6rem; padding: .3rem 0; font-size: .9rem; }
    .records li a { font-weight: 600; overflow-wrap: anywhere; }
    /* The reference of the visually hidden header text, so that it stays inside the frame that scrolls. */
    .table-wrap { overflow-x: auto; position: relative; }
    .groups { width: 100%; border-collapse: collapse; font-size: .9rem; }
    .groups th, .groups td { padding: .6rem .75rem; text-align: left; border-top: 1px solid var(--ajh-border); vertical-align: middle; }
    .groups thead th { border-top: 0; color: var(--ajh-muted); font-size: .76rem; font-weight: 600; text-transform: uppercase; letter-spacing: .04em; white-space: nowrap; }
    .groups tbody th { font-weight: 600; overflow-wrap: anywhere; min-width: 8rem; }
    .groups .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .groups .end { text-align: right; width: 1%; }
    .groups .records-row td { border-top: 0; padding-top: 0; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    .reconciled { display: flex; align-items: flex-start; gap: .5rem; line-height: 1.5; }
    .reconciled .material-symbols-rounded { color: var(--ajh-success); }
    .list-title { font-size: .9rem; margin: 1.1rem 0 .4rem; }
    .mismatches { margin: 0; padding-left: 1.2rem; display: grid; gap: .3rem; font-size: .9rem; line-height: 1.45; }
    @media (max-width: 720px) {
      .figure-row, .rows:not(.funnel):not(.skills) .figure-row:not(.plain) {
        grid-template-columns: minmax(0, 1fr) auto auto;
        grid-template-areas: 'name count action' 'bar bar bar' 'share share share';
      }
      .share:empty { display: none; }
      .skills .figure-row > .chip { grid-area: share; justify-self: start; }
      .skills .share { grid-area: action; }
    }
    /* Each row is a grid of its own, so the chip gets a column as wide in every row: its words differ in length. */
    @media (min-width: 721px) {
      .skills .figure-row { grid-template-columns: minmax(7rem, 11rem) minmax(4rem, 1fr) 3rem minmax(0, 14rem) 12rem; }
    }
  `]
})
export class InsightsComponent {
  private readonly api = inject(ApiService);
  readonly report = signal<AnalyticsReport | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly choice = signal<RangeChoice>('90');
  readonly groupBy = signal<GroupBy>('bySource');
  /** The figures opened to their jobs. */
  readonly open = signal<ReadonlySet<string>>(new Set());
  readonly listed = LISTED;
  readonly ranges: { value: RangeChoice; label: string }[] = [
    { value: '30', label: '30 days' }, { value: '90', label: '90 days' }, { value: '365', label: '12 months' }, { value: 'all', label: 'All' }, { value: 'custom', label: 'Custom' }
  ];
  readonly groupOptions: { value: GroupBy; label: string; column: string }[] = [
    { value: 'bySource', label: 'Source', column: 'Source' },
    { value: 'byRoleFamily', label: 'Role family', column: 'Role family' },
    { value: 'byCountry', label: 'Country', column: 'Country' },
    { value: 'byResume', label: 'Resume', column: 'Resume file' }
  ];
  readonly group = computed(() => this.groupOptions.find(option => option.value === this.groupBy())!);
  customFrom = '';
  customTo = '';
  private range: DateRange = presetRange('90', new Date());
  private readonly jobsById = computed(() => new Map((this.report()?.jobs ?? []).map(job => [job.jobId, job])));

  readonly rate = rateText;
  readonly few = tooFew;
  readonly width = barWidth;

  constructor() { void this.load(); }

  choose(choice: RangeChoice): void {
    this.choice.set(choice);
    if (choice === 'custom') {
      this.customFrom = toInput(this.range.from);
      this.customTo = toInput(new Date(this.range.to.getTime() - 1));
      return;
    }
    void this.load(presetRange(choice, new Date()));
  }

  applyCustom(): void {
    const range = customRange(this.customFrom, this.customTo);
    if (typeof range === 'string') { this.error.set(range); return; }
    void this.load(range);
  }

  async load(range: DateRange = this.range): Promise<void> {
    this.range = range;
    this.busy.set(true);
    this.error.set('');
    try {
      this.report.set(await this.api.analytics(range.from, range.to));
      this.open.set(new Set());
    } catch (e) {
      this.error.set(describeError(e));
    } finally {
      this.busy.set(false);
    }
  }

  groupsOf(report: AnalyticsReport): GroupFigures[] { return report[this.groupBy()]; }
  groupKey(group: GroupFigures): string { return `group:${this.groupBy()}:${group.label}`; }

  lastDay(report: AnalyticsReport): Date { return new Date(new Date(report.to).getTime() - 1); }

  isOpen(key: string): boolean { return this.open().has(key); }

  toggleOpen(key: string): void {
    const next = new Set(this.open());
    if (!next.delete(key)) next.add(key);
    this.open.set(next);
  }

  /** An id for the list of a figure, made of what an id may hold. */
  domId(key: string): string { return 'jobs-' + key.replace(/[^A-Za-z0-9_-]+/g, '-'); }

  jobsOf(ids: string[]): AnalyticsJob[] {
    return ids.slice(0, LISTED).map(id => this.jobsById().get(id)).filter((job): job is AnalyticsJob => !!job);
  }

  titleOf(jobId: string): string {
    const job = this.jobsById().get(jobId);
    return job ? `${job.title} · ${job.company}` : 'A job no longer stored';
  }

  statusText(status: string | null): string { return status ? statusLabel(status).toLowerCase() : 'nowhere'; }
}

function toInput(day: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${day.getFullYear()}-${pad(day.getMonth() + 1)}-${pad(day.getDate())}`;
}
