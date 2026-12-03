import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { SelectButtonModule } from 'primeng/selectbutton';
import { SelectModule } from 'primeng/select';
import { AccordionModule } from 'primeng/accordion';
import { PaginatorModule, PaginatorState } from 'primeng/paginator';
import { ApiService } from '../../core/api.service';
import { HttpErrorResponse } from '@angular/common/http';
import { BorderlinePosting, hasScore, Job, JobMatch, JobSourceStatus, noLongerListed, ReasonChoice, SkillDemandReport, SponsorshipMode, SponsorshipStatus } from '../../core/models';
import { describePrepared } from './prepared-result';
import { SPONSORSHIP_CAVEAT, SPONSORSHIP_MODES, SPONSORSHIP_STATUSES, SponsorshipDisplay, describeSponsorshipMode, passesSponsorshipSetting, sponsorshipDisplay, sponsorshipOf } from './sponsorship';
import { describeError } from '../../core/auth.interceptor';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { StatusChipComponent } from '../../shared/status-chip.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { LlmNoticeComponent } from '../../shared/llm-notice.component';
import { NotifyService } from '../../shared/notify.service';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { TooltipModule } from 'primeng/tooltip';
import { ProgressBarModule } from 'primeng/progressbar';

type Filter = 'ALL' | 'QUALIFIED' | 'DISCOVERED' | 'DISMISSED';
/** Which jobs to show by what they say about sponsorship: those the saved setting lets through, all of them, or one status. */
type SponsorshipFilter = 'SETTING' | 'ALL' | SponsorshipStatus;
/** The parts of a fit score that the list gives the reason of in words. The skills are shown as chips. */
const FIT_REASON_PARTS = ['ROLE', 'LOCATION', 'SPONSORSHIP'];

