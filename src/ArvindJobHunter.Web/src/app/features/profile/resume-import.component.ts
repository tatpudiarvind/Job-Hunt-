import { Component, WritableSignal, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { ProgressBarModule } from 'primeng/progressbar';
import { TextareaModule } from 'primeng/textarea';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { ResumeImportItem, ResumeImportItemStatus, ResumeImportPreview, ResumeImportResult, Settings } from '../../core/models';
import { PageHeaderComponent } from '../../shared/page-header.component';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { usesRemoteModel } from '../../shared/llm-notice.component';
import { evidenceLocation, readBy } from './fact-evidence';

const FIELD_LABELS: Record<string, string> = { NAME: 'Name', CURRENT_ROLE: 'Current role', CURRENT_COMPANY: 'Current company' };

/**
 * Two steps: read the master resume and show what it says (nothing is saved), then save only what the user ticked.
 * Nothing is ticked in advance, and every fact saved from here is unverified.
 */
@Component({
  selector: 'app-resume-import',
  standalone: true,
  imports: [ButtonModule, ProgressBarModule, TextareaModule, FormsModule, RouterLink, DatePipe, PageHeaderComponent, LoadingSkeletonComponent],
  template: `
    <div class="page">
      <app-page-header eyebrow="Truth layer" title="Add facts from your resume" icon="fact_check"
        subtitle="Choose what your resume adds to your profile. Nothing is saved until you confirm, and every fact you add stays unverified until you have checked it.">
        <a pButton text routerLink="/profile"><span class="material-symbols-rounded">arrow_back</span>Back to profile</a>
      </app-page-header>

      @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }

      @if (result(); as r) {
        <section class="card" data-testid="import-result">
          <div class="card-title"><span class="material-symbols-rounded">task_alt</span>Saved to your profile</div>
          <ul class="plain">
            <li><b>{{ r.created.length }}</b> new fact(s) added as <b>unverified</b></li>
            @if (r.sourceAdded.length) { <li><b>{{ r.sourceAdded.length }}</b> fact(s) you already had now list this resume as a source</li> }
            @if (r.valueReplaced.length) { <li><b>{{ r.valueReplaced.length }}</b> value(s) replaced with the resume's wording and set to unverified</li> }
            @if (r.updatedProfileFields.length) { <li>Profile updated: {{ fieldLabels(r.updatedProfileFields) }}</li> }
            @if (r.linkedInUrlAccepted) { <li>LinkedIn URL saved</li> }
          </ul>
          @if (r.skipped.length) {
            <div class="alert info mt">
              <span class="material-symbols-rounded">info</span>
              <div><b>Left as they were</b><ul class="plain">@for (line of r.skipped; track $index) { <li>{{ line }}</li> }</ul></div>
            </div>
          }
          <p class="muted mt">Unverified facts are not used for matching, resumes, emails or application forms. Check each one against its source and mark it verified when it is right.</p>
          <div class="row end mt">
            <button pButton text type="button" data-testid="start-over" (click)="startOver()">Read the resume again</button>
            <a pButton outlined routerLink="/profile" [queryParams]="{ filter: 'review' }"><span class="material-symbols-rounded">rule</span>Review and verify</a>
          </div>
        </section>
      } @else if (preview(); as p) {
        <div class="alert info" data-testid="preview-summary">
          <span class="material-symbols-rounded">visibility</span>
          <span>Read <b class="mono">{{ p.documentName }}</b> with {{ reader(p) }} at {{ p.extractedAt | date:'shortTime' }}. <b>Nothing has been saved.</b> Tick what you want to add.</span>
        </div>
        @for (warning of p.warnings; track $index) {
          <div class="alert warn"><span class="material-symbols-rounded">warning</span><span>{{ warning }}</span></div>
        }

        <section class="card" data-testid="profile-fields">
          <div class="card-title"><span class="material-symbols-rounded">badge</span>Profile</div>
          @for (f of p.profile; track f.field) {
            <div class="item choice">
              @if (f.status === 'NEW' || f.status === 'CONFLICT') {
                <input type="checkbox" [id]="'field-' + f.field" [checked]="acceptedFields().has(f.field)" (change)="toggle(acceptedFields, f.field, $event)" />
                <label class="main" [for]="'field-' + f.field">
                  <span class="row"><b>{{ fieldLabel(f.field) }}</b>
                    @if (f.status === 'CONFLICT') { <span class="chip warn">differs from your profile</span> } @else { <span class="chip primary">new</span> }
                  </span>
                  <span>Resume: <b>{{ f.proposed }}</b></span>
                  @if (f.current) { <span class="muted small">Your profile now: {{ f.current }}</span> }
                  <span class="muted small evidence">{{ where(p, f.section, f.paragraph) }}: “{{ f.excerpt }}”</span>
                </label>
              } @else {
                <span class="material-symbols-rounded muted">{{ f.status === 'SAME' ? 'check' : 'remove' }}</span>
                <div class="main">
                  <b>{{ fieldLabel(f.field) }}</b>
                  @if (f.status === 'SAME') { <span class="muted small">Already on your profile: {{ f.current }}</span> }
                  @else { <span class="muted small">Not found in the resume.@if (f.current) { Your profile keeps “{{ f.current }}”. }</span> }
                </div>
              }
            </div>
          }
          @if (profileProblem()) { <div class="alert warn mt"><span class="material-symbols-rounded">warning</span><span>{{ profileProblem() }}</span></div> }
        </section>

        @if (p.linkedIn.detected) {
          <section class="card" data-testid="linkedin">
            <div class="card-title"><span class="material-symbols-rounded">link</span>LinkedIn URL</div>
            <div class="item choice">
              @if (p.linkedIn.status === 'SAME') {
                <span class="material-symbols-rounded muted">check</span>
                <div class="main"><span class="mono">{{ p.linkedIn.detected }}</span><span class="muted small">Already saved.</span></div>
              } @else {
                <input type="checkbox" id="linkedin-url" [checked]="acceptLinkedIn()" (change)="acceptLinkedIn.set(isChecked($event))" />
                <label class="main" for="linkedin-url">
                  <span class="mono">{{ p.linkedIn.detected }}</span>
                  @if (p.linkedIn.manual) { <span class="muted small">The URL you entered in Settings ({{ p.linkedIn.manual }}) stays in use. This one is kept only as a fallback.</span> }
                  @else if (p.linkedIn.stored) { <span class="muted small">Replaces the URL taken from an earlier resume: {{ p.linkedIn.stored }}</span> }
                  @else { <span class="muted small">Used for the LinkedIn field on application forms.</span> }
                </label>
              }
            </div>
          </section>
        }

        <section class="card" data-testid="new-facts">
          <div class="row between toolbar">
            <div class="card-title no-mb"><span class="material-symbols-rounded">add_circle</span>New facts <span class="muted">({{ newItems().length }})</span></div>
            @if (newItems().length) {
              <div class="row">
                <button pButton text type="button" (click)="selectAllNew(true)">Select all</button>
                <button pButton text type="button" (click)="selectAllNew(false)">Clear</button>
              </div>
            }
          </div>
          @for (i of newItems(); track i.id) {
            <div class="item choice with-action">
              <input type="checkbox" [id]="'item-' + i.id" [checked]="acceptedItems().has(i.id)" (change)="toggle(acceptedItems, i.id, $event)" />
              <label class="main" [for]="'item-' + i.id">
                <span class="row"><span class="chip">{{ i.factType }}</span><b>{{ wordingOf(i) }}</b>
                  @if (wordings().has(i.id)) { <span class="chip primary" data-testid="your-wording">your wording</span> }
                </span>
                <span class="muted small evidence">{{ where(p, i.section, i.paragraph) }}: “{{ i.excerpt }}”</span>
              </label>
              @if (rewordingId() !== i.id) {
                <div class="row actions-cell">
                  @if (wordings().has(i.id)) { <button pButton text type="button" [disabled]="busy()" (click)="useResumeWording(i)">Use the resume's words</button> }
                  <button pButton text type="button" [disabled]="busy()" (click)="startRewording(i)">Reword</button>
                </div>
              } @else {
                <form class="reword stack" data-testid="reword" (ngSubmit)="saveWording(i)">
                  <div class="field">
                    <label class="field-label" [for]="'reword-' + i.id">In your words</label>
                    <textarea [id]="'reword-' + i.id" pTextarea rows="2" name="wording" maxlength="1000" [(ngModel)]="draftWording"></textarea>
                  </div>
                  <small class="field-hint">Saved in your words and unverified, like every fact added from here. The resume's text stays with it as evidence.</small>
                  <div class="row end">
                    <button pButton text type="button" (click)="cancelRewording()">Cancel</button>
                    <button pButton type="submit" [disabled]="!draftWording.trim()">Use this wording</button>
                  </div>
                </form>
              }
            </div>
          } @empty {
            <!-- Why nothing was found is a matter for the notes above; an empty list is not a statement about the resume. -->
            @if (p.items.length) {
              <div class="empty" data-testid="nothing-new"><span class="material-symbols-rounded">done_all</span>Everything that was found in this resume is already on your profile.</div>
            } @else {
              <div class="empty" data-testid="nothing-found"><span class="material-symbols-rounded">search_off</span>Nothing was found in this resume that can be added from here. You can still add facts yourself on the Profile page.</div>
            }
          }
        </section>

        @if (conflicts().length) {
          <section class="card" data-testid="conflicts">
            <div class="card-title"><span class="material-symbols-rounded">compare_arrows</span>Different from your profile <span class="muted">({{ conflicts().length }})</span></div>
            <p class="muted small">Your wording is kept unless you tick a row. Replacing a value withdraws its verification, because the claim changes.</p>
            @for (i of conflicts(); track i.id) {
              <div class="item choice">
                <input type="checkbox" [id]="'replace-' + i.id" [checked]="replaceItems().has(i.id)" (change)="toggle(replaceItems, i.id, $event)" />
                <label class="main" [for]="'replace-' + i.id">
                  <span class="row"><span class="chip">{{ i.factType }}</span><b>{{ i.name }}</b></span>
                  <span>Your profile: <b>{{ i.existingValue }}</b> @if (i.existingIsVerified) { <span class="chip success">verified</span> }</span>
                  <span>Resume: <b>{{ i.value }}</b></span>
                  <span class="muted small evidence">{{ where(p, i.section, i.paragraph) }}: “{{ i.excerpt }}”</span>
                  <span class="small">Tick to replace your wording with the resume's.</span>
                </label>
              </div>
            }
          </section>
        }

        @if (duplicates().length) {
          <section class="card" data-testid="duplicates">
            <div class="card-title"><span class="material-symbols-rounded">done_all</span>Already on your profile <span class="muted">({{ duplicates().length }})</span></div>
            <p class="muted small">These are not added again. Ticking a row records this resume as one more source for the fact. Whether the fact is verified does not change.</p>
            @for (i of duplicates(); track i.id) {
              <div class="item choice">
                @if (i.sourceAlreadyRecorded) {
                  <span class="material-symbols-rounded muted">check</span>
                  <div class="main">
                    <span class="row"><span class="chip">{{ i.factType }}</span><b>{{ i.name }}</b></span>
                    <span class="muted small">This resume is already recorded as a source.</span>
                  </div>
                } @else {
                  <input type="checkbox" [id]="'item-' + i.id" [checked]="acceptedItems().has(i.id)" (change)="toggle(acceptedItems, i.id, $event)" />
                  <label class="main" [for]="'item-' + i.id">
                    <span class="row"><span class="chip">{{ i.factType }}</span><b>{{ i.name }}</b>
                      @if (i.existingIsVerified) { <span class="chip success">verified</span> } @else { <span class="chip warn">unverified</span> }
                    </span>
                    <span class="muted small evidence">{{ where(p, i.section, i.paragraph) }}: “{{ i.excerpt }}”</span>
                  </label>
                }
              </div>
            }
          </section>
        }

        @if (p.unsupported.length) {
          <section class="card" data-testid="unsupported">
            <div class="card-title"><span class="material-symbols-rounded">block</span>Left out <span class="muted">({{ p.unsupported.length }})</span></div>
            <p class="muted small">The AI provider returned these, but your resume does not support them as they stand, so they cannot be added from here. The reason is given under each one. If one is true, add it yourself on the Profile page.</p>
            @for (u of p.unsupported; track $index) {
              <div class="item">
                <span class="row"><span class="chip">{{ u.factType }}</span><span>{{ u.text }}</span></span>
                <span class="muted small">{{ u.reason }}</span>
              </div>
            }
          </section>
        }

        @if (p.importedEarlierNotInDocument.length) {
          <section class="card" data-testid="imported-earlier">
            <div class="card-title"><span class="material-symbols-rounded">history</span>Imported earlier, not in this resume <span class="muted">({{ p.importedEarlierNotInDocument.length }})</span></div>
            <p class="muted small">Nothing is removed. These facts came from an earlier resume and this one does not mention them. Keep, verify or delete them on the Profile page.</p>
            @for (f of p.importedEarlierNotInDocument; track f.id) {
              <div class="item">
                <span class="row"><span class="chip">{{ f.factType }}</span><b>{{ f.name }}</b>
                  @if (f.isVerified) { <span class="chip success">verified</span> } @else { <span class="chip warn">unverified</span> }
                </span>
              </div>
            }
          </section>
        }

        <section class="card actions">
          <span class="muted" data-testid="selection-summary">{{ selectionSummary() }}</span>
          <div class="row">
            <button pButton text type="button" [disabled]="busy()" (click)="startOver()">Discard</button>
            <button pButton type="button" data-testid="confirm" [disabled]="busy() || !canConfirm()" (click)="confirm()"><span class="material-symbols-rounded">playlist_add_check</span>Add selected as unverified</button>
          </div>
        </section>
      } @else {
        <section class="card" data-testid="import-start">
          <div class="card-title"><span class="material-symbols-rounded">description</span>Master resume</div>
          @if (settings(); as s) {
            @if (s.masterResumeExists) {
              <p>The assistant reads <b class="mono">{{ fileName(s.masterResumePath) }}</b> and shows what it found. Your profile does not change at this step.</p>
              <div class="alert info mt" data-testid="reader-notice">
                <span class="material-symbols-rounded">{{ sendsResume(s) ? 'cloud_upload' : 'computer' }}</span>
                @if (sendsResume(s)) {
                  <span>The resume text (up to 8,000 characters) is sent to <b>{{ s.llmDisplayName }}</b> ({{ s.llmModel }}) to find the facts. Only text that is written in your resume is kept; anything else the AI returns is listed separately and cannot be added.</span>
                } @else if (usesModel(s)) {
                  <span>The resume is read on this computer with built-in rules. Nothing is sent to {{ s.llmDisplayName }}.</span>
                } @else if (isDemo(s)) {
                  <span>The resume is read on this computer with built-in rules. Nothing is sent to an AI provider.</span>
                } @else {
                  <span>{{ s.llmDisplayName }} has no API key, so the resume is read on this computer with built-in rules. Nothing is sent to an AI provider.</span>
                }
              </div>
              @if (usesModel(s)) {
                <div class="choice mt">
                  <input id="on-this-computer" type="checkbox" data-testid="on-this-computer" [checked]="onThisComputer()" [disabled]="busy()" (change)="onThisComputer.set(isChecked($event))" />
                  <label class="main" for="on-this-computer">
                    <b>Read it on this computer instead</b>
                    <span class="muted small">The built-in rules read the resume without sending it anywhere. They recognise fewer skills and less detail than an AI provider, so check what they find.</span>
                  </label>
                </div>
              }
              <div class="row end mt">
                <button pButton type="button" data-testid="read-resume" [disabled]="busy()" (click)="readResume()"><span class="material-symbols-rounded">search</span>Find facts in this resume</button>
              </div>
            } @else {
              <div class="alert warn"><span class="material-symbols-rounded">warning</span><span>No master resume is on file. <a routerLink="/settings">Upload one in Settings</a> first.</span></div>
            }
          } @else if (!error()) {
            <app-loading-skeleton variant="form" [rows]="2" label="Loading settings" />
          }
        </section>
      }
    </div>
  `,
  styles: [`
    .choice { display: grid; grid-template-columns: auto 1fr; gap: .75rem; align-items: start; }
    .choice input[type='checkbox'] { width: 1.1rem; height: 1.1rem; margin: .2rem 0 0; accent-color: var(--ajh-primary); cursor: pointer; }
    .choice .main { display: grid; gap: .3rem; min-width: 0; }
    .choice label.main { cursor: pointer; }
    .choice.with-action { grid-template-columns: auto 1fr auto; }
    .choice .actions-cell { gap: .25rem; justify-content: flex-end; }
    .choice .reword { grid-column: 1 / -1; padding-top: .75rem; border-top: 1px solid var(--ajh-border); }
    .evidence { font-style: italic; overflow-wrap: anywhere; }
    .toolbar { margin-bottom: .75rem; }
    .no-mb { margin-bottom: 0; }
    .plain { margin: 0; padding-left: 1.2rem; display: grid; gap: .35rem; }
    .actions { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 1rem; }
  `]
})
export class ResumeImportComponent {
  private readonly api = inject(ApiService);
  readonly settings = signal<Settings | null>(null);
  readonly preview = signal<ResumeImportPreview | null>(null);
  readonly result = signal<ResumeImportResult | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);
  /** The user's choice to keep the resume text on this computer although an AI provider is configured. */
  readonly onThisComputer = signal(false);

  /** New facts to add and existing facts to record this resume as a source for. Empty until the user ticks something. */
  readonly acceptedItems = signal<ReadonlySet<string>>(new Set());
  /** Facts whose wording the user wants replaced with the resume's. */
  readonly replaceItems = signal<ReadonlySet<string>>(new Set());
  readonly acceptedFields = signal<ReadonlySet<string>>(new Set());
  readonly acceptLinkedIn = signal(false);
  /** The user's own wording for new facts, by item. Sent only for the facts that are ticked. */
  readonly wordings = signal<ReadonlyMap<string, string>>(new Map());
  /** The new fact being reworded, one at a time, and the wording typed so far. */
  readonly rewordingId = signal<string | null>(null);
  draftWording = '';

  readonly newItems = computed(() => this.itemsWith('NEW'));
  readonly conflicts = computed(() => this.itemsWith('CONFLICT'));
  readonly duplicates = computed(() => this.itemsWith('DUPLICATE'));

  /** The API refuses a profile without a name and a role; say so before the user sends it. */
  readonly profileProblem = computed(() => {
    const fields = this.acceptedFields();
    if (fields.size === 0) return '';
    const value = (field: string) => {
      const row = this.preview()?.profile.find(f => f.field === field);
      return fields.has(field) ? row?.proposed : row?.current;
    };
    return value('NAME') && value('CURRENT_ROLE') ? '' : 'A profile needs both a name and a current role. Tick both, or enter them on the Profile page first.';
  });

  readonly selectedCount = computed(() => this.acceptedItems().size + this.replaceItems().size + this.acceptedFields().size + (this.acceptLinkedIn() ? 1 : 0));
  readonly canConfirm = computed(() => this.selectedCount() > 0 && !this.profileProblem());

  readonly selectionSummary = computed(() => {
    const accepted = this.acceptedItems();
    const newFacts = this.newItems().filter(i => accepted.has(i.id));
    const reworded = newFacts.filter(i => this.wordings().has(i.id)).length;
    const parts = [
      count(newFacts.length, 'new fact') + (reworded ? ` (${reworded} in your words)` : ''),
      count(this.replaceItems().size, 'replaced value'),
      count(this.duplicates().filter(i => accepted.has(i.id)).length, 'added source'),
      count(this.acceptedFields().size, 'profile field'),
      this.acceptLinkedIn() ? 'LinkedIn URL' : ''
    ].filter(part => part);
    return parts.length ? `Selected: ${parts.join(', ')}.` : 'Nothing selected yet.';
  });

  constructor() {
    this.api.settings().then(s => this.settings.set(s)).catch(e => this.error.set(describeError(e)));
  }

  async readResume(): Promise<void> {
    this.busy.set(true); this.error.set('');
    try {
      // The page said where the resume is read. That must still hold when it is read: the provider can have been
      // changed in another window since this page was opened.
      const shown = this.settings();
      const current = await this.api.settings();
      this.settings.set(current);
      if (shown && this.whereRead(shown) !== this.whereRead(current)) {
        this.error.set('The AI provider settings changed after this page was opened. Check below where the resume is read now, then choose “Find facts in this resume” again.');
        return;
      }

      this.clearSelection();
      this.result.set(null);
      // Whenever the page says that nothing is sent, the request says so too.
      this.preview.set(await this.api.previewResumeImport(!this.sendsResume(current)));
    }
    catch (e) { this.error.set(describeError(e)); }
    finally { this.busy.set(false); }
  }

  async confirm(): Promise<void> {
    const preview = this.preview();
    if (!preview || !this.canConfirm()) return;
    this.busy.set(true); this.error.set('');
    try {
      const accepted = this.acceptedItems();
      // An imported fact holds the resume's line as its name and its value, so the user's wording replaces both.
      const editedItems = [...this.wordings()].filter(([id]) => accepted.has(id)).map(([itemId, text]) => ({ itemId, name: text, value: text }));
      const result = await this.api.confirmResumeImport({
        previewId: preview.previewId,
        acceptedItemIds: [...accepted],
        replaceValueItemIds: [...this.replaceItems()],
        acceptedProfileFields: [...this.acceptedFields()],
        acceptLinkedInUrl: this.acceptLinkedIn(),
        ...(editedItems.length ? { editedItems } : {})
      });
      this.result.set(result);
      this.preview.set(null);
      this.clearSelection();
    }
    catch (e) {
      this.error.set(describeError(e));
      // 409: the preview expired or the resume file changed. It can no longer be confirmed, so start again.
      if (e instanceof HttpErrorResponse && e.status === 409) { this.preview.set(null); this.clearSelection(); }
    }
    finally { this.busy.set(false); }
  }

  startOver(): void {
    this.clearSelection();
    this.preview.set(null);
    this.result.set(null);
    this.error.set('');
  }

  toggle(selection: WritableSignal<ReadonlySet<string>>, id: string, event: Event): void {
    const next = new Set(selection());
    if (this.isChecked(event)) next.add(id); else next.delete(id);
    selection.set(next);
  }

  /** Ticks or clears the new facts only; sources and replacements are always chosen one by one. */
  selectAllNew(selected: boolean): void {
    const next = new Set(this.acceptedItems());
    for (const item of this.newItems()) { if (selected) next.add(item.id); else next.delete(item.id); }
    this.acceptedItems.set(next);
  }

  wordingOf(item: ResumeImportItem): string { return this.wordings().get(item.id) ?? item.name; }
  startRewording(item: ResumeImportItem): void { this.draftWording = this.wordingOf(item); this.rewordingId.set(item.id); }
  cancelRewording(): void { this.rewordingId.set(null); }
  /** Keeps the wording and ticks the fact: rewording a fact is choosing it. Wording equal to the resume's is no rewording. */
  saveWording(item: ResumeImportItem): void {
    const text = this.draftWording.trim();
    if (!text || this.rewordingId() !== item.id) return;
    const next = new Map(this.wordings());
    if (text === item.name) next.delete(item.id); else next.set(item.id, text);
    this.wordings.set(next);
    this.acceptedItems.set(new Set(this.acceptedItems()).add(item.id));
    this.rewordingId.set(null);
  }
  useResumeWording(item: ResumeImportItem): void {
    const next = new Map(this.wordings());
    next.delete(item.id);
    this.wordings.set(next);
  }

  isChecked(event: Event): boolean { return (event.target as HTMLInputElement).checked; }
  fieldLabel(field: string): string { return FIELD_LABELS[field] ?? field; }
  fieldLabels(fields: string[]): string { return fields.map(f => this.fieldLabel(f).toLowerCase()).join(', '); }
  fileName(path: string): string { return path.split(/[\\/]/).pop() ?? path; }
  isDemo(s: Settings): boolean { return s.llmProvider.toLowerCase() === 'demo'; }
  /** An AI provider is configured and would read the resume unless the user keeps it on this computer. */
  usesModel(s: Settings): boolean { return usesRemoteModel(s); }
  sendsResume(s: Settings): boolean { return this.usesModel(s) && !this.onThisComputer(); }
  /** Where the notice on this page says the resume is read: on this computer, or by which provider, model and address. */
  private whereRead(s: Settings): string {
    return this.sendsResume(s) ? [s.llmProvider, s.llmDisplayName, s.llmModel, s.llmBaseUrl].join('\n') : 'this computer';
  }
  where(p: ResumeImportPreview, section: string | null, paragraph: number | null): string { return evidenceLocation(p.documentName, section, paragraph); }
  reader(p: ResumeImportPreview): string { return readBy(p.method, p.llmProvider, p.llmModel); }

  private itemsWith(status: ResumeImportItemStatus): ResumeImportItem[] { return this.preview()?.items.filter(i => i.status === status) ?? []; }

  private clearSelection(): void {
    this.acceptedItems.set(new Set());
    this.replaceItems.set(new Set());
    this.acceptedFields.set(new Set());
    this.acceptLinkedIn.set(false);
    this.wordings.set(new Map());
    this.rewordingId.set(null);
  }
}

function count(n: number, noun: string): string { return n === 0 ? '' : `${n} ${noun}${n === 1 ? '' : 's'}`; }
