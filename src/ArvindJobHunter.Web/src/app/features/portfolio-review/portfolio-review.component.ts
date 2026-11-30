import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { ProgressBarModule } from 'primeng/progressbar';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { PortfolioReview, PortfolioReviewSummary, RepositoryReview, SkillEvidence, SkillProposal } from '../../core/models';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';

/**
 * The review of public GitHub repositories: a scorecard of each by fixed rules, the order to pin them in, and the
 * skills the code shows. A skill becomes a fact only when the user adds it, and that fact is unverified.
 */
@Component({
  selector: 'app-portfolio-review',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TextareaModule, ProgressBarModule, FormsModule, RouterLink, DatePipe, PageHeaderComponent, LoadingSkeletonComponent],
  template: `
    <div class="page">
      <app-page-header title="GitHub review" icon="code_blocks"
        subtitle="Scores your public repositories by what their files show, and proposes the skills your code evidences. A skill becomes a fact only when you add it, and stays unverified until you verify it." />

      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }

      <div class="layout">
        <section class="card">
          <div class="card-title"><span class="material-symbols-rounded">travel_explore</span>Repositories to review</div>
          <p class="muted small notice" data-testid="github-notice">Public data is read from GitHub's API (api.github.com) without signing in, and nothing is changed on GitHub. Without signing in GitHub allows 60 requests an hour from your address; a review of six repositories takes about 25.</p>
          <form class="stack" (ngSubmit)="review()">
            <div class="field">
              <label class="field-label" for="gh-user">GitHub account</label>
              <input id="gh-user" pInputText name="username" [(ngModel)]="username" placeholder="e.g. asha-verma" maxlength="39" autocomplete="off" />
              <small class="field-hint">Its six most recently changed public repositories of your own are read.</small>
            </div>
            <div class="field">
              <label class="field-label" for="gh-repos">Repositories <span class="muted">(optional)</span></label>
              <textarea id="gh-repos" pTextarea rows="3" name="repositories" [(ngModel)]="repositories" placeholder="owner/name or https://github.com/owner/name"></textarea>
              <small class="field-hint">One per line. These are read first.</small>
            </div>
            <div class="row end">
              <button pButton type="submit" data-testid="review" [disabled]="busy() || !canReview()"><span class="material-symbols-rounded">travel_explore</span>Review repositories</button>
            </div>
          </form>
        </section>

        <div class="stack">
          @if (current(); as r) {
            @for (n of r.notes; track $index) { <div class="alert info"><span class="material-symbols-rounded">info</span><span>{{ n }}</span></div> }

            <section class="card" data-testid="skills">
              <div class="card-title"><span class="material-symbols-rounded">psychology</span>Skills your code shows</div>
              <p class="muted small">Read from the languages GitHub counts and the names of files, never from what a README says. Owning a repository does not show that you wrote all of it: add a skill only if it is yours, then verify it on the Profile page.</p>
              @for (s of r.skills; track s.id) {
                <div class="item skill" [attr.data-testid]="'skill-' + s.id">
                  <div class="row between">
                    <b>{{ s.name }}</b>
                    @switch (s.status) {
                      @case ('PROPOSED') { <button pButton outlined type="button" [disabled]="busy()" (click)="add(s)">Add as unverified fact</button> }
                      @case ('ADDED') { <a pButton text routerLink="/profile" [queryParams]="{ filter: 'review' }">Added, unverified · Review it</a> }
                      @case ('ON_PROFILE') { <a pButton text routerLink="/profile" [queryParams]="{ filter: 'review' }">On your profile, unverified · Review it</a> }
                      @case ('VERIFIED') { <span class="chip success">verified fact</span> }
                    }
                  </div>
                  <ul class="evidence">
                    @for (e of s.evidence; track $index) {
                      <li><a [href]="evidenceLink(r, e)" target="_blank" rel="noopener noreferrer">{{ e.repository }}</a> · {{ e.what }}</li>
                    }
                  </ul>
                </div>
              } @empty {
                <div class="empty"><span class="material-symbols-rounded">search_off</span>No skill could be read from these repositories.</div>
              }
            </section>

            @if (r.pinOrder.length) {
              <section class="card" data-testid="pin-order">
                <div class="card-title"><span class="material-symbols-rounded">keep</span>Pin these first</div>
                <p class="muted small">Your own, active repositories that could be checked in full, the best scorecard first. Pinned repositories are what visitors see first on your GitHub profile.</p>
                <ol class="pins">@for (name of r.pinOrder; track name) { <li>{{ name }}</li> }</ol>
              </section>
            }

            @for (repo of r.repositories; track repo.fullName) {
              <section class="card repo" [attr.data-testid]="'repo-' + repo.fullName">
                <div class="row between">
                  <div class="card-title no-mb"><span class="material-symbols-rounded">folder_code</span><a [href]="repo.url" target="_blank" rel="noopener noreferrer">{{ repo.fullName }}</a></div>
                  <span class="score"><b>{{ repo.score }}</b><span class="muted"> / 100</span>
                    @if (notChecked(repo); as missing) { <span class="muted small partial" data-testid="partial-score">from {{ repo.checks.length - missing }} of {{ repo.checks.length }} checks</span> }
                  </span>
                </div>
                @if (repo.description) { <p class="description">{{ repo.description }}</p> }
                <div class="row tags">
                  @if (repo.isFork) { <span class="chip warn">fork</span> }
                  @if (repo.isArchived) { <span class="chip">archived</span> }
                  @for (l of repo.languages; track l.language) { <span class="chip">{{ l.language }} {{ l.percent }}%</span> }
                </div>
                <ul class="checks">
                  @for (c of repo.checks; track c.key) {
                    <li [class.passed]="c.passed === true" [class.unknown]="c.passed === null">
                      <span class="material-symbols-rounded" [attr.aria-label]="c.passed === null ? 'not checked' : c.passed ? 'met' : 'not met'">{{ c.passed === null ? 'help' : c.passed ? 'check_circle' : 'radio_button_unchecked' }}</span>
                      <span>{{ c.label }}@if (c.passed === null) { <span class="muted"> · not checked</span> } @else if (c.evidence) { <span class="muted"> · {{ c.evidence }}</span>}</span>
                    </li>
                  }
                </ul>
                @if (repo.gaps.length) {
                  <div class="gaps"><b class="small">To improve</b><ul class="plain">@for (g of repo.gaps; track $index) { <li>{{ g }}</li> }</ul></div>
                }
              </section>
            }
          } @else if (!loaded()) {
            <app-loading-skeleton variant="list" [rows]="3" label="Loading reviews" />
          } @else {
            <section class="card empty-state" data-testid="no-review">
              <span class="material-symbols-rounded">code_blocks</span>
              <p>Enter your GitHub account and choose <b>Review repositories</b>. Each repository gets a scorecard with the files that show each point, and you choose which skills to add.</p>
            </section>
          }

          @if (history().length) {
            <section class="card" data-testid="history">
              <div class="card-title"><span class="material-symbols-rounded">history</span>Earlier reviews</div>
              @for (h of history(); track h.id) {
                <div class="item row between">
                  <button pButton text type="button" [disabled]="busy() || current()?.id === h.id" (click)="open(h.id)">
                    {{ h.createdAt | date:'medium' }} · {{ h.username || 'named repositories' }} · {{ h.repositories }} repositories
                  </button>
                  <button pButton text rounded severity="secondary" data-icon type="button" aria-label="Delete review" [disabled]="busy()" (click)="remove(h)"><span class="material-symbols-rounded">delete</span></button>
                </div>
              }
            </section>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .layout { display: grid; gap: 1.5rem; grid-template-columns: minmax(300px, 400px) 1fr; align-items: start; }
    .notice { margin: 0 0 .75rem; max-width: 65ch; }
    .no-mb { margin-bottom: 0; }
    .card-title a { color: inherit; overflow-wrap: anywhere; }
    .score b { font-size: 1.4rem; }
    .score .partial { display: block; text-align: right; }
    .description { margin: .5rem 0; overflow-wrap: anywhere; }
    .tags { flex-wrap: wrap; gap: .35rem; margin: .25rem 0 .5rem; }
    .skill { display: grid; gap: .35rem; }
    .evidence { margin: 0; padding-left: 1.1rem; display: grid; gap: .2rem; font-size: .875rem; color: var(--ajh-muted); overflow-wrap: anywhere; }
    .pins { margin: 0; padding-left: 1.3rem; display: grid; gap: .25rem; }
    .checks { list-style: none; margin: .5rem 0 0; padding: 0; display: grid; gap: .3rem; font-size: .9rem; }
    .checks li { display: flex; gap: .4rem; align-items: flex-start; overflow-wrap: anywhere; }
    .checks .material-symbols-rounded { font-size: 1.1rem; color: var(--ajh-muted); }
    .checks li.passed .material-symbols-rounded { color: var(--ajh-success); }
    .gaps { margin-top: .75rem; padding-top: .6rem; border-top: 1px solid var(--ajh-border); display: grid; gap: .3rem; }
    .plain { margin: 0; padding-left: 1.1rem; display: grid; gap: .2rem; font-size: .9rem; }
    .empty-state { display: grid; justify-items: center; text-align: center; gap: .5rem; color: var(--ajh-muted); }
    .empty-state .material-symbols-rounded { font-size: 2rem; }
    .empty-state p { max-width: 52ch; margin: 0; }
    @media (max-width: 960px) { .layout { grid-template-columns: 1fr; } }
  `]
})
export class PortfolioReviewComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);

  readonly history = signal<PortfolioReviewSummary[]>([]);
  readonly current = signal<PortfolioReview | null>(null);
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly error = signal('');
  username = '';
  repositories = '';

  constructor() { void this.load(); }

  canReview(): boolean { return this.username.trim().length > 0 || this.repositoryList().length > 0; }
  repositoryList(): string[] { return this.repositories.split('\n').map(line => line.trim()).filter(line => line.length > 0); }

  /** How many checks of a repository could not be made, because GitHub did not answer for the part they need. */
  notChecked(repo: RepositoryReview): number { return repo.checks.filter(c => c.passed === null).length; }

  /** The file on GitHub when the evidence is a file and the branch is known; the repository otherwise. */
  evidenceLink(review: PortfolioReview, e: SkillEvidence): string {
    const branch = review.repositories.find(repo => repo.fullName === e.repository)?.defaultBranch;
    return e.path && branch ? `${e.url}/blob/${encodeURIComponent(branch)}/${e.path.split('/').map(encodeURIComponent).join('/')}` : e.url;
  }

  async load(): Promise<void> {
    try {
      const history = await this.api.portfolioReviews();
      this.history.set(history);
      if (history.length) {
        const latest = await this.api.portfolioReview(history[0].id);
        this.current.set(latest);
        this.username = latest.username ?? '';
      }
    }
    catch (e) { this.error.set(describeError(e)); }
    finally { this.loaded.set(true); }
  }

  async review(): Promise<void> {
    if (!this.canReview()) return;
    await this.run(async () => {
      this.current.set(await this.api.reviewPortfolio({ username: this.username.trim() || null, repositories: this.repositoryList() }));
      this.history.set(await this.api.portfolioReviews());
    });
  }

  async open(id: string): Promise<void> {
    await this.run(async () => this.current.set(await this.api.portfolioReview(id)));
  }

  async add(s: SkillProposal): Promise<void> {
    const review = this.current();
    if (!review) return;
    await this.run(async () => {
      const added = await this.api.addPortfolioSkill(review.id, s.id);
      this.current.set(added.review);
      this.notify.success(`“${added.fact.name}” added as an unverified fact. Verify it on the Profile page if it is yours.`);
    });
  }

  async remove(h: PortfolioReviewSummary): Promise<void> {
    if (!await this.notify.confirm({ title: 'Delete this review?', message: 'The review and its scorecards are removed. Facts you added from it stay on your profile.', confirmLabel: 'Delete', danger: true })) return;
    await this.run(async () => {
      await this.api.deletePortfolioReview(h.id);
      if (this.current()?.id === h.id) this.current.set(null);
      this.history.set(await this.api.portfolioReviews());
    });
  }


  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true); this.error.set('');
    try { await action(); } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }
}
