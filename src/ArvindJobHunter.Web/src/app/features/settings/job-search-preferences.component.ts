import { Component, ElementRef, Injector, afterNextRender, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { MultiSelectModule } from 'primeng/multiselect';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';
import { TooltipModule } from 'primeng/tooltip';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { JobSearchPreferences, JobSearchPreferencesUpdate, RoleFamily, SponsorshipMode, WorkMode } from '../../core/models';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';
import { SPONSORSHIP_MODES, describeSponsorshipMode } from '../jobs/sponsorship';

/** One role in the editor. The aliases are typed into one field and separated when the form is saved. */
interface RoleRow { id: number; name: string; aliasesText: string; }

/**
 * A field for a number that holds nothing. The two minimums are text fields: a number field hands over nothing for
 * what it cannot read ("abc", "45%"), which would be taken for a field that was emptied and take a saved minimum away.
 */
function isEmpty(value: string | number | null | undefined): boolean {
  return value === null || value === undefined || String(value).trim() === '';
}

/** A whole number from 0 to 100, written in digits and nothing else. */
function isWholePercent(value: string | number | null | undefined): boolean {
  return /^\s*\d{1,3}\s*$/.test(String(value ?? '')) && Number(value) <= 100;
}

/** The aliases typed into one field, separated at commas, semicolons and line breaks, without blanks and repeats. */
export function splitAliases(text: string): string[] {
  const seen = new Set<string>();
  const aliases: string[] = [];
  for (const part of text.split(/[,;\n]/)) {
    const alias = part.trim();
    if (!alias || seen.has(alias.toLowerCase())) continue;
    seen.add(alias.toLowerCase());
    aliases.push(alias);
  }
  return aliases;
}

/** A list in a sentence: every value while there are few, otherwise the first ones and how many more. */
export function listed(values: string[], max = 6): string {
  return values.length <= max ? values.join(', ') : `${values.slice(0, max).join(', ')} and ${values.length - max} more`;
}

/**
 * The job search preferences: roles with their aliases, target and priority countries, work modes, the minimum skill
 * match and the sponsorship setting. Each role is its own row, so a list of roles is never joined into one text and
 * taken apart again. Where the user has saved nothing, the form says which starting values of the app's
 * configuration a search uses instead.
 */
@Component({
  selector: 'app-job-search-preferences',
  standalone: true,
  imports: [ButtonModule, InputTextModule, TextareaModule, SelectModule, MultiSelectModule, TooltipModule, FormsModule, LoadingSkeletonComponent],
  template: `
    @if (preferences(); as p) {
      <section class="card" data-testid="job-search-preferences">
        <div class="card-title"><span class="material-symbols-rounded" aria-hidden="true">travel_explore</span>Job search preferences</div>
        <p class="muted small intro">What job discovery looks for and how it orders what it finds. Your verified skills decide the match; these settings decide where to look and for which roles.</p>
        <form class="stack" (ngSubmit)="save()">
          <div class="field" role="group" aria-labelledby="roles-heading">
            <span class="field-label" id="roles-heading">Roles</span>
            <span class="field-hint">A role, and the other words postings use for it. A posting ranks higher when its title is close to a role or to one of its aliases.</span>
            @for (role of roles(); track role.id; let i = $index) {
              <div class="role" data-testid="role-row">
                <div class="field">
                  <label class="field-label" [for]="'role-name-' + role.id">Role</label>
                  <input pInputText [id]="'role-name-' + role.id" [name]="'roleName' + role.id" [(ngModel)]="role.name" maxlength="80" placeholder="e.g. Backend Engineer" autocomplete="off" [attr.aria-invalid]="nameless(role) ? 'true' : null" />
                </div>
                <div class="field">
                  <label class="field-label" [for]="'role-aliases-' + role.id">Also called</label>
                  <input pInputText [id]="'role-aliases-' + role.id" [name]="'roleAliases' + role.id" [(ngModel)]="role.aliasesText" placeholder="e.g. Backend Developer, API Engineer" autocomplete="off" />
                </div>
                <button pButton text rounded severity="secondary" data-icon type="button" [id]="'role-remove-' + role.id" pTooltip="Remove this role" [attr.aria-label]="'Remove role ' + (role.name.trim() || i + 1)" (click)="removeRole(role.id)"><span class="material-symbols-rounded" aria-hidden="true">delete</span></button>
                @if (nameless(role)) { <small class="field-error" role="alert" data-testid="role-error">Give this role a name, or remove the row.</small> }
              </div>
            }
            <div class="row">
              <button pButton outlined type="button" data-testid="add-role" (click)="addRole()"><span class="material-symbols-rounded" aria-hidden="true">add</span>Add a role</button>
              @if (roles().length) { <span class="field-hint">Separate aliases with commas.</span> }
            </div>
            @if (!hasNamedRole()) {
              @if (p.defaults.roleFamilies.length) {
                <div class="alert info compact" data-testid="starting-roles">
                  <span class="material-symbols-rounded" aria-hidden="true">info</span>
                  <span class="grow">You have no role of your own here. Until you save one, discovery uses the starting values from the app's configuration: <b>{{ names(p.defaults.roleFamilies) }}</b>.</span>
                  <button pButton text type="button" data-testid="copy-starting-roles" (click)="copyStartingRoles()">Copy them into my list</button>
                </div>
              } @else {
                <span class="field-hint" data-testid="no-roles">No role is saved, so postings are ranked by your verified skills and the current role of your profile.</span>
              }
            }
          </div>

          <div class="field">
            <label class="field-label" for="preferred-countries">Target countries</label>
            <p-multiselect inputId="preferred-countries" name="preferredCountries" [ngModel]="form.preferredCountries" (ngModelChange)="setCountries($event)" [options]="countryOptions()" display="chip" placeholder="Choose countries" appendTo="body" />
            <small class="field-hint" data-testid="countries-hint">
              @if (form.preferredCountries.length) { Discovery looks in these countries only. }
              @else if (p.defaults.countries.length) { None chosen. Until you choose, discovery looks in the starting values from the app's configuration: {{ list(p.defaults.countries) }}. }
              @else { None chosen, so postings from every country are considered. }
            </small>
            <!-- A country the app knows no city of is not found by a city. Said, so that the user does not wait for postings that cannot come. -->
            @if (p.effective.countriesMatchedByNameOnly.length) {
              <small class="field-hint" data-testid="by-name-only">{{ list(p.effective.countriesMatchedByNameOnly) }}: this app knows no city and no other name of {{ p.effective.countriesMatchedByNameOnly.length === 1 ? 'it' : 'them' }}, so only postings whose location has the name as it is written here are found.</small>
            }
          </div>

          <div class="field">
            <label class="field-label" for="f-locationKeywords">Other places to count</label>
            <input id="f-locationKeywords" pInputText name="locationKeywords" [(ngModel)]="form.locationKeywordsText" placeholder="e.g. Rhein-Main, Leiden" autocomplete="off" aria-describedby="places-hint" />
            <small class="field-hint" id="places-hint" data-testid="places-hint">A city or a region as postings write it, separated by commas. A posting whose location names one is in scope although none of your countries covers it. Use it for a place this app does not know.</small>
          </div>

          <div class="field">
            <label class="check"><input type="checkbox" name="includeRemoteWithoutArea" data-testid="remote-without-area" [(ngModel)]="form.includeRemoteWithoutArea" (ngModelChange)="remoteDecided = true" aria-describedby="remote-hint" />Count remote roles that do not say where they can be done from</label>
            <small class="field-hint" id="remote-hint" data-testid="remote-hint">
              Such a posting is listed as remote with its area not stated. It is never counted as being in one of your countries, and each discovery says how many there were.
              @if (p.includeRemoteWithoutArea === null) { You have not decided this yet; they count until you clear the box and save. }
            </small>
          </div>

          <div class="field">
            <label class="field-label" for="priority-countries">Priority countries</label>
            <p-multiselect inputId="priority-countries" name="priorityCountries" [(ngModel)]="form.priorityCountries" [options]="searchedCountries()" display="chip" placeholder="No priority" appendTo="body" />
            <small class="field-hint" data-testid="priority-hint">
              A posting in a priority country ranks before the same posting elsewhere.
              @if (!form.priorityCountries.length && !form.preferredCountries.length && p.defaults.priorityCountries.length) { None chosen, so the starting priorities apply: {{ list(p.defaults.priorityCountries) }}. }
            </small>
          </div>

          <div class="field" role="group" aria-labelledby="work-modes-heading">
            <span class="field-label" id="work-modes-heading">Work modes you accept</span>
            <div class="row modes">
              @for (mode of workModeOptions; track mode.value) {
                <label class="check"><input type="checkbox" [name]="'workMode' + mode.value" [checked]="form.workModes.includes(mode.value)" (change)="toggleWorkMode(mode.value, $event)" />{{ mode.label }}</label>
              }
            </div>
            <span class="field-hint">A posting that names a mode you accept ranks higher. None ticked means no preference.</span>
          </div>

          <div class="field">
            <label class="field-label" for="f-minimumSkillMatch">Minimum skill match (%)</label>
            <input class="percent" id="f-minimumSkillMatch" pInputText type="text" inputmode="numeric" autocomplete="off" name="minimumSkillCoveragePercent" [(ngModel)]="form.minimumSkillCoveragePercent" [placeholder]="'' + p.defaults.minimumSkillCoveragePercent" aria-describedby="minimum-hint" [attr.aria-invalid]="minimumInvalid() ? 'true' : null" />
            @if (minimumInvalid()) { <small class="field-error" role="alert" data-testid="minimum-error">Enter a whole number from 0 to 100, or leave the field empty.</small> }
            <small class="field-hint" id="minimum-hint" data-testid="minimum-hint">
              Discovery imports a posting when at least this share of the skills it names are among your verified skills. Postings below it are counted and the closest are shown, so none is left out without a word. 0 imports every posting in scope.
              @if (p.minimumSkillCoveragePercent === null) { While the field is empty, the starting value from the app's configuration applies: {{ p.defaults.minimumSkillCoveragePercent }}%. It is not written into your data. }
              @else { Empty the field and save to go back to the starting value of {{ p.defaults.minimumSkillCoveragePercent }}%. }
            </small>
          </div>

          <div class="field">
            <label class="field-label" for="f-minimumFit">Minimum fit score</label>
            <input class="percent" id="f-minimumFit" pInputText type="text" inputmode="numeric" autocomplete="off" name="minimumFitScore" [(ngModel)]="form.minimumFitScore" [placeholder]="'' + p.defaults.minimumFitScore" aria-describedby="fit-hint" [attr.aria-invalid]="fitInvalid() ? 'true' : null" />
            @if (fitInvalid()) { <small class="field-error" role="alert" data-testid="fit-error">Enter a whole number from 0 to 100, or leave the field empty.</small> }
            <small class="field-hint" id="fit-hint" data-testid="fit-hint">
              An analysed job is marked as qualified when its fit score reaches this number. The score is worked out by fixed rules from the job's analysis, your verified skills and these preferences, and the job page shows how. A change applies from the next time a score is worked out: a job that is analysed already keeps its status until you analyse it again or update its score on its page.
              @if (p.minimumFitScore === null || p.minimumFitScore === undefined) { While the field is empty, the starting value from the app's configuration applies: {{ p.defaults.minimumFitScore }}. It is not written into your data. }
              @else { Empty the field and save to go back to the starting value of {{ p.defaults.minimumFitScore }}. }
            </small>
          </div>

          <div class="field">
            <label class="field-label" for="sponsorship-mode">Visa sponsorship</label>
            <p-select inputId="sponsorship-mode" name="sponsorshipMode" [(ngModel)]="form.sponsorshipMode" [options]="sponsorshipModeOptions" optionLabel="label" optionValue="value" appendTo="body" />
            <small class="field-hint" data-testid="sponsorship-mode-hint">{{ sponsorshipModeMeaning() }} The setting decides which postings discovery imports and which jobs the Jobs list shows first; no job is hidden for good. What a posting says about sponsorship never says whether you would be granted a visa.</small>
          </div>

          @if (knownSources().length) {
            <div class="field" role="group" aria-labelledby="sources-heading" data-testid="sources">
              <span class="field-label" id="sources-heading">Job sources to ask</span>
              <div class="row modes">
                @for (source of knownSources(); track source) {
                  <label class="check"><input type="checkbox" [name]="'source' + source" [checked]="!form.disabledSources.includes(source)" (change)="toggleSource(source, $event)" />{{ source }}</label>
                }
              </div>
              <small class="field-hint" data-testid="sources-hint">
                Discovery asks the sources that are ticked. One that is not ticked is not asked, and each discovery names it.
                @if (form.disabledSources.length === knownSources().length) { None is ticked, so a discovery would ask no source and find nothing. }
              </small>
              @if (goneSources().length) {
                <small class="field-hint" data-testid="gone-sources">A switch is saved for {{ list(goneSources()) }}, which this version of the app does not have. It is taken out when you save.</small>
              }
            </div>
          }

          <div class="field">
            <label class="field-label" for="f-linkedInProfileUrl">LinkedIn profile URL</label>
            <input id="f-linkedInProfileUrl" pInputText name="linkedInProfileUrl" [(ngModel)]="form.linkedInProfileUrl" placeholder="https://www.linkedin.com/in/..." />
            <small class="field-hint">A URL you enter here always takes priority. A LinkedIn URL written in your resume is used only after you accept it in the resume import review.</small>
          </div>

          <div class="alert info compact">
            <span class="material-symbols-rounded" aria-hidden="true">person_search</span>
            <span>
              Effective LinkedIn URL: <span class="mono">{{ p.effectiveLinkedInProfileUrl || 'not available yet' }}</span>
              @if (p.resumeLinkedInProfileUrl) {
                <span class="small"> · From your resume: <span class="mono">{{ p.resumeLinkedInProfileUrl }}</span></span>
              }
            </span>
          </div>

          <div class="field">
            <label class="field-label" for="f-salaryExpectation">Salary expectation</label>
            <input id="f-salaryExpectation" pInputText name="salaryExpectation" [(ngModel)]="form.salaryExpectation" placeholder="e.g. €85,000 or £75,000" />
          </div>

          <div class="field">
            <label class="field-label" for="f-workAuthorization">Work authorization</label>
            <textarea id="f-workAuthorization" pTextarea name="workAuthorization" [(ngModel)]="form.workAuthorization" rows="2" placeholder="e.g. Requires visa sponsorship / Eligible to work across the EU"></textarea>
          </div>

          <!-- Phase 4, step 4.5: what is usual differs by country, and what a resume carries is the user's choice. -->
          <div class="field" role="group" aria-labelledby="personal-details-heading" data-testid="personal-details">
            <span class="field-label" id="personal-details-heading">Personal details on your resume</span>
            <div class="row modes">
              @for (detail of personalDetailOptions; track detail.key) {
                <label class="check"><input type="checkbox" [name]="'detail-' + detail.key" [checked]="form.resumePersonalDetails.includes(detail.key)" (change)="toggleDetail(detail.key, $event)" />{{ detail.label }}</label>
              }
            </div>
            <small class="field-hint" data-testid="personal-details-hint">None is chosen unless you choose it, and the app never adds one to a resume. When a resume states one you have not chosen, its approval says so, with what is usual in the job's country.</small>
          </div>

          @if (error()) { <div class="alert error" role="alert" data-testid="preferences-error"><span class="material-symbols-rounded" aria-hidden="true">error</span><span>{{ error() }}</span></div> }

          <div class="row between">
            <span class="muted small">These values are saved locally in the app data directory.</span>
            <button pButton type="submit" [disabled]="busy()">Save job preferences</button>
          </div>
        </form>
      </section>
    } @else if (error()) {
      <section class="card" data-testid="job-search-preferences">
        <div class="card-title"><span class="material-symbols-rounded" aria-hidden="true">travel_explore</span>Job search preferences</div>
        <div class="alert error" role="alert" data-testid="preferences-error"><span class="material-symbols-rounded" aria-hidden="true">error</span><span class="grow">{{ error() }}</span><button pButton text type="button" (click)="reload()">Try again</button></div>
      </section>
    } @else {
      <app-loading-skeleton variant="form" [rows]="5" label="Loading job search preferences" />
    }
  `,
  styles: [`
    .intro { margin-bottom: 1rem; }
    .role { display: grid; grid-template-columns: minmax(0, 2fr) minmax(0, 3fr) auto; gap: .35rem .75rem; align-items: end; }
    .role .field-error { grid-column: 1 / -1; }
    .field-error { font-size: .75rem; color: var(--ajh-danger); }
    .row > .field-hint { font-size: .75rem; color: var(--ajh-muted); }
    .percent { max-width: 8rem; }
    .modes { gap: .5rem 1.5rem; }
    .check { display: inline-flex; align-items: center; gap: .45rem; min-height: 2rem; cursor: pointer; }
    .alert.compact { padding: .7rem .85rem; align-items: center; flex-wrap: wrap; }
    @media (max-width: 720px) {
      .role { grid-template-columns: minmax(0, 1fr) auto; }
      .role > .field { grid-column: 1; }
      .role > button { grid-column: 2; grid-row: 1; }
    }
  `]
})
export class JobSearchPreferencesComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  /** Whether remote roles without a place are the user's own decision: saved before, or changed in the form now. */
  remoteDecided = false;

  /** What the API returned last: what is saved, the starting values and what a search uses. */
  readonly preferences = signal<JobSearchPreferences | null>(null);
  readonly roles = signal<RoleRow[]>([]);
  readonly busy = signal(false);
  readonly error = signal('');

  form = {
    preferredCountries: [] as string[], priorityCountries: [] as string[], workModes: [] as WorkMode[],
    // As typed: see isEmpty.
    minimumSkillCoveragePercent: '', minimumFitScore: '', sponsorshipMode: 'RELAXED' as SponsorshipMode,
    includeRemoteWithoutArea: true, locationKeywordsText: '',
    // The sources that are not ticked.
    disabledSources: [] as string[],
    // The personal details the user chose to have on a resume.
    resumePersonalDetails: [] as string[],
    linkedInProfileUrl: '', salaryExpectation: '', workAuthorization: ''
  };

  readonly personalDetailOptions = [
    { key: 'photo', label: 'Photo' }, { key: 'dateOfBirth', label: 'Date of birth' }, { key: 'nationality', label: 'Nationality' }, { key: 'maritalStatus', label: 'Marital status' }
  ];

  readonly sponsorshipModeOptions = SPONSORSHIP_MODES.map(mode => ({ label: mode.label, value: mode.value }));
  readonly workModeOptions: { label: string; value: WorkMode }[] = [
    { label: 'Remote', value: 'Remote' }, { label: 'Hybrid', value: 'Hybrid' }, { label: 'On-site', value: 'Onsite' }
  ];
  private nextRoleId = 1;

  constructor() { void this.reload(); }

  /** Reads the preferences again and replaces what is in the form. */
  async reload(): Promise<void> {
    this.error.set('');
    try { this.show(await this.api.jobSearchPreferences()); }
    catch (e) { this.error.set(describeError(e) || 'The job search preferences could not be loaded.'); }
  }

  sponsorshipModeMeaning(): string { return describeSponsorshipMode(this.form.sponsorshipMode); }
  names(families: RoleFamily[]): string { return listed(families.map(family => family.name)); }
  list(values: string[]): string { return listed(values); }

  /** Whether the form holds a role of the user's own. Without one, the starting roles are what a search uses. */
  hasNamedRole(): boolean { return this.roles().some(role => !!role.name.trim()); }

  /** A row with aliases and no name cannot be saved, and is not dropped without a word either. */
  nameless(role: RoleRow): boolean { return !role.name.trim() && splitAliases(role.aliasesText).length > 0; }

  /** An empty field is not a mistake: it means that the user has no minimum of their own. */
  minimumEmpty(): boolean { return isEmpty(this.form.minimumSkillCoveragePercent); }
  minimumInvalid(): boolean { return !isEmpty(this.form.minimumSkillCoveragePercent) && !isWholePercent(this.form.minimumSkillCoveragePercent); }
  fitEmpty(): boolean { return isEmpty(this.form.minimumFitScore); }
  fitInvalid(): boolean { return !isEmpty(this.form.minimumFitScore) && !isWholePercent(this.form.minimumFitScore); }

  /**
   * The countries to choose from: those the app can tell from a location, which the API names, and beside them any
   * that is saved or is a starting value. Set when the preferences arrive, so that the list is one list and not a
   * new one at every look.
   */
  readonly countryOptions = signal<string[]>([]);

  /** The countries a search covers: the chosen ones, or the starting ones while none is chosen. A priority is one of them. */
  searchedCountries(): string[] {
    return this.form.preferredCountries.length ? this.form.preferredCountries : this.preferences()?.defaults.countries ?? [];
  }

  setCountries(countries: string[] | null): void {
    this.form.preferredCountries = countries ?? [];
    // A priority whose country is no longer searched goes with the country.
    const searched = this.searchedCountries();
    this.form.priorityCountries = this.form.priorityCountries.filter(country => searched.includes(country));
  }

  toggleWorkMode(mode: WorkMode, event: Event): void {
    const chosen = (event.target as HTMLInputElement).checked;
    this.form.workModes = this.workModeOptions.map(option => option.value)
      .filter(value => value === mode ? chosen : this.form.workModes.includes(value));
  }

  /** The job sources of the app, in the order they are asked. */
  knownSources(): string[] { return this.preferences()?.knownSources ?? []; }

  /** Sources that a saved switch names and this version of the app does not have. The API takes no such name, so they go with the next save. */
  goneSources(): string[] {
    const known = this.knownSources();
    return (this.preferences()?.disabledSources ?? []).filter(source => !known.includes(source));
  }

  toggleSource(source: string, event: Event): void {
    const asked = (event.target as HTMLInputElement).checked;
    this.form.disabledSources = this.knownSources().filter(name => name === source ? !asked : this.form.disabledSources.includes(name));
  }

  toggleDetail(key: string, event: Event): void {
    const chosen = (event.target as HTMLInputElement).checked;
    this.form.resumePersonalDetails = this.personalDetailOptions.map(option => option.key)
      .filter(value => value === key ? chosen : this.form.resumePersonalDetails.includes(value));
  }

  addRole(): void { this.roles.update(rows => [...rows, this.row('', '')]); }
  /**
   * Takes a row away. The button that was pressed goes with it, so the keyboard focus is put on the button of the row
   * that takes its place, or of the last row, or on "Add a role" when no row is left.
   */
  removeRole(id: number): void {
    const index = this.roles().findIndex(row => row.id === id);
    this.roles.update(rows => rows.filter(row => row.id !== id));
    const rows = this.roles();
    const target = rows.length ? `#role-remove-${rows[Math.min(Math.max(index, 0), rows.length - 1)].id}` : '[data-testid="add-role"]';
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(target)?.focus(), { injector: this.injector });
  }

  /** Puts the starting roles into the form as the user's own, to be changed and saved. Nothing is saved by this. */
  copyStartingRoles(): void {
    const starting = this.preferences()?.defaults.roleFamilies ?? [];
    this.roles.set(starting.map(family => this.row(family.name, family.aliases.join(', '))));
  }

  async save(): Promise<void> {
    const nameless = this.roles().some(role => this.nameless(role));
    if (nameless || this.minimumInvalid() || this.fitInvalid()) {
      this.error.set(['Nothing was saved.', nameless ? 'A role with aliases needs a name.' : '', this.minimumInvalid() ? 'The minimum skill match is a whole number from 0 to 100.' : '',
        this.fitInvalid() ? 'The minimum fit score is a whole number from 0 to 100.' : ''].filter(Boolean).join(' '));
      return;
    }

    this.busy.set(true);
    this.error.set('');
    try {
      const body: JobSearchPreferencesUpdate = {
        preferredCountries: this.form.preferredCountries,
        priorityCountries: this.form.priorityCountries,
        // One role per row: a row is never joined with another, so two roles stay two roles however often the form is saved.
        roleFamilies: this.roles().filter(role => role.name.trim()).map(role => ({ name: role.name.trim(), aliases: splitAliases(role.aliasesText) })),
        workModes: this.form.workModes,
        sponsorshipMode: this.form.sponsorshipMode,
        locationKeywords: splitAliases(this.form.locationKeywordsText),
        // Only the URL the user entered belongs here; saving the form must not turn a resume's URL into theirs.
        linkedInProfileUrl: this.form.linkedInProfileUrl.trim() || null,
        salaryExpectation: this.form.salaryExpectation.trim() || null,
        workAuthorization: this.form.workAuthorization.trim() || null,
        resumePersonalDetails: this.form.resumePersonalDetails
      };
      // A number in the field is the user's own minimum. An empty field takes a saved one away, and says nothing when
      // none was saved: saving a role must not make the starting value the user's.
      if (!this.minimumEmpty()) body.minimumSkillCoveragePercent = Number(this.form.minimumSkillCoveragePercent);
      else if (this.preferences()?.minimumSkillCoveragePercent != null) body.resetMinimumSkillCoveragePercent = true;
      // The same for the fit score from which a job is marked as qualified.
      if (!this.fitEmpty()) body.minimumFitScore = Number(this.form.minimumFitScore);
      else if (this.preferences()?.minimumFitScore != null) body.resetMinimumFitScore = true;
      // The box is sent once it is the user's decision, not while it only shows what a search does without one.
      if (this.remoteDecided) body.includeRemoteWithoutArea = this.form.includeRemoteWithoutArea;
      // The switches are sent when there are sources to switch. The form holds only names the app has: it takes no other.
      if (this.knownSources().length) body.disabledSources = this.form.disabledSources;
      const saved = await this.api.updateJobSearchPreferences(body);
      this.show(saved);
      this.notify.success('Job search preferences saved.');
    } catch (e) {
      this.error.set(describeError(e) || 'The job search preferences could not be saved.');
    } finally {
      this.busy.set(false);
    }
  }

  private show(p: JobSearchPreferences): void {
    this.preferences.set(p);
    const known = p.knownCountries ?? [];
    const extra = [...p.defaults.countries, ...p.preferredCountries];
    this.countryOptions.set([...known, ...extra.filter((country, index) => !known.includes(country) && extra.indexOf(country) === index)]);
    // A role that was in the form keeps its row, so that the field the user is in stays where it is after a save.
    const before = this.roles();
    const kept = new Set<number>();
    this.roles.set(p.roleFamilies.map(family => {
      const same = before.find(row => !kept.has(row.id) && row.name.trim().toLowerCase() === family.name.toLowerCase());
      if (same) kept.add(same.id);
      return { id: same?.id ?? this.nextRoleId++, name: family.name, aliasesText: family.aliases.join(', ') };
    }));
    this.remoteDecided = p.includeRemoteWithoutArea !== null && p.includeRemoteWithoutArea !== undefined;
    this.form = {
      preferredCountries: [...p.preferredCountries],
      priorityCountries: [...p.priorityCountries],
      workModes: [...p.workModes],
      // The user's own number, or nothing: the starting value is shown beside the field, not in it.
      minimumSkillCoveragePercent: p.minimumSkillCoveragePercent == null ? '' : String(p.minimumSkillCoveragePercent),
      minimumFitScore: p.minimumFitScore == null ? '' : String(p.minimumFitScore),
      sponsorshipMode: p.sponsorshipMode ?? 'RELAXED',
      // What a search does now: the user's own decision, or that such roles count while there is none.
      includeRemoteWithoutArea: p.includeRemoteWithoutArea ?? p.effective.includeRemoteWithoutArea ?? true,
      locationKeywordsText: (p.locationKeywords ?? []).join(', '),
      // In the order of the app, and without a switch that is saved for a source the app no longer has: there is no box for it.
      disabledSources: (p.knownSources ?? []).filter(source => (p.disabledSources ?? []).includes(source)),
      resumePersonalDetails: [...(p.resumePersonalDetails ?? [])],
      linkedInProfileUrl: p.linkedInProfileUrl ?? '',
      salaryExpectation: p.salaryExpectation ?? '',
      workAuthorization: p.workAuthorization ?? ''
    };
  }

  private row(name: string, aliasesText: string): RoleRow { return { id: this.nextRoleId++, name, aliasesText }; }
}
