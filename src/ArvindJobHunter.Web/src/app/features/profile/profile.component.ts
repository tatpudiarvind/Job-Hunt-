import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { SelectModule } from 'primeng/select';
import { SelectButtonModule } from 'primeng/selectbutton';
import { ApiService } from '../../core/api.service';
import { CandidateFact, CandidateProfile, FactProvenance, ProfileChange, SimilarFacts } from '../../core/models';
import { describeError } from '../../core/auth.interceptor';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TooltipModule } from 'primeng/tooltip';
import { ProgressBarModule } from 'primeng/progressbar';
import { PROFILE_FIELD_LABELS, evidenceLocation, readBy } from './fact-evidence';

const FACT_TYPES = ['SKILL', 'EXPERIENCE', 'EDUCATION', 'CERTIFICATION', 'LANGUAGE', 'ACHIEVEMENT'];

type FactFilter = 'ALL' | 'VERIFIED' | 'UNVERIFIED' | 'REVIEW';

function blankProfile(): CandidateProfile {
  return { id: '', name: '', currentRole: '', currentCompany: null, updatedAt: null, version: '' };
}

@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TooltipModule, ProgressBarModule, FormsModule, SelectModule, SelectButtonModule, RouterLink, DatePipe, PageHeaderComponent, LoadingSkeletonComponent],
  template: `
    <div class="page">
      <app-page-header eyebrow="Truth layer" title="Profile & verified facts" icon="person" subtitle="Only verified facts are used for matching and resume tailoring. The agent cannot invent experience you have not recorded here.">
        <a pButton outlined routerLink="/profile/import"><span class="material-symbols-rounded">upload_file</span>Add facts from resume</a>
      </app-page-header>

      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }
      @if (reviewCount() > 0) {
        <div class="alert warn" data-testid="review-banner">
          <span class="material-symbols-rounded">rule</span>
          <div class="banner">
            <b>{{ reviewCount() }} fact(s) read from your resume need your review.</b>
            <span>They are not used for matching, resumes, emails or application forms until you mark them verified. Check each one against its source and delete what is wrong.</span>
            @if (earlierVersionCount() > 0) {
              <span data-testid="earlier-version-note">{{ earlierVersionCount() }} of them were read by an earlier version of this app, which marked resume facts verified without asking. They are unverified again until you review them.</span>
            }
            @if (filter() !== 'REVIEW') { <button pButton text type="button" (click)="filter.set('REVIEW')">Show only these</button> }
          </div>
        </div>
      }

      <div class="layout">
        <div class="stack">
          @if (profile(); as p) {
            <section class="card">
              <div class="card-title"><span class="material-symbols-rounded">badge</span>Profile</div>
              <form class="stack" (ngSubmit)="saveProfile()">
                <div class="field"><label class="field-label" for="f-name">Name</label><input id="f-name" pInputText name="name" [(ngModel)]="p.name" required /></div>
                <div class="field"><label class="field-label" for="f-role">Current role</label><input id="f-role" pInputText name="role" [(ngModel)]="p.currentRole" required /></div>
                <div class="field"><label class="field-label" for="f-company">Current company</label><input id="f-company" pInputText name="company" [(ngModel)]="p.currentCompany" /></div>
                <div class="row end"><button pButton type="submit" [disabled]="busy()">Save profile</button></div>
              </form>
              @if (p.history?.length) {
                <div class="history" data-testid="profile-history">
                  <div class="field-label">Changes you made or accepted</div>
                  <ol class="changes">
                    @for (c of shownChanges(); track $index) {
                      <li>
                        <span>{{ describeChange(c) }}</span>
                        <span class="muted small">{{ c.at | date:'medium' }} · {{ c.source === 'RESUME_IMPORT' ? 'accepted from ' + (c.sourceReference || 'a resume') : 'typed by you' }}</span>
                      </li>
                    }
                  </ol>
                  @if (!allChanges() && p.history!.length > recentChanges) {
                    <button pButton text type="button" (click)="allChanges.set(true)">Show all {{ p.history!.length }} changes</button>
                  }
                </div>
              }
            </section>
          } @else if (!loaded()) {
            <app-loading-skeleton variant="form" [rows]="3" label="Loading profile" />
          }
          <section class="card">
            <div class="card-title"><span class="material-symbols-rounded">add_circle</span>Add a fact</div>
            <form class="stack" (ngSubmit)="addFact()">
              <div class="field">
                <label class="field-label" for="fact-type">Type</label>
                <p-select inputId="fact-type" name="type" [(ngModel)]="fact.factType" [options]="types" appendTo="body" />
              </div>
              <div class="field"><label class="field-label" for="f-fname">Name</label><input id="f-fname" pInputText name="fname" [(ngModel)]="fact.name" required placeholder="e.g. Kubernetes" /></div>
              <div class="field"><label class="field-label" for="f-fvalue">Value</label><input id="f-fvalue" pInputText name="fvalue" [(ngModel)]="fact.value" required placeholder="e.g. 3 years, production clusters at Acme" /></div>
              <div class="field"><label class="field-label" for="f-fsrc">Evidence / source</label><input id="f-fsrc" pInputText name="fsrc" [(ngModel)]="fact.sourceReference" placeholder="e.g. Resume 2025 §Experience" /><small class="field-hint">Where this can be verified</small></div>
              <div class="row end"><button pButton outlined type="submit" [disabled]="busy() || !fact.name || !fact.value">Add as unverified</button></div>
            </form>
          </section>
        </div>

        <section class="card">
          <div class="row between toolbar">
            <div class="card-title no-mb"><span class="material-symbols-rounded">verified</span>Facts <span class="muted">({{ facts().length }})</span></div>
            <p-selectbutton [options]="filterOptions()" [ngModel]="filter()" (ngModelChange)="filter.set($event)" optionLabel="label" optionValue="value" [allowEmpty]="false" aria-label="Filter facts" />
          </div>
          @for (f of visible(); track f.id) {
            <div class="item fact">
              <div class="main">
                <div class="row"><span class="chip">{{ f.factType }}</span><b>{{ f.name }}</b>
                  @if (f.isVerified) { <span class="chip success">verified</span> }
                  @else if (f.needsReview) { <span class="chip warn">needs review</span> }
                  @else { <span class="chip warn">unverified</span> }
                </div>
                @if (f.value !== f.name) { <span>{{ f.value }}</span> }
                @if (latestSource(f); as source) {
                  <span class="muted small evidence" data-testid="fact-evidence">From {{ source.documentName }}@if (where(source)) { · {{ where(source) }}}@if (source.excerpt) {: “{{ source.excerpt }}”}</span>
                  <span class="muted small">Read by {{ reader(source) }} on {{ source.importedAt | date:'mediumDate' }}@if (f.provenance.length > 1) { · found in {{ f.provenance.length }} documents}</span>
                } @else if (f.sourceReference) { <span class="muted small">Source: {{ f.sourceReference }}</span> }
                @for (other of similarTo(f); track other.id) {
                  <div class="similar" data-testid="similar-hint">
                    <span class="material-symbols-rounded" aria-hidden="true">merge</span>
                    <span>May say the same as <b>{{ other.name }}</b>{{ other.isVerified ? ', which is verified' : '' }}.</span>
                    <button pButton text type="button" [disabled]="busy()" (click)="merge(f, other)">Merge it into this one</button>
                  </div>
                }
                @if (editingId() === f.id) {
                  <form class="stack edit" data-testid="fact-edit" (ngSubmit)="saveEdit(f)">
                    <div class="field"><label class="field-label" [for]="'e-name-' + f.id">Name</label><input [id]="'e-name-' + f.id" pInputText name="ename" [(ngModel)]="draft.name" required /></div>
                    <div class="field"><label class="field-label" [for]="'e-value-' + f.id">Value</label><input [id]="'e-value-' + f.id" pInputText name="evalue" [(ngModel)]="draft.value" required /></div>
                    <small class="field-hint">A reworded fact is unverified, and is not used, until you verify the new wording.</small>
                    <div class="row end">
                      <button pButton text type="button" [disabled]="busy()" (click)="cancelEdit()">Cancel</button>
                      <button pButton type="submit" [disabled]="busy() || !draft.name.trim() || !draft.value.trim()">Save wording</button>
                    </div>
                  </form>
                }
                @if (mergingId() === f.id) {
                  <form class="stack edit" data-testid="fact-merge" (ngSubmit)="mergeChosen(f)">
                    <div class="field">
                      <label class="field-label" [for]="'m-other-' + f.id">Says the same as</label>
                      <p-select [inputId]="'m-other-' + f.id" name="other" [(ngModel)]="mergeWith" [options]="sameType(f)" optionLabel="name" optionValue="id" placeholder="Choose a fact" appendTo="body" />
                    </div>
                    <small class="field-hint">The fact you choose is removed and its documents are kept with “{{ f.name }}”, which keeps its wording and its verification.</small>
                    <div class="row end">
                      <button pButton text type="button" [disabled]="busy()" (click)="cancelMerge()">Cancel</button>
                      <button pButton type="submit" [disabled]="busy() || !mergeWith">Merge into this one</button>
                    </div>
                  </form>
                }
              </div>
              <div class="row side">
                @if (!f.isVerified) { <button pButton outlined [disabled]="busy()" (click)="verify(f)">Mark verified</button> }
                @else { <button pButton text [disabled]="busy()" (click)="invalidate(f)">Mark unverified</button> }
                <button pButton text rounded severity="secondary" data-icon pTooltip="Edit wording" aria-label="Edit wording" [disabled]="busy() || editingId() === f.id" (click)="startEdit(f)"><span class="material-symbols-rounded">edit</span></button>
                <button pButton text rounded severity="secondary" data-icon pTooltip="Merge with another fact" aria-label="Merge with another fact" [disabled]="busy() || mergingId() === f.id || !sameType(f).length" (click)="startMerge(f)"><span class="material-symbols-rounded">merge</span></button>
                <button pButton text rounded severity="secondary" data-icon pTooltip="Delete" aria-label="Delete" [disabled]="busy()" (click)="remove(f)"><span class="material-symbols-rounded">delete</span></button>
              </div>
            </div>
          } @empty {
            @if (!loaded()) { <app-loading-skeleton variant="list" [rows]="4" label="Loading facts" /> }
            @else { <div class="empty"><span class="material-symbols-rounded">fact_check</span>{{ facts().length ? 'No facts match this filter.' : 'No facts yet — add your skills and experience to the left.' }}</div> }
          }
        </section>
      </div>
    </div>
  `,
  styles: [`
    .layout { display: grid; gap: 1.5rem; grid-template-columns: minmax(300px, 380px) 1fr; align-items: start; }
    .toolbar { margin-bottom: .75rem; }
    .no-mb { margin-bottom: 0; }
    .fact { display: flex; flex-wrap: wrap; justify-content: space-between; gap: .5rem 1rem; align-items: flex-start; }
    .fact .main { display: grid; gap: .3rem; min-width: 0; flex: 1 1 16rem; }
    .fact .side { flex: none; }
    .evidence { font-style: italic; overflow-wrap: anywhere; }
    .edit { margin-top: .5rem; padding-top: .75rem; border-top: 1px solid var(--ajh-border); }
    .similar { display: flex; flex-wrap: wrap; align-items: center; gap: .15rem .5rem; padding: .2rem .25rem .2rem .6rem; border-radius: 8px; background: var(--ajh-primary-soft); font-size: .875rem; }
    .similar > .material-symbols-rounded { font-size: 1.1rem; color: var(--ajh-primary); }
    .banner { display: grid; gap: .35rem; justify-items: start; }
    .history { display: grid; gap: .5rem; justify-items: start; margin-top: 1rem; padding-top: .75rem; border-top: 1px solid var(--ajh-border); }
    .changes { margin: 0; padding: 0; list-style: none; display: grid; gap: .6rem; }
    .changes li { display: grid; gap: .1rem; overflow-wrap: anywhere; }
    @media (max-width: 960px) { .layout { grid-template-columns: 1fr; } }
    @media (max-width: 640px) { .fact { flex-direction: column; } .fact .main { flex: 0 0 auto; width: 100%; } }
  `]
})
export class ProfileComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly route = inject(ActivatedRoute);
  readonly types = FACT_TYPES;
  readonly profile = signal<CandidateProfile | null>(null);
  readonly facts = signal<CandidateFact[]>([]);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly filter = signal<FactFilter>('ALL');
  readonly verifiedCount = computed(() => this.facts().filter(f => f.isVerified).length);
  /** Facts read from a document that the user has not verified. They are not used anywhere until verified. */
  readonly reviewCount = computed(() => this.facts().filter(f => f.needsReview).length);
  /** Of those, the ones with no recorded evidence: an earlier version imported them and marked them verified by itself. */
  readonly earlierVersionCount = computed(() => this.facts().filter(f => f.needsReview && f.provenance.length === 0).length);
  readonly filterOptions = computed(() => [
    { label: 'All', value: 'ALL' },
    { label: `Verified (${this.verifiedCount()})`, value: 'VERIFIED' },
    { label: `Unverified (${this.facts().length - this.verifiedCount()})`, value: 'UNVERIFIED' },
    ...(this.reviewCount() > 0 || this.filter() === 'REVIEW' ? [{ label: `Needs review (${this.reviewCount()})`, value: 'REVIEW' }] : [])
  ]);
  readonly visible = computed(() => {
    const f = this.filter();
    return this.facts().filter(x => f === 'ALL' || (f === 'REVIEW' ? x.needsReview : (f === 'VERIFIED') === x.isVerified));
  });
  fact = { factType: 'SKILL', name: '', value: '', sourceReference: '' };
  /** The latest changes of the profile are shown; the rest on request. */
  readonly recentChanges = 5;
  readonly allChanges = signal(false);
  readonly shownChanges = computed(() => {
    const newestFirst = [...(this.profile()?.history ?? [])].reverse();
    return this.allChanges() ? newestFirst : newestFirst.slice(0, this.recentChanges);
  });
  /** Pairs of facts that may say the same thing, as the API finds them. */
  readonly similarPairs = signal<SimilarFacts[]>([]);
  /** For each fact, the facts it may duplicate. A fact appears on both sides, so the user picks the one to keep. */
  readonly similarById = computed(() => {
    const byId = new Map(this.facts().map(f => [f.id, f]));
    const similar = new Map<string, CandidateFact[]>();
    const add = (id: string, other: CandidateFact) => similar.set(id, [...(similar.get(id) ?? []), other]);
    for (const pair of this.similarPairs()) {
      const first = byId.get(pair.firstId), second = byId.get(pair.secondId);
      if (!first || !second) continue;
      add(first.id, second);
      add(second.id, first);
    }
    return similar;
  });
  /** The fact whose wording is being edited, and the wording typed so far. One fact at a time. */
  readonly editingId = signal<string | null>(null);
  draft = { name: '', value: '' };
  /** The fact another is being merged into, and the fact chosen so far. One form at a time, as for editing. */
  readonly mergingId = signal<string | null>(null);
  mergeWith: string | null = null;

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => { if (params.get('filter') === 'review') this.filter.set('REVIEW'); });
    void this.load();
  }

  latestSource(fact: CandidateFact): FactProvenance | null { return fact.provenance.length ? fact.provenance[fact.provenance.length - 1] : null; }
  where(source: FactProvenance): string { return evidenceLocation(source.documentName, source.section, source.paragraph); }
  reader(source: FactProvenance): string { return readBy(source.method, source.llmProvider, source.llmModel); }
  similarTo(fact: CandidateFact): CandidateFact[] { return this.similarById().get(fact.id) ?? []; }
  describeChange(change: ProfileChange): string {
    const label = PROFILE_FIELD_LABELS[change.field] ?? change.field;
    if (change.from === null) return `${label} set to “${change.to}”`;
    if (change.to === null) return `${label} cleared (was “${change.from}”)`;
    return `${label}: “${change.from}” → “${change.to}”`;
  }
  /** The facts that can be merged into this one: only a fact of the same type can say the same thing. */
  sameType(fact: CandidateFact): CandidateFact[] { return this.facts().filter(other => other.id !== fact.id && other.factType === fact.factType); }

  async load(): Promise<void> {
    try {
      const [p, f, similar] = await Promise.all([
        this.api.profile().catch(error => {
          if (error instanceof HttpErrorResponse && error.status === 404) return blankProfile();
          throw error;
        }),
        this.api.facts(),
        this.similar()
      ]);
      this.profile.set(p);
      this.facts.set(f);
      this.similarPairs.set(similar);
    }
    catch (e) { this.error.set(describeError(e)); }
    finally { this.loaded.set(true); }
  }

  saveProfile() { const p = this.profile()!; return this.run(async () => { await this.api.updateProfile({ name: p.name, currentRole: p.currentRole, currentCompany: p.currentCompany || null }); this.notify.success('Profile saved.'); }); }
  addFact() { return this.run(async () => { await this.api.createFact({ ...this.fact, sourceReference: this.fact.sourceReference || null }); this.fact = { factType: 'SKILL', name: '', value: '', sourceReference: '' }; this.notify.success('Fact added. Mark it verified once you have confirmed the evidence.'); }); }
  verify(f: CandidateFact) { return this.run(() => this.api.verifyFact(f.id)); }
  invalidate(f: CandidateFact) { return this.run(() => this.api.invalidateFact(f.id)); }
  startEdit(f: CandidateFact) { this.mergingId.set(null); this.draft = { name: f.name, value: f.value }; this.editingId.set(f.id); }
  startMerge(f: CandidateFact) { this.editingId.set(null); this.mergeWith = null; this.mergingId.set(f.id); }
  cancelMerge() { this.mergingId.set(null); }
  async mergeChosen(kept: CandidateFact) {
    const other = this.facts().find(candidate => candidate.id === this.mergeWith);
    if (this.mergingId() !== kept.id || !other) return;
    if (await this.merge(kept, other)) this.mergingId.set(null);
  }
  cancelEdit() { this.editingId.set(null); }
  saveEdit(f: CandidateFact) {
    if (this.editingId() !== f.id) return Promise.resolve();
    return this.run(async () => {
      const saved = await this.api.updateFact(f.id, { name: this.draft.name, value: this.draft.value });
      this.editingId.set(null);
      this.notify.success(f.isVerified && !saved.isVerified ? 'Wording saved. The fact is unverified until you verify the new wording.' : 'Wording saved.');
    });
  }
  async remove(f: CandidateFact) {
    if (!await this.notify.confirm({
      title: 'Delete fact?',
      message: `"${f.name}" will be removed and no longer used for matching. The activity log keeps a record of what it said and where it came from.`,
      confirmLabel: 'Delete', danger: true
    })) return;
    await this.run(() => this.api.deleteFact(f.id));
  }
  /**
   * The user's decision that `other` says what `kept` says. `kept` keeps its own wording and verification.
   * True once the facts are merged.
   */
  async merge(kept: CandidateFact, other: CandidateFact): Promise<boolean> {
    const losesVerified = other.isVerified && !kept.isVerified;
    const message = `“${other.name}” will be removed. The documents it was read from are kept with “${kept.name}”, which keeps its own wording and stays ${kept.isVerified ? 'verified' : 'unverified'}.`
      + (losesVerified ? ` “${other.name}” is verified and “${kept.name}” is not, so this claim is not used until you verify “${kept.name}”. To keep the verified wording, merge the other way.` : '');
    if (!await this.notify.confirm({ title: 'Merge these facts?', message, confirmLabel: 'Merge', danger: losesVerified })) return false;
    let merged = false;
    await this.run(async () => {
      await this.api.mergeFacts(kept.id, other.id);
      merged = true;
      this.notify.success(`Merged into “${kept.name}”.`);
    });
    return merged;
  }

  /** Only a hint: when it cannot be read, the facts are shown without it. */
  private async similar(): Promise<SimilarFacts[]> {
    try { return await this.api.similarFacts(); } catch { return []; }
  }

  private async run(action: () => Promise<unknown>): Promise<void> {
    this.busy.set(true); this.error.set('');
    try { await action(); await this.load(); } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }
}
