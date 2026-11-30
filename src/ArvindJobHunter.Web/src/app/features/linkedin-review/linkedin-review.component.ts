import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { ProgressBarModule } from 'primeng/progressbar';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { LinkedInReviewRequest, ProfileReview, ProfileReviewSummary, ProfileSuggestion, Settings, SuggestionStatus } from '../../core/models';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';
import { usesRemoteModel } from '../../shared/llm-notice.component';

const SECTION_LABELS: Record<string, string> = { HEADLINE: 'Headline', ABOUT: 'About', EXPERIENCE: 'Experience', SKILLS: 'Skills', FEATURED: 'Featured' };
const SECTIONS = ['HEADLINE', 'ABOUT', 'EXPERIENCE', 'SKILLS', 'FEATURED'];

interface LinkedInForm { headline: string; about: string; experience: string; skills: string; featured: string; targetRoles: string; }

function emptyForm(): LinkedInForm { return { headline: '', about: '', experience: '', skills: '', featured: '', targetRoles: '' }; }

/**
 * The LinkedIn review: the user pastes the sections or loads LinkedIn's own export, the app scores each section and
 * suggests changes. A suggestion that states something names the verified facts it rests on; anything else is a
 * question. The app never signs in to LinkedIn, reads it or changes it: the user copies what they choose.
 */