@Component({
  selector: 'app-jobs',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TextareaModule, TooltipModule, ProgressBarModule, FormsModule, RouterLink, DatePipe, SelectButtonModule, SelectModule, AccordionModule, PaginatorModule, PageHeaderComponent, StatusChipComponent, LoadingSkeletonComponent, LlmNoticeComponent],
  template: `
    <div class="page">
      <app-page-header eyebrow="Pipeline" title="Jobs" icon="work" subtitle="Every job you added or discovered, with what its posting says about visa sponsorship. Discover roles from supported public career sites, then review or start the approval-gated apply workflow.">
        <div class="row actions-header">
          <button pButton outlined [disabled]="busy()" (click)="discover()"><span class="material-symbols-rounded" aria-hidden="true">travel_explore</span>Discover jobs</button>
          <button pButton (click)="formOpen.set(!formOpen())"><span class="material-symbols-rounded">{{ formOpen() ? 'close' : 'add' }}</span>{{ formOpen() ? 'Close' : 'Add a job' }}</button>
        </div>
      </app-page-header>

      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) {
        <div class="alert error"><span class="material-symbols-rounded">error</span><span class="grow">{{ error() }}</span>
          @if (existingJobId(); as id) { <a pButton text [routerLink]="['/jobs', id]" data-testid="open-existing">Open it</a> }
        </div>
      }
      @if (discoverySummary()) { <div class="alert info"><span class="material-symbols-rounded">info</span><span>{{ discoverySummary() }}</span></div> }
      @if (discoveryNotes().length) {
        <div class="alert warn"><span class="material-symbols-rounded">policy</span><div>@for (note of discoveryNotes(); track note) { <div>{{ note }}</div> }</div></div>
      }
      <!-- How each source answered in the last discovery: a result is only as complete as the sources it rests on. -->
      @if (sourceStatuses().length) {
        <section class="card" data-testid="sources">
          <div class="card-title sources-title"><span class="material-symbols-rounded" aria-hidden="true">hub</span>Sources of this search<span class="grow"></span>
            <button pButton outlined size="small" type="button" data-testid="ask-again" [disabled]="busy()" (click)="discover(true)"><span class="material-symbols-rounded" aria-hidden="true">refresh</span>Ask the sources again</button>
          </div>
          <p class="muted small">Of the postings a source lists, those are kept whose title is close to one of your roles or that name one of your verified skills. Your countries, the sponsorship setting and the minimum skill match are applied after that.</p>
          <ul class="sources">
            @for (s of sourceStatuses(); track s.source) {
              <li data-testid="source">
                <div class="about">
                  <b>{{ s.source }}</b>
                  <span class="muted small" data-testid="source-numbers">{{ sourceNumbers(s) }}@if (s.fromMemory && s.readAt) { Not asked again: this is its answer from {{ s.readAt | date:'shortTime' }}.}</span>
                  @if (s.problems.length) {
                    <ul class="problems small" data-testid="source-problems">
                      @for (problem of s.problems; track $index) { <li>{{ problem }}</li> }
                      @if (s.problemCount > s.problems.length) { <li>and {{ s.problemCount - s.problems.length }} more</li> }
                    </ul>
                  }
                </div>
                <span class="chip {{ sourceDisplay(s).tone }}" data-testid="source-status">{{ sourceDisplay(s).label }}</span>
              </li>
            }
          </ul>
        </section>
      }
      <!-- Postings the last discovery found and did not import, because too few of the skills they name are verified skills. Shown, not stored. -->
      @if (borderline().length) {
        <section class="card" data-testid="borderline">
          <div class="card-title"><span class="material-symbols-rounded" aria-hidden="true">rule</span>Below your minimum skill match</div>
          <p class="muted small">{{ borderlineSummary() }} They were not imported and are not stored. Open one to read it, or put it into the form to add it yourself.</p>
          <ul class="borderline">
            @for (b of borderline(); track b.url) {
              <li>
                <div class="about">
                  <b>{{ b.title }}</b>
                  <span class="muted small">{{ b.company }}@if (b.location) { · {{ b.location }}} · {{ b.source }}</span>
                </div>
                <span class="chip" [class.warn]="b.skillCoveragePercent !== null" data-testid="borderline-share">{{ b.skillCoveragePercent === null ? 'Share not measurable' : b.skillCoveragePercent + '% of its skills' }}</span>
                <a pButton text [href]="b.url" target="_blank" rel="noopener noreferrer external">Open posting<span class="material-symbols-rounded" aria-hidden="true">open_in_new</span></a>
                <button pButton text type="button" data-testid="borderline-prefill" [disabled]="busy()" (click)="prefillFrom(b.url)">Put into the form</button>
              </li>
            }
          </ul>
        </section>
      }
      <app-llm-notice />

      @if (formOpen()) {
        <section class="card">
          <div class="card-title"><span class="material-symbols-rounded">post_add</span>New job</div>
          <div class="import row">
            <div class="field">
              <label class="field-label" for="f-importUrl">Import from URL</label>
              <span class="material-symbols-rounded field-prefix">link</span>
              <input id="f-importUrl" pInputText name="importUrl" [(ngModel)]="importUrl" placeholder="https://company.com/careers/role" />
            </div>
            <button pButton outlined type="button" [disabled]="busy() || !importUrl" (click)="importFromUrl()"><span class="material-symbols-rounded">download</span>Fetch &amp; prefill</button>
            <button pButton outlined type="button" [disabled]="busy() || !importUrl" (click)="openInBrowser()"><span class="material-symbols-rounded">open_in_browser</span>Open in browser</button>
            <button pButton outlined type="button" [disabled]="busy()" (click)="captureFromBrowser()"><span class="material-symbols-rounded">screen_share</span>Use page open in browser</button>
          </div>
          <details class="searches" (toggle)="loadSearches()">
            <summary>Saved searches</summary>
            <p class="muted small">Runs only when you click Run: the search opens in the visible browser, then "List jobs on page" reads that one page. Pick a job to preview it.</p>
            @for (s of searches(); track s.url; let i = $index) {
              <div class="row wrap">
                <span class="grow small"><b>{{ s.name }}</b> · {{ s.url }}</span>
                <button pButton text type="button" [disabled]="busy()" (click)="runSearch(s.url)">Run</button>
                <button pButton text type="button" [disabled]="busy()" (click)="removeSearch(i)">Remove</button>
              </div>
            }
            <div class="row wrap">
              <input pInputText name="searchName" [(ngModel)]="newSearch.name" placeholder="Name, e.g. .NET Berlin" />
              <input pInputText class="grow" name="searchUrl" [(ngModel)]="newSearch.url" placeholder="Search results URL" />
              <button pButton outlined type="button" [disabled]="busy() || !newSearch.name || !newSearch.url" (click)="addSearch()">Save search</button>
              <button pButton outlined type="button" [disabled]="busy()" (click)="listLinks()"><span class="material-symbols-rounded">list</span>List jobs on page</button>
            </div>
            @for (l of links(); track l.url) {
              <div class="row wrap"><span class="grow small">{{ l.text }}</span><button pButton text type="button" [disabled]="busy()" (click)="pickLink(l.url)">Preview</button></div>
            }
          </details>
          @if (warnings().length) {
            <div class="alert warn"><span class="material-symbols-rounded">info</span><div>@for (w of warnings(); track w) { <div>{{ w }}</div> }</div></div>
          }
          <form class="form" (ngSubmit)="create()">
            <div class="field"><label class="field-label" for="f-title">Title</label><input id="f-title" pInputText name="title" [(ngModel)]="form.title" required /></div>
            <div class="field"><label class="field-label" for="f-company">Company</label><input id="f-company" pInputText name="company" [(ngModel)]="form.company" required /></div>
            <div class="field"><label class="field-label" for="f-location">Location</label><input id="f-location" pInputText name="location" [(ngModel)]="form.location" /></div>
            <div class="field"><label class="field-label" for="f-source">Source</label><input id="f-source" pInputText name="source" [(ngModel)]="form.source" placeholder="Manual, LinkedIn, referral…" /></div>
            <div class="field"><label class="field-label" for="f-url">Posting URL</label><input id="f-url" pInputText name="url" [(ngModel)]="form.url" /></div>
            <div class="field"><label class="field-label" for="f-description">Job description</label><textarea id="f-description" pTextarea rows="10" name="description" [(ngModel)]="form.description" required></textarea></div>
            <div class="row end span">
              <button pButton text type="button" (click)="reset()">Clear</button>
              <button pButton type="submit" [disabled]="busy() || !form.title || !form.company || !form.description">Save job</button>
            </div>
          </form>
        </section>
      }

      @if (demand(); as d) {
        <section class="card">
          <p-accordion class="demand"><p-accordion-panel value="demand">
            <p-accordion-header>
              <span class="panel-title"><span class="material-symbols-rounded" aria-hidden="true">insights</span>&nbsp;Skills employers ask for</span>
              <span class="panel-desc" data-testid="demand-summary">{{ d.postingsMatchingResume }} of {{ d.postings }} posting(s) in scope name skills of which at least {{ d.minimumSkillCoveragePercent }}% are among your verified skills</span>
            </p-accordion-header><p-accordion-content>
            @if (!d.postings) {
              <p class="muted">No stored posting is in your target countries and passes your sponsorship setting yet. Run <b>Discover jobs</b> to collect some.</p>
            } @else {
              <p class="muted small">Counted from the {{ d.postings }} posting(s) stored here that are in your target countries and pass your sponsorship setting ({{ modeLabel(d.sponsorshipMode) }}), not market-wide data. Red skills are asked for but missing from your verified skills.</p>
              <div class="chips">
                @for (s of d.skills.slice(0, 25); track s.skill) {
                  <span class="chip" [class.have]="s.onResume" [class.gap]="!s.onResume" [pTooltip]="s.postings + ' posting(s)'">{{ s.skill }} · {{ s.percentOfPostings }}%</span>
                }
              </div>
              @for (c of d.countries; track c.country) {
                <div class="country"><b>{{ c.country }}</b> <span class="muted small">({{ c.postings }})</span>
                  @for (s of c.topSkills; track s.skill) { <span class="chip small" [class.have]="s.onResume" [class.gap]="!s.onResume">{{ s.skill }}</span> }
                </div>
              }
            }
          </p-accordion-content></p-accordion-panel></p-accordion>
        </section>
      }

      <section class="card">
        <div class="row between toolbar">
          <div class="search-box">
            <span class="material-symbols-rounded">search</span>
            <input pInputText aria-label="Search jobs" placeholder="Search title or company" [ngModel]="query()" (ngModelChange)="query.set($event); pageIndex.set(0)" />
          </div>
          <div class="toolbar-actions">
            <p-select class="sort" [options]="sortOptions" [ngModel]="sort()" (ngModelChange)="sort.set($event); pageIndex.set(0)" optionLabel="label" optionValue="value" appendTo="body" ariaLabel="Sort jobs" />
            <button pButton outlined [disabled]="busy() || !visible().length" pTooltip="Analyze every job in the current list" tooltipPosition="bottom" (click)="analyzeAll()"><span class="material-symbols-rounded">auto_awesome</span>{{ analyzeProgress() || 'Analyze all' }}</button>
          </div>
        </div>
        <div class="row between toolbar sub">
          <div class="toolbar-actions">
            <p-selectbutton [options]="filterOptions()" [ngModel]="filter()" (ngModelChange)="filter.set($event); pageIndex.set(0)" optionLabel="label" optionValue="value" [allowEmpty]="false" aria-label="Filter jobs" />
            <p-select class="sponsorship" inputId="sponsorship-filter" [options]="sponsorshipOptions()" [ngModel]="sponsorshipFilter()" (ngModelChange)="sponsorshipFilter.set($event); pageIndex.set(0)" optionLabel="label" optionValue="value" appendTo="body" ariaLabel="Filter by what the posting says about sponsorship" />
          </div>
          <span class="muted small">{{ visible().length }} result{{ visible().length === 1 ? '' : 's' }}</span>
        </div>
        <!-- A job is never missing without a word: what the sponsorship setting keeps out of this view is counted, with a way to see it. -->
        @if (hiddenBySetting(); as hidden) {
          <div class="alert info" data-testid="sponsorship-hidden" role="status"><span class="material-symbols-rounded" aria-hidden="true">filter_alt</span>
            <span>{{ hidden }} job{{ hidden === 1 ? ' is' : 's are' }} not shown because of your sponsorship setting ({{ modeLabel(sponsorshipMode()) }}: {{ modeMeaning(sponsorshipMode()) }}) You can change the setting in Settings.</span>
            <button pButton text type="button" data-testid="show-all-sponsorship" (click)="sponsorshipFilter.set('ALL'); pageIndex.set(0)">Show all</button>
          </div>
        }
        <p class="muted small caveat" data-testid="sponsorship-caveat">{{ caveat }}</p>

		<div class="list">
		  @for (j of paged(); track j.id) {
			<article class="list-card job" [class.dismissed]="j.status === 'DISMISSED'">
			  <div class="ring" [class.mid]="scoreOf(j) >= 40 && scoreOf(j) < 70" [class.low]="scoreOf(j) >= 0 && scoreOf(j) < 40" [class.none]="scoreOf(j) < 0" [style.--value]="scoreOf(j) < 0 ? 0 : scoreOf(j)" [pTooltip]="scoreTip(j)">
				<span>{{ scoreOf(j) < 0 ? noScore : scoreOf(j) + '%' }}</span>
			  </div>
			  <div class="body">
				<div class="head">
				  <a class="title ellipsis" [routerLink]="['/jobs', j.id]" [title]="j.title">{{ j.title }}</a>
				  <app-status-chip [status]="j.status" />
				  <span [class]="'chip ' + sponsorship(j).chip" data-testid="sponsorship-badge" [pTooltip]="sponsorshipTip(j)" tooltipPosition="bottom"><span class="material-symbols-rounded" aria-hidden="true">{{ sponsorship(j).icon }}</span>{{ sponsorship(j).label }}@if (j.sponsorship?.correction) { <span> · set by you</span> }</span>
				  @if (gone(j)) { <span class="chip warn" data-testid="no-longer-listed" [pTooltip]="'When ' + j.source + ' was last read, on ' + (j.lastCheckedAt | date:'mediumDate') + ', it no longer listed this posting. The role may be filled or the posting withdrawn.'" tooltipPosition="bottom"><span class="material-symbols-rounded" aria-hidden="true">event_busy</span>No longer listed</span> }
				</div>
				<div class="meta">
				  <span><span class="material-symbols-rounded">apartment</span>{{ j.company }}</span>
				  @if (j.location) {
					<span [pTooltip]="locations(j.location).length > 1 ? j.location : ''"><span class="material-symbols-rounded">location_on</span>{{ locations(j.location)[0] }}@if (locations(j.location).length > 1) { <span class="chip more">+{{ locations(j.location).length - 1 }}</span> }</span>
				  }
				  <span><span class="material-symbols-rounded">public</span>@if (j.url) { <a [href]="j.url" target="_blank" rel="noopener noreferrer">{{ j.source }}</a> } @else { {{ j.source }} }</span>
				  <span><span class="material-symbols-rounded">calendar_today</span>{{ j.createdAt | date:'mediumDate' }}</span>
				</div>
				@if (j.status === 'DISMISSED' && j.dismissal; as d) {
				  <p class="small dismissal" data-testid="dismissal-reason">Dismissed: {{ dismissalLabel(d.code) }}@if (d.note) { · {{ d.note }} }</p>
				}
				@if (j.match; as m) {
				  <div class="chips">
					@for (s of m.matchedSkills.slice(0, 4); track s) { <span class="chip success"><span class="material-symbols-rounded">check</span>{{ s }}</span> }
					@for (s of m.missingSkills.slice(0, 2); track s) { <span class="chip danger" pTooltip="Not covered by your verified skills">{{ s }}</span> }
					@if (m.matchedSkills.length + m.missingSkills.length > 6) { <span class="chip more">+{{ m.matchedSkills.length + m.missingSkills.length - 6 }} more</span> }
				  </div>
				  @if (fitReasons(m).length) { <p class="muted small fit-reasons" data-testid="fit-reasons">{{ fitReasons(m).join(' ') }}</p> }
				}
			  </div>
			  <div class="job-actions">
				@if (j.status !== 'DISMISSED') {
				  <button pButton size="small" [disabled]="busy()" (click)="apply(j)"><span class="material-symbols-rounded">send</span>Apply</button>
				  <button pButton size="small" outlined [disabled]="busy()" (click)="analyze(j)"><span class="material-symbols-rounded">auto_awesome</span>{{ j.analysis ? 'Re-analyze' : 'Analyze' }}</button>
				  <button pButton text rounded severity="secondary" data-icon pTooltip="Dismiss" aria-label="Dismiss" [disabled]="busy()" (click)="dismiss(j)"><span class="material-symbols-rounded">visibility_off</span></button>
				}
				<a pButton text rounded severity="secondary" data-icon pTooltip="Open details" aria-label="Open details" [routerLink]="['/jobs', j.id]"><span class="material-symbols-rounded">chevron_right</span></a>
			  </div>
			</article>
		  } @empty {
			@if (!loaded()) {
			  <app-loading-skeleton variant="table" [rows]="6" [columns]="6" label="Loading jobs" />
			} @else {
			  <div class="empty"><span class="material-symbols-rounded" aria-hidden="true">work_off</span>{{ jobs().length ? 'No jobs match this filter.' : 'No jobs yet — discover roles or add one manually.' }}</div>
			}
		  }
		</div>
		<p-paginator [totalRecords]="visible().length" [first]="pageIndex() * pageSize()" [rows]="pageSize()" [rowsPerPageOptions]="[10, 25, 50, 100]" (onPageChange)="onPage($event)" [showFirstLastIcon]="true" />
	  </section>
    </div>
  `,
  styles: [`
    .actions-header { gap: .5rem; flex-wrap: wrap; }
    .import { align-items: center; margin-bottom: 1rem; }
    .form { display: grid; gap: .5rem 1rem; grid-template-columns: 1fr 1fr; }
    .form .span { grid-column: 1 / -1; }
    .toolbar { margin-bottom: .75rem; gap: .75rem; flex-wrap: wrap; }
    .toolbar.sub { margin-bottom: 1.25rem; padding-bottom: 1rem; border-bottom: 1px solid #e5e7eb; }
    .toolbar-actions { display: flex; align-items: center; gap: .5rem; flex-wrap: wrap; }
    .toolbar .sort { width: 13rem; }
    .toolbar .sponsorship { width: 17rem; }
    .caveat { margin: -.5rem 0 1rem; }
    .sources-title { flex-wrap: wrap; margin-bottom: .5rem; }
    .sources { list-style: none; margin: .75rem 0 0; padding: 0; display: grid; }
    .sources > li { display: flex; flex-wrap: wrap; align-items: flex-start; gap: .35rem .75rem; padding: .6rem 0; border-top: 1px solid var(--ajh-border); }
    .sources .about { display: grid; gap: .15rem; flex: 1 1 16rem; min-width: 0; }
    .sources .problems { margin: .2rem 0 0; padding-left: 1.1rem; color: var(--ajh-text); overflow-wrap: anywhere; }
    .borderline { list-style: none; margin: .75rem 0 0; padding: 0; display: grid; }
    .borderline li { display: flex; flex-wrap: wrap; align-items: center; gap: .35rem .75rem; padding: .6rem 0; border-top: 1px solid var(--ajh-border); }
    .borderline .about { display: grid; gap: .15rem; flex: 1 1 16rem; min-width: 0; }
    @media (max-width: 640px) { .toolbar .search-box { max-width: none; flex-basis: 100%; } .toolbar .sort, .toolbar .sponsorship { flex: 1; width: auto; } }
    .job { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 1rem 1.25rem; align-items: center; }
    .job.dismissed { opacity: .65; }
    .job .dismissal { margin: 0; overflow-wrap: anywhere; }
    .job .body { display: grid; gap: .45rem; min-width: 0; }
    .job .head { display: flex; flex-wrap: wrap; align-items: center; gap: .35rem .75rem; min-width: 0; }
    .job .title { font-weight: 600; font-size: 1rem; color: var(--ajh-text); text-decoration: none; }
    .job .title:hover { color: var(--ajh-primary); text-decoration: underline; }
    .job .chip .material-symbols-rounded { font-size: .85rem; }
    .job-actions { display: flex; align-items: center; gap: .4rem; flex-wrap: nowrap; }
    p-paginator { display: block; margin-top: 1rem; }
    @media (max-width: 900px) {
      .job { grid-template-columns: auto minmax(0, 1fr); }
      .job-actions { grid-column: 1 / -1; justify-content: flex-end; flex-wrap: wrap; }
    }
    @media (max-width: 720px) { .form { grid-template-columns: 1fr; } }
  `]
})
export class JobsComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  readonly jobs = signal<Job[]>([]);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly analyzeProgress = signal('');
  readonly warnings = signal<string[]>([]);
  readonly discoveryNotes = signal<string[]>([]);
  readonly discoverySummary = signal('');
  /** The closest postings that the last discovery left out for their skill match, how many there were in all, and the minimum that decided. */
  readonly borderline = signal<BorderlinePosting[]>([]);
  private readonly belowSkillThreshold = signal(0);
  private readonly discoveryMinimum = signal(0);
  /** How each source answered in the last discovery. */
  readonly sourceStatuses = signal<JobSourceStatus[]>([]);
  /** The job that a posting the user tried to add is already, so that the error can lead to it. */
  readonly existingJobId = signal<string | null>(null);
  /** The reasons a job can be dismissed for, once read. */
  readonly dismissalChoices = signal<ReasonChoice[]>([]);

  /** Whether the posting was gone from its source when the source was last read in full. */
  gone(job: Job): boolean { return noLongerListed(job); }
  readonly demand = signal<SkillDemandReport | null>(null);
  readonly formOpen = signal(false);
  readonly query = signal('');
  readonly filter = signal<Filter>('ALL');
  readonly filterOptions = computed(() => [
    { label: `All (${this.jobs().length})`, value: 'ALL' },
    { label: 'Qualified', value: 'QUALIFIED' },
    { label: 'New', value: 'DISCOVERED' },
    { label: 'Dismissed', value: 'DISMISSED' }
  ]);
  readonly pageIndex = signal(0);
  readonly pageSize = signal(25);
  readonly sort = signal<'NEWEST' | 'SCORE'>('NEWEST');
  readonly sortOptions = [{ label: 'Newest first', value: 'NEWEST' }, { label: 'Highest fit score', value: 'SCORE' }];
  /** The saved sponsorship setting. Until it is known, relaxed: the setting of a new install. */
  readonly sponsorshipMode = signal<SponsorshipMode>('RELAXED');
  readonly sponsorshipFilter = signal<SponsorshipFilter>('SETTING');
  readonly sponsorshipOptions = computed(() => [
    { label: `My sponsorship setting (${this.modeLabel(this.sponsorshipMode()).toLowerCase()})`, value: 'SETTING' },
    { label: 'Any sponsorship status', value: 'ALL' },
    ...SPONSORSHIP_STATUSES.map(status => ({ label: sponsorshipDisplay(status).label, value: status }))
  ]);
  readonly caveat = SPONSORSHIP_CAVEAT;
  /**
   * Why a job has its score, in a line: what its title, its place and its posting's words on sponsorship came to.
   * The skills stand beside it as chips. A score from an earlier version has no such reasons.
   */
  fitReasons(match: JobMatch): string[] {
    return (match.fit?.components ?? []).filter(part => FIT_REASON_PARTS.includes(part.key) && part.points !== null).map(part => part.detail);
  }

  /** What stands in place of a score that is not there. */
  readonly noScore = '\u2014';

  /** The score of a job, or -1 when it has none: it was not analysed, or nothing of it could be evaluated. */
  scoreOf(job: Job): number { return hasScore(job.match) ? job.match.score : -1; }

  scoreTip(job: Job): string {
    if (!job.match) return 'Not analyzed yet';
    const fit = job.match.fit;
    if (!fit) return 'Score from an earlier version of the app. How it was worked out is not recorded; the job page can work it out again by fixed rules.';
    return fit.evaluatedWeight > 0 ? `Fit score, worked out by fixed rules from ${fit.evaluatedWeight} of 100 points. The job page shows how.` : 'Nothing could be evaluated, so there is no score.';
  }

  /** The jobs that match the search and the status filter, before the sponsorship filter. */
  private readonly matching = computed(() => {
    const q = this.query().trim().toLowerCase();
    const f = this.filter();
    return this.jobs().filter(j =>
      (f === 'ALL' ? j.status !== 'DISMISSED' : f === 'QUALIFIED' ? j.status === 'QUALIFIED' : j.status === f) &&
      (!q || j.title.toLowerCase().includes(q) || j.company.toLowerCase().includes(q)));
  });
  readonly visible = computed(() => {
    const s = this.sort();
    const newest = (a: Job, b: Job) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
    return this.matching().filter(j => this.passesSponsorshipFilter(j))
      .sort((a, b) => s === 'SCORE' ? (this.scoreOf(b) - this.scoreOf(a)) || newest(a, b) : newest(a, b));
  });
  /** How many jobs the saved setting keeps out of the view. Shown, so that no job is missing without a word. */
  readonly hiddenBySetting = computed(() => this.sponsorshipFilter() === 'SETTING' ? this.matching().length - this.visible().length : 0);
  readonly paged = computed(() => {
    const start = this.pageIndex() * this.pageSize();
    return this.visible().slice(start, start + this.pageSize());
  });
  importUrl = '';
  form = { title: '', company: '', location: '', source: 'Manual', url: '', description: '' };

  constructor() { void this.load(); }

  async load(): Promise<void> {
    // The list is filtered by the saved sponsorship setting, so the two are read together and shown together. Shown
    // as soon as the jobs arrive, the list would first be filtered by a setting that may not be the user's.
    const [jobs, preferences] = await Promise.allSettled([this.api.jobs(), this.api.jobSearchPreferences()]);
    // When the setting cannot be read, the setting of a new install applies.
    this.sponsorshipMode.set(preferences.status === 'fulfilled' ? preferences.value.sponsorshipMode ?? 'RELAXED' : 'RELAXED');
    if (jobs.status === 'fulfilled') this.jobs.set(jobs.value); else this.error.set(describeError(jobs.reason));
    this.loaded.set(true);
    // A dismissed job shows the reason the user gave, in the words of the list.
    if (this.jobs().some(job => job.dismissal)) void this.readDismissalChoices();
    try { this.demand.set(await this.api.skillDemand()); } catch { this.demand.set(null); }
  }

  sponsorship(job: Job): SponsorshipDisplay { return sponsorshipDisplay(sponsorshipOf(job)); }

  /** The sentence the status rests on, or, for a status the user set, what the posting was read as. */
  sponsorshipTip(job: Job): string {
    const evidence = job.sponsorship;
    if (!evidence) return sponsorshipDisplay('UNKNOWN').meaning;
    if (evidence.correction) return `You set this status. The posting was read as: ${sponsorshipDisplay(evidence.correction.readFromPosting).label.toLowerCase()}.`;
    return evidence.snippet ? `“${evidence.snippet}”` : sponsorshipDisplay(evidence.status).meaning;
  }

  modeLabel(mode: SponsorshipMode): string { return SPONSORSHIP_MODES.find(m => m.value === mode)?.label ?? mode; }
  modeMeaning(mode: SponsorshipMode): string { return describeSponsorshipMode(mode); }

  private passesSponsorshipFilter(job: Job): boolean {
    const filter = this.sponsorshipFilter();
    if (filter === 'ALL') return true;
    const status = sponsorshipOf(job);
    return filter === 'SETTING' ? passesSponsorshipSetting(this.sponsorshipMode(), status) : status === filter;
  }

  onPage(event: PaginatorState): void { this.pageIndex.set(event.page ?? 0); this.pageSize.set(event.rows ?? this.pageSize()); }

  private readonly locationCache = new Map<string, string[]>();
  locations(value: string): string[] {
    let parts = this.locationCache.get(value);
    if (!parts) {
      parts = value.split(/\s*[;|]\s*/).map(p => p.trim()).filter(Boolean);
      if (!parts.length) parts = [value];
      this.locationCache.set(value, parts);
    }
    return parts;
  }

  reset(): void { this.form = { title: '', company: '', location: '', source: 'Manual', url: '', description: '' }; this.warnings.set([]); this.importUrl = ''; }

  /** The label and the colour of a source's status. One that was not asked says why, or was switched off by the user. */
  sourceDisplay(status: JobSourceStatus): { label: string; tone: string } {
    switch (status.status) {
      case 'OK': return { label: 'Read', tone: 'success' };
      case 'PARTIAL': return { label: 'Read in part', tone: 'warn' };
      case 'FAILED': return { label: 'Not read', tone: 'danger' };
      default: return { label: status.problemCount > 0 ? 'Not asked' : 'Switched off', tone: '' };
    }
  }

  /** What a source was asked and what it gave, in a sentence. */
  sourceNumbers(status: JobSourceStatus): string {
    if (status.status === 'DISABLED') return status.problemCount > 0 ? 'It was not asked.' : 'Switched off in Settings, so it was not asked.';
    const answered = `${status.answered} of ${status.asked} request(s) answered.`;
    return status.status === 'FAILED' ? answered : `${answered} ${status.postingsRead} posting(s) listed, ${status.postingsKept} kept.`;
  }

  /** `askAgain` asks every source anew, also one whose answer to the same search is a few minutes old. */
  discover(askAgain = false): Promise<void> {
    return this.run(async () => {
      const result = askAgain ? await this.api.discoverJobs(20, true) : await this.api.discoverJobs(20);
      this.discoveryNotes.set(result.notes);
      const statuses = result.sourceStatuses ?? [];
      this.sourceStatuses.set(statuses);
      this.borderline.set(result.borderline ?? []);
      this.belowSkillThreshold.set(result.belowSkillThreshold ?? 0);
      this.discoveryMinimum.set(result.minimumSkillCoveragePercent);
      // A run that read no source found nothing. It does not say that it found no posting: the notes say why nothing was read.
      if (!result.sources.length) {
        this.discoverySummary.set('');
        if (statuses.some(s => s.status === 'FAILED')) this.notify.error('No source could be read, so this search found nothing. The notes say why.');
        else this.notify.info('No source was asked, so this search found nothing. The notes say why.');
        return;
      }
      // The numbers are the run's own: the minimum skill match is the user's setting, not a fixed 60%.
      // Named are the sources that gave postings. One that was read in part, or not at all, leaves postings out, and the summary says so.
      const incomplete = statuses.some(s => s.status === 'FAILED' || s.status === 'PARTIAL');
      this.discoverySummary.set(`Found ${result.jobs.length} posting(s) in scope with at least ${result.minimumSkillCoveragePercent}% of their skills among your verified skills, from ${result.sources.join(', ')}. Sponsorship setting: ${this.modeLabel(result.sponsorshipMode ?? this.sponsorshipMode()).toLowerCase()}. Imported ${result.imported}, updated ${result.updated}, skipped ${result.skipped}.`
        + (incomplete ? ' Not every source was read in full, so postings may be missing: see "Sources of this search".' : ''));
      const done = result.imported > 0 ? `Imported ${result.imported} role(s).` : 'Discovery finished.';
      if (incomplete) this.notify.info(`${done} Not every source was read in full.`);
      else this.notify.success(done);
    });
  }

  importFromUrl(): Promise<void> {
    return this.run(async () => {
      const draft = await this.api.previewJobImport(this.importUrl);
      this.form = { title: draft.title ?? '', company: draft.company ?? '', location: draft.location ?? '', source: draft.source, url: draft.url, description: draft.description };
      this.warnings.set(draft.warnings);
      this.notify.info('Prefilled from the page. Review and save.');
    }, false);
  }

  openInBrowser(): Promise<void> {
    return this.run(async () => { await this.api.openInBrowser(this.importUrl); this.notify.info('Opened in the browser window. Sign in if needed, then use "Use page open in browser".'); }, false);
  }

  readonly searches = signal<{ name: string; url: string }[]>([]);
  readonly links = signal<{ text: string; url: string }[]>([]);
  newSearch = { name: '', url: '' };
  private searchesLoaded = false;

  loadSearches(): void {
    if (this.searchesLoaded) return;
    this.searchesLoaded = true;
    this.api.savedSearches().then(s => this.searches.set(s)).catch(e => this.error.set(describeError(e)));
  }

  addSearch(): Promise<void> {
    return this.run(async () => {
      this.searches.set(await this.api.saveSearches([...this.searches(), { name: this.newSearch.name.trim(), url: this.newSearch.url.trim() }]));
      this.newSearch = { name: '', url: '' };
      this.notify.success('Search saved.');
    }, false);
  }

  removeSearch(index: number): Promise<void> {
    return this.run(async () => { this.searches.set(await this.api.saveSearches(this.searches().filter((_, i) => i !== index))); }, false);
  }

  runSearch(url: string): Promise<void> {
    return this.run(async () => { await this.api.openInBrowser(url); this.links.set([]); this.notify.info('Search opened in the browser window. When results show, click "List jobs on page".'); }, false);
  }

  listLinks(): Promise<void> {
    return this.run(async () => {
      const page = await this.api.browserLinks();
      this.links.set(page.links);
      this.notify.info(page.links.length ? `Found ${page.links.length} job link(s) on the page.` : 'No job links found on this page.');
    }, false);
  }

  pickLink(url: string): Promise<void> { this.importUrl = url; return this.importFromUrl(); }

  /** How many postings were below the minimum, and how many of them are listed. */
  borderlineSummary(): string {
    const shown = this.borderline().length;
    const all = Math.max(this.belowSkillThreshold(), shown);
    return `${all} posting(s) in scope were below ${this.discoveryMinimum()}%${all > shown ? `; the ${shown} closest are listed` : ''}.`;
  }

  /** Reads a posting that discovery left out into the New job form. Nothing is saved until the user saves the form. */
  prefillFrom(url: string): Promise<void> { this.formOpen.set(true); return this.pickLink(url); }

  captureFromBrowser(): Promise<void> {
    return this.run(async () => {
      const draft = await this.api.captureJobFromBrowser();
      this.form = { title: draft.title ?? '', company: draft.company ?? '', location: draft.location ?? '', source: draft.source, url: draft.url, description: draft.description };
      this.warnings.set(draft.warnings);
      this.notify.info('Prefilled from the browser page. Review and save.');
    }, false);
  }

  create(): Promise<void> {
    return this.run(async () => {
      let job: Job;
      try {
        job = await this.api.createJob({ title: this.form.title, company: this.form.company, location: this.form.location || null, source: this.form.source || null, url: this.form.url || null, description: this.form.description });
      } catch (e) {
        // A posting is one job: the API names the one that has this address already.
        if (e instanceof HttpErrorResponse && e.status === 409 && typeof e.error?.existingJobId === 'string') this.existingJobId.set(e.error.existingJobId);
        throw e;
      }
      this.reset(); this.formOpen.set(false);
      // A job that was just added must not seem to have vanished: when the sponsorship filter keeps it out of the view, say so.
      this.notify.success(this.passesSponsorshipFilter(job)
        ? 'Job saved.'
        : `Job saved. It is not in this view: its posting reads “${sponsorshipDisplay(sponsorshipOf(job)).label.toLowerCase()}”, which the sponsorship filter keeps out. Choose “Any sponsorship status” to see it.`);
    });
  }

  analyze(j: Job): Promise<void> { return this.run(async () => { await this.api.analyzeJob(j.id); this.notify.success(`Analyzed ${j.title}.`); }); }
  analyzeAll(): Promise<void> {
    const list = this.visible();
    return this.run(async () => {
      let failed = 0;
      try {
        for (let i = 0; i < list.length; i++) {
          this.analyzeProgress.set(`Analyzing ${i + 1}/${list.length}`);
          try { await this.api.analyzeJob(list[i].id); } catch { failed++; }
        }
      } finally { this.analyzeProgress.set(''); }
      if (failed) this.notify.error(`Analyzed ${list.length - failed} job(s); ${failed} failed.`);
      else this.notify.success(`Analyzed ${list.length} job(s).`);
    });
  }
  apply(j: Job): Promise<void> {
    return this.run(async () => {
      if (!j.analysis) await this.api.analyzeJob(j.id);
      const result = await this.api.prepareJob(j.id);
      this.notify.info(describePrepared(result));
    });
  }
  async dismiss(j: Job): Promise<void> {
    const answer = await this.notify.chooseReason({
      title: 'Dismiss job?', icon: 'visibility_off', confirmLabel: 'Dismiss', choices: await this.readDismissalChoices(),
      message: `${j.title} at ${j.company} will be hidden from the active list.`
    });
    if (!answer) return;
    await this.run(() => this.api.dismissJob(j.id, answer).then(() => undefined));
  }

  /** The words of a reason a job was dismissed for; the code itself until the list is read, or once it no longer has it. */
  dismissalLabel(code: string): string { return this.dismissalChoices().find(choice => choice.code === code)?.label ?? code; }

  /** The reasons a job can be dismissed for, read when first needed. Without them a job is dismissed with no reason. */
  private async readDismissalChoices(): Promise<ReasonChoice[]> {
    if (!this.dismissalChoices().length) {
      try { this.dismissalChoices.set(await this.api.dismissalReasons()); } catch { /* the dialog then only asks to confirm */ }
    }
    return this.dismissalChoices();
  }

  private async run(action: () => Promise<void>, reload = true): Promise<void> {
    this.busy.set(true); this.error.set(''); this.existingJobId.set(null);
    try { await action(); if (reload) await this.load(); } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }
}