@Component({
  selector: 'app-linkedin-review',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TextareaModule, ProgressBarModule, FormsModule, RouterLink, DatePipe, PageHeaderComponent, LoadingSkeletonComponent],
  template: `
    <div class="page">
      <app-page-header title="LinkedIn review" icon="rate_review"
        subtitle="Scores each section of your LinkedIn profile and suggests changes that rest on your verified facts. You copy what you choose to LinkedIn yourself." />

      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }

      <div class="layout">
        <section class="card">
          <div class="card-title"><span class="material-symbols-rounded">edit_note</span>Your LinkedIn text</div>
          <p class="muted small privacy" data-testid="privacy">The app never signs in to LinkedIn, reads it or changes it. Paste your sections, or load the archive LinkedIn gives you under <i>Settings › Data privacy › Get a copy of your data</i>. The archive is read on this computer and not kept.</p>

          <div class="row export">
            <label class="file-button" [class.disabled]="busy()">
              <input type="file" accept=".zip" data-testid="export-file" [disabled]="busy()" (change)="loadExport($event)" />
              <span class="material-symbols-rounded">folder_zip</span>Load LinkedIn export (.zip)
            </label>
            @if (exportFileName()) { <span class="chip" data-testid="export-name">{{ exportFileName() }}</span> }
          </div>
          @if (exportNotes().length) {
            <div class="alert info" data-testid="export-notes">
              <span class="material-symbols-rounded">info</span>
              <ul class="plain">@for (note of exportNotes(); track $index) { <li>{{ note }}</li> }</ul>
            </div>
          }

          <form class="stack" (ngSubmit)="review()">
            <div class="field">
              <label class="field-label" for="li-headline">Headline</label>
              <input id="li-headline" pInputText name="headline" [(ngModel)]="form.headline" maxlength="1000" />
              <small class="field-hint" [class.over]="form.headline.length > 220">{{ form.headline.length }} / 220 characters LinkedIn allows</small>
            </div>
            <div class="field">
              <label class="field-label" for="li-about">About</label>
              <textarea id="li-about" pTextarea rows="6" name="about" [(ngModel)]="form.about" maxlength="10000"></textarea>
              <small class="field-hint" [class.over]="form.about.length > 2600">{{ form.about.length }} / 2,600 characters LinkedIn allows</small>
            </div>
            <div class="field">
              <label class="field-label" for="li-experience">Experience</label>
              <textarea id="li-experience" pTextarea rows="7" name="experience" [(ngModel)]="form.experience" maxlength="20000"></textarea>
            </div>
            <div class="field">
              <label class="field-label" for="li-skills">Skills</label>
              <textarea id="li-skills" pTextarea rows="3" name="skills" [(ngModel)]="form.skills"></textarea>
              <small class="field-hint">One per line, or separated by commas.</small>
            </div>
            <div class="field">
              <label class="field-label" for="li-featured">Featured</label>
              <textarea id="li-featured" pTextarea rows="3" name="featured" [(ngModel)]="form.featured" maxlength="4000"></textarea>
              <small class="field-hint">One item per line, with its web address.</small>
            </div>
            <div class="field">
              <label class="field-label" for="li-roles">Target roles</label>
              <input id="li-roles" pInputText name="roles" [(ngModel)]="form.targetRoles" [placeholder]="searchRoles().join(', ')" />
              <small class="field-hint">Separated by commas. Leave empty to use the roles of your job search@if (searchRoles().length) {: {{ searchRoles().join(', ') }}}.</small>
            </div>

            @if (settings(); as s) {
              @if (canDraft(s)) {
                <div class="choice">
                  <input id="li-ai" type="checkbox" data-testid="draft-with-ai" [checked]="draftWithAi()" [disabled]="busy()" (change)="draftWithAi.set(isChecked($event))" />
                  <label class="main" for="li-ai">
                    <b>Also ask {{ s.llmDisplayName }} to draft rewrites</b>
                    <span class="muted small" data-testid="ai-notice">Your LinkedIn text, your verified facts, your current role and your target roles are sent to {{ s.llmDisplayName }} ({{ s.llmModel }}). Every draft is checked against the verified facts it cites: one that states a number, a name, a technology or a title they do not state is shown as a question.</span>
                  </label>
                </div>
              } @else {
                <p class="muted small" data-testid="rules-only">Suggestions are drafted on this computer by fixed rules from your verified facts. Nothing is sent anywhere.</p>
              }
            }
            <div class="row end">
              <button pButton type="submit" data-testid="review" [disabled]="busy() || !hasText()"><span class="material-symbols-rounded">rate_review</span>Review my profile</button>
            </div>
          </form>
        </section>

        <div class="stack">
          @if (current(); as r) {
            <section class="card" data-testid="scores">
              <div class="row between">
                <div class="card-title no-mb"><span class="material-symbols-rounded">insights</span>Score</div>
                <span class="overall"><b data-testid="overall">{{ r.overallScore }}</b><span class="muted"> / 100</span></span>
              </div>
              <p class="muted small">Reviewed {{ r.createdAt | date:'medium' }}{{ r.origin === 'LINKEDIN_EXPORT' ? ' from ' + (r.originReference || 'LinkedIn’s export') : '' }}@if (r.targetRoles.length) { for {{ r.targetRoles.join(', ') }}}. Fixed rules, version {{ r.rulesVersion }}.</p>
              @for (n of r.notes; track $index) { <div class="alert info small"><span class="material-symbols-rounded">info</span><span>{{ n }}</span></div> }
              <ul class="scores">
                @for (s of r.scores; track s.section) {
                  <li>
                    <div class="row between"><b>{{ label(s.section) }}</b><span>{{ s.points }} / {{ s.maxPoints }}</span></div>
                    <div class="meter" aria-hidden="true"><span [style.width.%]="s.maxPoints ? s.points * 100 / s.maxPoints : 0"></span></div>
                    @if (s.findings.length) { <ul class="findings">@for (f of s.findings; track $index) { <li>{{ f }}</li> }</ul> }
                  </li>
                }
              </ul>
            </section>

            @for (section of sectionsWithSuggestions(); track section) {
              <section class="card" [attr.data-testid]="'suggestions-' + section">
                <div class="card-title"><span class="material-symbols-rounded">lightbulb</span>{{ label(section) }}</div>
                @for (s of suggestionsFor(section); track s.id) {
                  <div class="item suggestion" [class.decided]="s.status !== 'PROPOSED'" [attr.data-testid]="'suggestion-' + s.id">
                    <div class="row tags">
                      @if (s.kind === 'QUESTION') { <span class="chip warn">question</span> } @else { <span class="chip success">rests on verified facts</span> }
                      <span class="chip">{{ s.draftedBy === 'LLM' ? 'drafted by ' + (r.llmProvider || 'the AI provider') : 'fixed rules' }}</span>
                      @if (s.status === 'ACCEPTED') { <span class="chip primary">used</span> }
                      @if (s.status === 'DISMISSED') { <span class="chip">dismissed</span> }
                    </div>
                    @if (s.existing && s.kind === 'STATEMENT') { <div class="now small"><span class="muted">Now:</span> {{ s.existing }}</div> }
                    @if (s.kind === 'STATEMENT') {
                      <textarea pTextarea class="suggested" [attr.aria-label]="'Suggested ' + label(s.section) + ' text'" [rows]="rowsFor(s)" [ngModel]="textOf(s)" (ngModelChange)="edit(s, $event)"></textarea>
                    } @else {
                      <p class="question-text"><b>{{ s.suggested }}</b></p>
                    }
                    <p class="muted small reason">{{ s.reason }}</p>
                    @if (s.supportingFacts.length || s.supportingText.length) {
                      <div class="row support">
                        @for (f of s.supportingFacts; track f.id) {
                          @if (f.stillVerified) { <span class="chip success" data-testid="support">{{ f.name }}</span> }
                          @else { <span class="chip warn" data-testid="support-lost">{{ f.name || 'a deleted fact' }} · no longer verified</span> }
                        }
                        @for (t of s.supportingText; track $index) { <span class="muted small">{{ t }}</span> }
                      </div>
                    }
                    <div class="row end actions">
                      @if (s.kind === 'STATEMENT') {
                        <button pButton text type="button" [disabled]="busy()" (click)="copy(s)"><span class="material-symbols-rounded">content_copy</span>Copy</button>
                        @if (s.status !== 'ACCEPTED') { <button pButton outlined type="button" [disabled]="busy() || lostSupport(s)" (click)="decide(s, 'ACCEPTED')">I used this</button> }
                      } @else {
                        <a pButton text routerLink="/profile">Add a fact on the Profile page</a>
                      }
                      @if (s.status === 'PROPOSED') { <button pButton text type="button" severity="secondary" [disabled]="busy()" (click)="decide(s, 'DISMISSED')">Dismiss</button> }
                      @else { <button pButton text type="button" severity="secondary" [disabled]="busy()" (click)="decide(s, 'PROPOSED')">Undo</button> }
                    </div>
                  </div>
                }
              </section>
            }
          } @else if (!loaded()) {
            <app-loading-skeleton variant="list" [rows]="3" label="Loading reviews" />
          } @else {
            <section class="card empty-state" data-testid="no-review">
              <span class="material-symbols-rounded">rate_review</span>
              <p>Paste your LinkedIn sections and choose <b>Review my profile</b>. Each section gets a score with its reasons, and every suggested sentence shows the verified facts it rests on.</p>
            </section>
          }

          @if (history().length) {
            <section class="card" data-testid="history">
              <div class="card-title"><span class="material-symbols-rounded">history</span>Earlier reviews</div>
              @for (h of history(); track h.id) {
                <div class="item row between">
                  <button pButton text type="button" [disabled]="busy() || current()?.id === h.id" (click)="open(h.id)">
                    {{ h.createdAt | date:'medium' }} · {{ h.overallScore }} / 100
                  </button>
                  <span class="row">
                    <span class="muted small">{{ h.accepted }} of {{ h.suggestions }} used</span>
                    <button pButton text rounded severity="secondary" data-icon type="button" aria-label="Delete review" [disabled]="busy()" (click)="remove(h)"><span class="material-symbols-rounded">delete</span></button>
                  </span>
                </div>
              }
            </section>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .layout { display: grid; gap: 1.5rem; grid-template-columns: minmax(320px, 440px) 1fr; align-items: start; }
    .privacy { margin: 0 0 .75rem; max-width: 65ch; }
    .export { gap: .5rem; margin-bottom: .75rem; flex-wrap: wrap; }
    .file-button { position: relative; display: inline-flex; align-items: center; gap: .4rem; padding: .45rem .8rem; border: 1px solid var(--ajh-border); border-radius: 8px; cursor: pointer; font-weight: 600; color: var(--ajh-primary); background: var(--ajh-surface); }
    .file-button:hover { background: var(--ajh-primary-soft); }
    .file-button:focus-within { outline: 2px solid var(--ajh-primary); outline-offset: 2px; }
    .file-button.disabled { opacity: .6; cursor: default; }
    .file-button input { position: absolute; inset: 0; width: 100%; height: 100%; opacity: 0; cursor: pointer; }
    .field-hint.over { color: var(--ajh-danger); }
    .choice { display: grid; grid-template-columns: auto 1fr; gap: .75rem; align-items: start; }
    .choice input[type='checkbox'] { width: 1.1rem; height: 1.1rem; margin: .2rem 0 0; accent-color: var(--ajh-primary); cursor: pointer; }
    .choice .main { display: grid; gap: .3rem; cursor: pointer; }
    .no-mb { margin-bottom: 0; }
    .overall b { font-size: 1.6rem; }
    .scores { list-style: none; margin: .75rem 0 0; padding: 0; display: grid; gap: .9rem; }
    .meter { height: 6px; border-radius: 3px; background: var(--ajh-border); overflow: hidden; margin-top: .3rem; }
    .meter span { display: block; height: 100%; background: var(--ajh-primary); }
    .findings { margin: .4rem 0 0; padding-left: 1.1rem; display: grid; gap: .2rem; font-size: .875rem; color: var(--ajh-muted); }
    .suggestion { display: grid; gap: .5rem; }
    .suggestion.decided { opacity: .75; }
    .tags { flex-wrap: wrap; gap: .35rem; }
    .question-text, .reason { margin: 0; }
    .suggested { width: 100%; resize: vertical; field-sizing: content; min-height: 3.2rem; max-height: 24rem; }
    .now { overflow-wrap: anywhere; }
    .support { flex-wrap: wrap; gap: .35rem .5rem; }
    .actions { flex-wrap: wrap; gap: .25rem; }
    .plain { margin: 0; padding-left: 1.1rem; display: grid; gap: .25rem; }
    .empty-state { display: grid; justify-items: center; text-align: center; gap: .5rem; color: var(--ajh-muted); }
    .empty-state .material-symbols-rounded { font-size: 2rem; }
    .empty-state p { max-width: 52ch; margin: 0; }
    @media (max-width: 960px) { .layout { grid-template-columns: 1fr; } }
  `]
})
export class LinkedInReviewComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);

  readonly settings = signal<Settings | null>(null);
  readonly searchRoles = signal<string[]>([]);
  readonly history = signal<ProfileReviewSummary[]>([]);
  readonly current = signal<ProfileReview | null>(null);
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly error = signal('');
  readonly draftWithAi = signal(false);
  readonly exportFileName = signal<string | null>(null);
  readonly exportNotes = signal<string[]>([]);
  /** The user's own wording of a suggestion, by suggestion, while the review is open. Copy takes it. */
  private readonly edits = signal<ReadonlyMap<string, string>>(new Map());
  form: LinkedInForm = emptyForm();

  readonly sectionsWithSuggestions = computed(() => SECTIONS.filter(section => this.current()?.suggestions.some(s => s.section === section)));

  constructor() { void this.load(); }

  label(section: string): string { return SECTION_LABELS[section] ?? section; }
  suggestionsFor(section: string): ProfileSuggestion[] { return this.current()?.suggestions.filter(s => s.section === section) ?? []; }
  textOf(s: ProfileSuggestion): string { return this.edits().get(s.id) ?? s.suggested; }
  edit(s: ProfileSuggestion, text: string): void { this.edits.set(new Map(this.edits()).set(s.id, text)); }
  /** Enough rows for the text at a phone's width (about 35 characters a line), between 2 and 12. */
  rowsFor(s: ProfileSuggestion): number { return Math.min(12, Math.max(2, Math.ceil(this.textOf(s).length / 35) + 1)); }
  lostSupport(s: ProfileSuggestion): boolean { return s.supportingFacts.some(f => !f.stillVerified); }
  hasText(): boolean { return [this.form.headline, this.form.about, this.form.experience, this.form.skills, this.form.featured].some(text => text.trim().length > 0); }
  canDraft(s: Settings): boolean { return usesRemoteModel(s); }
  isChecked(event: Event): boolean { return (event.target as HTMLInputElement).checked; }

  async load(): Promise<void> {
    try {
      const [settings, preferences, history] = await Promise.all([
        this.api.settings(),
        this.api.jobSearchPreferences().catch(() => null),
        this.api.profileReviews()
      ]);
      this.settings.set(settings);
      this.searchRoles.set(preferences?.effective?.roleFamilies.map(family => family.name) ?? []);
      this.history.set(history);
      if (history.length) {
        const latest = await this.api.profileReview(history[0].id);
        this.show(latest);
        this.fill(latest);
      }
    }
    catch (e) { this.error.set(describeError(e)); }
    finally { this.loaded.set(true); }
  }

  async loadExport(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    await this.run(async () => {
      const read = await this.api.readLinkedInExport(file);
      this.form = { ...this.form, headline: read.headline ?? '', about: read.about ?? '', experience: read.experience ?? '', skills: read.skills ?? '', featured: read.featured ?? '' };
      this.exportFileName.set(read.fileName);
      this.exportNotes.set(read.notes);
      this.notify.success('LinkedIn export read. Check the sections, then review them.');
    });
  }

  async review(): Promise<void> {
    if (!this.hasText()) return;
    const settings = this.settings();
    const body: LinkedInReviewRequest = {
      headline: this.form.headline.trim() || null,
      about: this.form.about.trim() || null,
      experience: this.form.experience.trim() || null,
      skills: this.form.skills.trim() || null,
      featured: this.form.featured.trim() || null,
      targetRoles: this.form.targetRoles.split(',').map(role => role.trim()).filter(role => role.length > 0),
      // Only what the page offered can be sent: no provider, no checkbox, nothing sent.
      draftWithAi: this.draftWithAi() && !!settings && this.canDraft(settings),
      exportFileName: this.exportFileName()
    };
    await this.run(async () => {
      this.show(await this.api.reviewLinkedIn(body));
      this.history.set(await this.api.profileReviews());
    });
  }

  async open(id: string): Promise<void> {
    await this.run(async () => {
      const review = await this.api.profileReview(id);
      this.show(review);
      this.fill(review);
    });
  }

  async copy(s: ProfileSuggestion): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.textOf(s));
      this.notify.success('Copied. Paste it into LinkedIn yourself.');
    }
    catch { this.notify.error('The text could not be copied. Select it and copy it by hand.'); }
  }

  async decide(s: ProfileSuggestion, status: SuggestionStatus): Promise<void> {
    const review = this.current();
    if (!review) return;
    await this.run(async () => {
      this.current.set(await this.api.decideSuggestion(review.id, s.id, status));
      this.history.set(await this.api.profileReviews());
    });
  }

  async remove(h: ProfileReviewSummary): Promise<void> {
    if (!await this.notify.confirm({ title: 'Delete this review?', message: 'The review, its scores and its suggestions are removed. Your facts and your profile do not change.', confirmLabel: 'Delete', danger: true })) return;
    await this.run(async () => {
      await this.api.deleteProfileReview(h.id);
      if (this.current()?.id === h.id) this.current.set(null);
      this.history.set(await this.api.profileReviews());
    });
  }

  private show(review: ProfileReview): void {
    this.edits.set(new Map());
    this.current.set(review);
  }

  /** Puts the reviewed text back into the form, so that a change and a new review take a moment. */
  private fill(review: ProfileReview): void {
    const p = review.profile;
    this.form = { ...this.form, headline: p.headline ?? '', about: p.about ?? '', experience: p.experience ?? '', skills: p.skills.join('\n'), featured: p.featured ?? '' };
    this.exportFileName.set(review.origin === 'LINKEDIN_EXPORT' ? review.originReference : null);
    this.exportNotes.set([]);
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true); this.error.set('');
    try { await action(); } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }
}
