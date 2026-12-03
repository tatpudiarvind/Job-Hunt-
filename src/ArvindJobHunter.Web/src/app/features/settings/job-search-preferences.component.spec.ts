import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { JobSearchPreferences, RoleFamily } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { JobSearchPreferencesComponent, listed, splitAliases } from './job-search-preferences.component';

const startingRoles: RoleFamily[] = [{ name: 'Software Engineer', aliases: ['Software Developer'] }, { name: 'Backend Engineer', aliases: [] }];

/** What the API answers. By default nothing is saved, and the configuration has starting values. */
function preferences(saved: Partial<JobSearchPreferences> = {}, starting = true): JobSearchPreferences {
  const defaults = saved.defaults ?? (starting
    ? { roleFamilies: startingRoles, countries: ['United Kingdom', 'Germany', 'Netherlands'], priorityCountries: ['Germany'], minimumSkillCoveragePercent: 60, minimumFitScore: 60 }
    : { roleFamilies: [], countries: [], priorityCountries: [], minimumSkillCoveragePercent: 60, minimumFitScore: 60 });
  const usesStarting = defaults.roleFamilies.length > 0 || defaults.countries.length > 0;
  const roleFamilies = saved.roleFamilies ?? [];
  const preferredCountries = saved.preferredCountries ?? [];
  return {
    preferredCountries, priorityCountries: [], linkedInProfileUrl: null, resumeLinkedInProfileUrl: null, effectiveLinkedInProfileUrl: null,
    preferredRoles: roleFamilies.map(family => family.name), roleFamilies, workMode: null, workModes: [], salaryExpectation: null, workAuthorization: null,
    sponsorshipMode: 'RELAXED', minimumSkillCoveragePercent: null, minimumFitScore: null, includeRemoteWithoutArea: null, locationKeywords: [],
    knownCountries: ['United Kingdom', 'Germany', 'Netherlands', 'Ireland', 'France', 'United States', 'Other European Countries'], defaults,
    knownSources: ['Greenhouse', 'Lever', 'Arbeitnow'], disabledSources: [],
    effective: {
      roleFamilies: roleFamilies.length ? roleFamilies : defaults.roleFamilies, rolesAreDefaults: !roleFamilies.length && usesStarting,
      countries: preferredCountries.length ? preferredCountries : defaults.countries, countriesAreDefaults: !preferredCountries.length && usesStarting,
      priorityCountries: saved.priorityCountries ?? (preferredCountries.length ? [] : defaults.priorityCountries), workModes: saved.workModes ?? [],
      minimumSkillCoveragePercent: saved.minimumSkillCoveragePercent ?? defaults.minimumSkillCoveragePercent,
      minimumSkillCoverageIsDefault: (saved.minimumSkillCoveragePercent ?? null) === null,
      minimumFitScore: saved.minimumFitScore ?? defaults.minimumFitScore, minimumFitScoreIsDefault: (saved.minimumFitScore ?? null) === null,
      includeRemoteWithoutArea: saved.includeRemoteWithoutArea ?? true, locationKeywords: saved.locationKeywords ?? [],
      // In these tests every country the form does not offer is one the app does not know.
      countriesMatchedByNameOnly: (preferredCountries.length ? preferredCountries : defaults.countries).filter(country => country === 'Japan' || country === 'Atlantis')
    },
    ...saved
  };
}

describe('JobSearchPreferencesComponent', () => {
  let api: { jobSearchPreferences: ReturnType<typeof vi.fn>; updateJobSearchPreferences: ReturnType<typeof vi.fn> };
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<JobSearchPreferencesComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function open(answer: JobSearchPreferences): Promise<void> {
    api.jobSearchPreferences.mockResolvedValue(answer);
    // Saving answers with what was sent, as the API does. What a search uses is worked out again from it.
    api.updateJobSearchPreferences.mockImplementation(async body => {
      const { effective: _, ...before } = answer;
      // A setting the request leaves out stays as it was; taking the minimum away leaves none saved.
      const { resetMinimumSkillCoveragePercent: reset, resetMinimumFitScore: resetFit, ...named } = body;
      return preferences({ ...before, ...named, ...(reset ? { minimumSkillCoveragePercent: null } : {}), ...(resetFit ? { minimumFitScore: null } : {}), preferredRoles: body.roleFamilies.map((family: RoleFamily) => family.name) });
    });
    fixture = TestBed.createComponent(JobSearchPreferencesComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  }

  const rows = () => Array.from(page.querySelectorAll<HTMLElement>('[data-testid="role-row"]'));
  const inputs = (row: HTMLElement) => Array.from(row.querySelectorAll<HTMLInputElement>('input'));
  const text = (testId: string) => page.querySelector(`[data-testid="${testId}"]`)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
  const sent = () => api.updateJobSearchPreferences.mock.calls.at(-1)![0];

  async function type(input: HTMLInputElement, value: string): Promise<void> {
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await settle();
  }

  async function click(selector: string): Promise<void> {
    page.querySelector<HTMLElement>(selector)!.click();
    await settle();
  }

  async function submit(): Promise<void> {
    page.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
  }

  beforeAll(() => vi.stubGlobal('ResizeObserver', class { observe(): void { } unobserve(): void { } disconnect(): void { } }));
  afterAll(() => vi.unstubAllGlobals());

  beforeEach(() => {
    api = { jobSearchPreferences: vi.fn(), updateJobSearchPreferences: vi.fn() };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [JobSearchPreferencesComponent],
      providers: [providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  describe('roles', () => {
    const saved = [{ name: 'Backend Engineer', aliases: ['Backend Developer', 'API Engineer'] }, { name: 'Platform Engineer', aliases: [] }];

    it('shows each saved role in a row of its own, with its aliases', async () => {
      await open(preferences({ roleFamilies: saved }));

      expect(rows().map(row => inputs(row).map(input => input.value))).toEqual([['Backend Engineer', 'Backend Developer, API Engineer'], ['Platform Engineer', '']]);
      // Every field has a label of its own.
      expect(rows().every(row => inputs(row).every(input => !!page.querySelector(`label[for="${input.id}"]`)))).toBe(true);
      expect(text('starting-roles')).toBeNull();
    });

    it('keeps two roles as two roles, however often the form is saved', async () => {
      // R11: the roles were loaded joined by commas and split at line breaks when saved, so the second save made one role of two.
      await open(preferences({ roleFamilies: saved }));

      await submit();
      await submit();
      await submit();

      expect(api.updateJobSearchPreferences).toHaveBeenCalledTimes(3);
      for (const [body] of api.updateJobSearchPreferences.mock.calls) expect(body.roleFamilies).toEqual(saved);
      expect(rows().map(row => inputs(row)[0].value)).toEqual(['Backend Engineer', 'Platform Engineer']);
      expect(notify.success).toHaveBeenCalledWith('Job search preferences saved.');
    });

    it('adds a role with the aliases typed for it, and leaves a row that was left blank out', async () => {
      await open(preferences({ roleFamilies: [saved[1]] }));

      await click('[data-testid="add-role"]');
      await click('[data-testid="add-role"]');
      await type(inputs(rows()[1])[0], '  .NET Developer ');
      await type(inputs(rows()[1])[1], 'C# Developer, c# developer; ASP.NET Core,, ');
      await submit();

      expect(sent().roleFamilies).toEqual([{ name: 'Platform Engineer', aliases: [] }, { name: '.NET Developer', aliases: ['C# Developer', 'ASP.NET Core'] }]);
    });

    it('removes the role whose button is pressed, and names the role on the button', async () => {
      await open(preferences({ roleFamilies: saved }));
      const remove = rows()[0].querySelector<HTMLButtonElement>('button')!;
      expect(remove.getAttribute('aria-label')).toBe('Remove role Backend Engineer');

      remove.click();
      await settle();
      await submit();

      expect(rows().length).toBe(1);
      expect(sent().roleFamilies).toEqual([{ name: 'Platform Engineer', aliases: [] }]);
    });

    it('puts the keyboard focus on the row that takes the place of a removed one, and on "Add a role" when none is left', async () => {
      // Second review, issue 11: the button that was pressed went with its row, and the focus with it.
      await open(preferences({ roleFamilies: [...saved, { name: 'Data Engineer', aliases: [] }] }));
      const removeButton = (row: HTMLElement) => row.querySelector<HTMLButtonElement>('button')!;

      removeButton(rows()[1]).focus();
      removeButton(rows()[1]).click();
      await settle();
      // The third row moved up into the place of the second.
      expect(document.activeElement).toBe(removeButton(rows()[1]));
      expect(removeButton(rows()[1]).getAttribute('aria-label')).toBe('Remove role Data Engineer');

      removeButton(rows()[1]).click();
      await settle();
      // The last row went: the one before it is the last now.
      expect(document.activeElement).toBe(removeButton(rows()[0]));

      removeButton(rows()[0]).click();
      await settle();
      expect(rows().length).toBe(0);
      expect(document.activeElement).toBe(page.querySelector('[data-testid="add-role"]'));
    });

    it('keeps each role in its row when the form is saved, so the field in use keeps the focus', async () => {
      await open(preferences({ roleFamilies: saved }));
      const field = inputs(rows()[1])[1];
      field.focus();
      await type(field, 'SRE, Infrastructure Engineer');

      await submit();

      // The rows were made anew on every save, which took the focus out of the form.
      expect(inputs(rows()[1])[1]).toBe(field);
      expect(document.activeElement).toBe(field);
      expect(field.value).toBe('SRE, Infrastructure Engineer');
    });

    it('does not save aliases that have no role name, and says which row is wrong', async () => {
      await open(preferences({ roleFamilies: [saved[1]] }));
      await click('[data-testid="add-role"]');
      await type(inputs(rows()[1])[1], 'C# Developer');

      await submit();

      expect(api.updateJobSearchPreferences).not.toHaveBeenCalled();
      expect(rows()[1].querySelector('[data-testid="role-error"]')!.textContent).toBe('Give this role a name, or remove the row.');
      expect(rows()[0].querySelector('[data-testid="role-error"]')).toBeNull();
      expect(text('preferences-error')).toContain('Nothing was saved. A role with aliases needs a name.');
    });

    it('says which starting roles a search uses while the user has none, and names where they come from', async () => {
      await open(preferences());

      expect(rows().length).toBe(0);
      expect(text('starting-roles')).toContain("Until you save one, discovery uses the starting values from the app's configuration: Software Engineer, Backend Engineer.");
      expect(text('no-roles')).toBeNull();
    });

    it('copies the starting roles into the form to be changed, and saves nothing by that', async () => {
      await open(preferences());

      await click('[data-testid="copy-starting-roles"]');

      expect(rows().map(row => inputs(row).map(input => input.value))).toEqual([['Software Engineer', 'Software Developer'], ['Backend Engineer', '']]);
      expect(api.updateJobSearchPreferences).not.toHaveBeenCalled();
      // They are in the form now, so the page no longer says that the user has none.
      expect(text('starting-roles')).toBeNull();
    });

    it('makes up no role when the configuration has none', async () => {
      await open(preferences({}, false));

      expect(text('starting-roles')).toBeNull();
      expect(text('no-roles')).toBe('No role is saved, so postings are ranked by your verified skills and the current role of your profile.');
    });
  });

  describe('countries', () => {
    it('says which starting countries are searched while none is chosen', async () => {
      await open(preferences());

      expect(text('countries-hint')).toBe("None chosen. Until you choose, discovery looks in the starting values from the app's configuration: United Kingdom, Germany, Netherlands.");
      expect(text('priority-hint')).toContain('None chosen, so the starting priorities apply: Germany.');
      // A priority is chosen among the countries that are searched.
      expect(fixture.componentInstance.searchedCountries()).toEqual(['United Kingdom', 'Germany', 'Netherlands']);
    });

    it('says that every country is considered when none is chosen and the configuration has none', async () => {
      await open(preferences({}, false));

      expect(text('countries-hint')).toBe('None chosen, so postings from every country are considered.');
      expect(text('priority-hint')).toBe('A posting in a priority country ranks before the same posting elsewhere.');
      expect(fixture.componentInstance.searchedCountries()).toEqual([]);
    });

    it('says that only the chosen countries are searched, and offers them for a priority', async () => {
      await open(preferences({ preferredCountries: ['Ireland', 'Singapore'], priorityCountries: ['Singapore'] }));

      expect(text('countries-hint')).toBe('Discovery looks in these countries only.');
      expect(fixture.componentInstance.searchedCountries()).toEqual(['Ireland', 'Singapore']);
      expect(fixture.componentInstance.form.priorityCountries).toEqual(['Singapore']);
    });

    it('takes a priority away when its country is no longer a target', async () => {
      await open(preferences({ preferredCountries: ['Ireland', 'Singapore'], priorityCountries: ['Ireland', 'Singapore'] }));

      fixture.componentInstance.setCountries(['Ireland', 'Germany']);
      await submit();

      expect(sent().preferredCountries).toEqual(['Ireland', 'Germany']);
      expect(sent().priorityCountries).toEqual(['Ireland']);
    });

    it('offers a saved country and a starting country that are not in its own list', async () => {
      await open(preferences({ preferredCountries: ['Japan'], defaults: { roleFamilies: [], countries: ['Canada', 'Germany'], priorityCountries: [], minimumSkillCoveragePercent: 60, minimumFitScore: 60 } }));

      const options = fixture.componentInstance.countryOptions();
      expect(options).toContain('Japan');
      expect(options).toContain('Canada');
      expect(options.filter(country => country === 'Germany').length).toBe(1);
    });

    it('offers the countries the API names, which are the ones the app can tell from a location', async () => {
      // The form had a list of its own. There is one list now, and it is the API's.
      await open(preferences({}, false));

      expect(fixture.componentInstance.countryOptions()).toEqual(['United Kingdom', 'Germany', 'Netherlands', 'Ireland', 'France', 'United States', 'Other European Countries']);
    });

    it('says which target country is found by its name only, because the app knows no city of it', async () => {
      await open(preferences({ preferredCountries: ['Germany', 'Japan'] }));
      expect(text('by-name-only')).toBe('Japan: this app knows no city and no other name of it, so only postings whose location has the name as it is written here are found.');

      await open(preferences({ preferredCountries: ['Germany'] }));
      expect(text('by-name-only')).toBeNull();
    });
  });

  describe('places and remote roles', () => {
    const places = () => page.querySelector<HTMLInputElement>('#f-locationKeywords')!;
    const remote = () => page.querySelector<HTMLInputElement>('[data-testid="remote-without-area"]')!;

    it('shows the saved places in one field, and saves what is typed as a list without blanks and repeats', async () => {
      await open(preferences({ preferredCountries: ['Germany'], locationKeywords: ['Rhein-Main', 'Leiden'] }));
      expect(places().value).toBe('Rhein-Main, Leiden');
      expect(page.querySelector('label[for="f-locationKeywords"]')!.textContent).toBe('Other places to count');

      await type(places(), ' Rhein-Main , Delft; delft,, ');
      await submit();

      expect(sent().locationKeywords).toEqual(['Rhein-Main', 'Delft']);
      expect(places().value).toBe('Rhein-Main, Delft');
    });

    it('counts remote roles without a place until the user decides, says so, and saves the decision', async () => {
      await open(preferences({ preferredCountries: ['Germany'] }));
      // Nothing is decided: they count, and the form says that this is not the user's own choice yet.
      expect(remote().checked).toBe(true);
      expect(text('remote-hint')).toContain('It is never counted as being in one of your countries');
      expect(text('remote-hint')).toContain('You have not decided this yet; they count until you clear the box and save.');

      remote().click();
      await settle();
      await submit();

      expect(sent().includeRemoteWithoutArea).toBe(false);
      expect(remote().checked).toBe(false);
      expect(text('remote-hint')).not.toContain('You have not decided this yet');
    });

    it('does not save the box as the user\'s decision while it only shows what a search does without one', async () => {
      // Second review, issue 8: any save wrote what the form showed, so adding a role decided this for the user.
      await open(preferences({ preferredCountries: ['Germany'] }));

      await click('[data-testid="add-role"]');
      await type(inputs(rows()[0])[0], 'Backend Engineer');
      await submit();

      expect('includeRemoteWithoutArea' in sent()).toBe(false);
      expect(text('remote-hint')).toContain('You have not decided this yet');
    });

    it('saves the box once the user has changed it, also when it is ticked again', async () => {
      await open(preferences({ preferredCountries: ['Germany'] }));

      remote().click();
      remote().click();
      await settle();
      await submit();

      expect(sent().includeRemoteWithoutArea).toBe(true);
    });

    it('shows a decision to leave such roles out as it was saved', async () => {
      await open(preferences({ preferredCountries: ['Germany'], includeRemoteWithoutArea: false }));

      expect(remote().checked).toBe(false);
      await submit();
      expect(sent().includeRemoteWithoutArea).toBe(false);
    });
  });

  it('saves the work modes that are ticked, always in the same order', async () => {
    await open(preferences({ workModes: ['Hybrid'] }));
    // The boxes of the work modes: the form has another box since step 2.3, for remote roles that name no place.
    const boxes = () => Array.from(page.querySelectorAll<HTMLInputElement>('[aria-labelledby="work-modes-heading"] input[type="checkbox"]'));
    expect(boxes().map(box => [box.closest('label')!.textContent!.trim(), box.checked])).toEqual([['Remote', false], ['Hybrid', true], ['On-site', false]]);

    boxes()[2].click();
    boxes()[0].click();
    boxes()[1].click();
    await settle();
    await submit();

    expect(sent().workModes).toEqual(['Remote', 'Onsite']);
  });

  describe('minimum skill match', () => {
    const field = () => page.querySelector<HTMLInputElement>('#f-minimumSkillMatch')!;

    it('leaves the field empty while the user has no minimum, shows the starting value beside it, and says that postings below it are not dropped without a word', async () => {
      await open(preferences());

      expect(field().value).toBe('');
      expect(field().placeholder).toBe('60');
      expect(text('minimum-hint')).toContain("While the field is empty, the starting value from the app's configuration applies: 60%. It is not written into your data.");
      expect(text('minimum-hint')).toContain('Postings below it are counted and the closest are shown, so none is left out without a word.');
    });

    it('does not write the starting value into the user\'s data when something else is saved', async () => {
      // Second review, issue 8: the field held the starting value and every save sent it, so adding a role made 60 the
      // user's own minimum, with no way back.
      await open(preferences());

      await click('[data-testid="add-role"]');
      await type(inputs(rows()[0])[0], 'Backend Engineer');
      await submit();

      expect('minimumSkillCoveragePercent' in sent()).toBe(false);
      expect('resetMinimumSkillCoveragePercent' in sent()).toBe(false);
      expect(field().value).toBe('');
      expect(text('minimum-hint')).toContain('While the field is empty');
    });

    it('saves the number the user enters, and says how to go back to the starting value', async () => {
      await open(preferences());

      await type(field(), '45');
      await submit();

      expect(sent().minimumSkillCoveragePercent).toBe(45);
      expect('resetMinimumSkillCoveragePercent' in sent()).toBe(false);
      expect(field().value).toBe('45');
      expect(text('minimum-hint')).toContain('Empty the field and save to go back to the starting value of 60%.');
      expect(text('minimum-hint')).not.toContain('While the field is empty');
    });

    it('is a text field with a number keyboard, and takes a number with blanks around it', async () => {
      await open(preferences());
      expect(field().type).toBe('text');
      expect(field().getAttribute('inputmode')).toBe('numeric');

      await type(field(), ' 45 ');
      await submit();

      expect(sent().minimumSkillCoveragePercent).toBe(45);
    });

    it('takes a saved minimum away when the field is emptied, so that the starting value applies again', async () => {
      await open(preferences({ minimumSkillCoveragePercent: 50 }));
      expect(field().value).toBe('50');

      await type(field(), '');
      await submit();

      expect(sent().resetMinimumSkillCoveragePercent).toBe(true);
      expect('minimumSkillCoveragePercent' in sent()).toBe(false);
      expect(field().value).toBe('');
      expect(text('minimum-hint')).toContain('While the field is empty');
    });

    // Review 3: the field was a number field, which hands over nothing for text it cannot read. "abc" was then taken
    // for a field that was emptied, and the saved minimum was taken away.
    it.each(['45.5', '101', '-1', 'abc', '45%', '1e1', '4 5'])('does not save "%s", and says what is expected', async entered => {
      await open(preferences({ minimumSkillCoveragePercent: 50 }));

      await type(field(), entered);
      await submit();

      expect(api.updateJobSearchPreferences).not.toHaveBeenCalled();
      expect(text('minimum-error')).toBe('Enter a whole number from 0 to 100, or leave the field empty.');
      expect(field().getAttribute('aria-invalid')).toBe('true');
      expect(text('preferences-error')).toContain('The minimum skill match is a whole number from 0 to 100.');
    });
  });

  describe('minimum fit score', () => {
    const field = () => page.querySelector<HTMLInputElement>('#f-minimumFit')!;

    it('leaves the field empty while the user has none, shows the starting value beside it, and says what the number decides and from when', async () => {
      await open(preferences({ defaults: { roleFamilies: [], countries: [], priorityCountries: [], minimumSkillCoveragePercent: 60, minimumFitScore: 72 } }));

      expect(field().value).toBe('');
      expect(field().placeholder).toBe('72');
      expect(text('fit-hint')).toContain('An analysed job is marked as qualified when its fit score reaches this number.');
      expect(text('fit-hint')).toContain('worked out by fixed rules');
      expect(text('fit-hint')).toContain('a job that is analysed already keeps its status until you analyse it again');
      expect(text('fit-hint')).toContain("While the field is empty, the starting value from the app's configuration applies: 72. It is not written into your data.");
    });

    it('does not write the starting value into the user\'s data when something else is saved', async () => {
      await open(preferences());

      await click('[data-testid="add-role"]');
      await type(inputs(rows()[0])[0], 'Backend Engineer');
      await submit();

      expect('minimumFitScore' in sent()).toBe(false);
      expect('resetMinimumFitScore' in sent()).toBe(false);
      expect(field().value).toBe('');
    });

    it('saves the number the user enters, apart from the minimum skill match, and says how to go back', async () => {
      await open(preferences());

      await type(field(), '70');
      await submit();

      expect(sent().minimumFitScore).toBe(70);
      expect('resetMinimumFitScore' in sent()).toBe(false);
      // The other minimum is another setting, and is left alone.
      expect('minimumSkillCoveragePercent' in sent()).toBe(false);
      expect(field().value).toBe('70');
      expect(text('fit-hint')).toContain('Empty the field and save to go back to the starting value of 60.');
      expect(text('fit-hint')).not.toContain('While the field is empty');
    });

    it('takes a saved score away when the field is emptied, so that the starting value applies again', async () => {
      await open(preferences({ minimumFitScore: 70 }));
      expect(field().value).toBe('70');

      await type(field(), '');
      await submit();

      expect(sent().resetMinimumFitScore).toBe(true);
      expect('minimumFitScore' in sent()).toBe(false);
      expect(field().value).toBe('');
      expect(text('fit-hint')).toContain('While the field is empty');
    });

    it.each(['70.5', '101', '-1', 'abc', '70%', '7e1', '7 0'])('does not save "%s", and says what is expected', async entered => {
      await open(preferences({ minimumFitScore: 70 }));

      await type(field(), entered);
      await submit();

      expect(api.updateJobSearchPreferences).not.toHaveBeenCalled();
      expect(text('fit-error')).toBe('Enter a whole number from 0 to 100, or leave the field empty.');
      expect(field().getAttribute('aria-invalid')).toBe('true');
      expect(text('preferences-error')).toContain('The minimum fit score is a whole number from 0 to 100.');
      expect(page.querySelector('[data-testid="minimum-error"]')).toBeNull();
    });
  });

  it('does not put the LinkedIn URL from a resume into the field for the one the user enters', async () => {
    await open(preferences({ resumeLinkedInProfileUrl: 'https://www.linkedin.com/in/asha-verma', effectiveLinkedInProfileUrl: 'https://www.linkedin.com/in/asha-verma' }));
    expect(fixture.componentInstance.form.linkedInProfileUrl).toBe('');
    expect(page.textContent).toContain('From your resume: https://www.linkedin.com/in/asha-verma');

    await submit();

    expect(sent().linkedInProfileUrl).toBeNull();
  });

  it('shows the saved sponsorship setting with what it means, and saves the one the user chooses', async () => {
    await open(preferences({ sponsorshipMode: 'STRICT' }));
    expect(fixture.componentInstance.form.sponsorshipMode).toBe('STRICT');
    expect(text('sponsorship-mode-hint')).toContain('Only postings that say sponsorship is available.');
    expect(text('sponsorship-mode-hint')).toContain('no job is hidden for good');
    expect(text('sponsorship-mode-hint')).toContain('never says whether you would be granted a visa');

    fixture.componentInstance.form.sponsorshipMode = 'OFF';
    expect(fixture.componentInstance.sponsorshipModeMeaning()).toBe('Sponsorship is not considered.');
    await submit();

    expect(sent().sponsorshipMode).toBe('OFF');
  });

  // Phase 4, step 4.5: which personal details a resume carries is the user's choice, and none is chosen for them.
  it('chooses no personal detail for a resume unless the user does, and sends the ones ticked', async () => {
    await open(preferences({ preferredCountries: ['Germany'] }));
    const box = (key: string) => fixture.nativeElement.querySelector(`input[name="detail-${key}"]`) as HTMLInputElement;

    expect(['photo', 'dateOfBirth', 'nationality', 'maritalStatus'].map(key => box(key).checked)).toEqual([false, false, false, false]);
    expect(fixture.nativeElement.querySelector('[data-testid="personal-details-hint"]').textContent).toContain('the app never adds one to a resume');

    box('nationality').click();
    box('photo').click();
    await submit();
    expect(sent().resumePersonalDetails).toEqual(['photo', 'nationality']);

    await open(preferences({ preferredCountries: ['Germany'], resumePersonalDetails: ['dateOfBirth'] }));
    expect(box('dateOfBirth').checked).toBe(true);
    box('dateOfBirth').click();
    await submit();
    expect(sent().resumePersonalDetails).toEqual([]);
  });

  it('names every setting the user has chosen when it saves, and the two that have a starting value once they are decided', async () => {
    // Since step 2.5 the switches of the job sources are among them, while the app names sources to switch, and since
    // step 4.5 the personal details chosen for a resume.
    const chosen = ['disabledSources', 'linkedInProfileUrl', 'locationKeywords', 'preferredCountries', 'priorityCountries', 'resumePersonalDetails', 'roleFamilies', 'salaryExpectation', 'sponsorshipMode', 'workAuthorization', 'workModes'];
    await open(preferences({ preferredCountries: ['Germany'], salaryExpectation: ' EUR 85,000 ', workAuthorization: '  ' }));

    await submit();

    expect(Object.keys(sent()).sort()).toEqual(chosen);
    expect(sent().salaryExpectation).toBe('EUR 85,000');
    expect(sent().workAuthorization).toBeNull();

    await open(preferences({ preferredCountries: ['Germany'], minimumSkillCoveragePercent: 45, includeRemoteWithoutArea: true }));

    await submit();

    expect(Object.keys(sent()).sort()).toEqual([...chosen, 'includeRemoteWithoutArea', 'minimumSkillCoveragePercent'].sort());
    expect(sent().minimumSkillCoveragePercent).toBe(45);
    expect(sent().includeRemoteWithoutArea).toBe(true);
  });

  // Phase 2, step 2.5: the user decides which job sources a discovery asks.
  describe('job sources', () => {
    const boxes = () => Array.from(page.querySelectorAll<HTMLInputElement>('[data-testid="sources"] input[type="checkbox"]'));
    const state = () => boxes().map(box => [box.closest('label')!.textContent!.trim(), box.checked]);

    it('shows a box for every source of the app, ticked unless the user switched the source off', async () => {
      await open(preferences({ disabledSources: ['Lever'] }));

      expect(state()).toEqual([['Greenhouse', true], ['Lever', false], ['Arbeitnow', true]]);
      expect(page.querySelector('[data-testid="sources"]')!.getAttribute('role')).toBe('group');
      expect(page.querySelector('[data-testid="sources"]')!.getAttribute('aria-labelledby')).toBe('sources-heading');
      expect(text('sources-hint')).toBe('Discovery asks the sources that are ticked. One that is not ticked is not asked, and each discovery names it.');
      expect(text('gone-sources')).toBeNull();
    });

    it('saves the sources that are not ticked, in the order of the app, and a source that is ticked again is asked again', async () => {
      await open(preferences());

      boxes()[2].click();
      boxes()[0].click();
      await settle();
      await submit();

      expect(sent().disabledSources).toEqual(['Greenhouse', 'Arbeitnow']);
      expect(state()).toEqual([['Greenhouse', false], ['Lever', true], ['Arbeitnow', false]]);

      boxes()[0].click();
      await settle();
      await submit();

      expect(sent().disabledSources).toEqual(['Arbeitnow']);
    });

    it('sends an empty list when every source is ticked, which takes a saved switch away', async () => {
      await open(preferences({ disabledSources: ['Lever'] }));

      boxes()[1].click();
      await settle();
      await submit();

      expect(sent().disabledSources).toEqual([]);
    });

    it('says that a discovery would find nothing when no source is ticked', async () => {
      await open(preferences({ disabledSources: ['Greenhouse', 'Lever'] }));
      expect(text('sources-hint')).not.toContain('None is ticked');

      boxes()[2].click();
      await settle();

      expect(text('sources-hint')).toContain('None is ticked, so a discovery would ask no source and find nothing.');
    });

    it('names a saved switch for a source the app no longer has, and does not send it: the API takes no name it does not know', async () => {
      await open(preferences({ disabledSources: ['Monster', 'Lever'] }));

      expect(text('gone-sources')).toBe('A switch is saved for Monster, which this version of the app does not have. It is taken out when you save.');
      expect(state()).toEqual([['Greenhouse', true], ['Lever', false], ['Arbeitnow', true]]);


      await submit();

      expect(sent().disabledSources).toEqual(['Lever']);
      expect(text('gone-sources')).toBeNull();
    });

    it('does not count a switch for a source it does not have as a box that is not ticked', async () => {
      await open(preferences({ disabledSources: ['Monster', 'Lever', 'Greenhouse'] }));

      // Three switches are saved and the app has three sources, but one of the three is still asked.
      expect(state()).toEqual([['Greenhouse', false], ['Lever', false], ['Arbeitnow', true]]);
      expect(text('sources-hint')).not.toContain('None is ticked');

      await submit();

      expect(sent().disabledSources).toEqual(['Greenhouse', 'Lever']);
    });

    it('shows no boxes and sends no switches when the app names no source', async () => {
      await open(preferences({ knownSources: [], disabledSources: [] }));

      expect(page.querySelector('[data-testid="sources"]')).toBeNull();

      await submit();

      expect('disabledSources' in sent()).toBe(false);
    });
  });

  it('keeps its icons from being read aloud', async () => {
    await open(preferences({ roleFamilies: [{ name: 'Backend Engineer', aliases: [] }] }));

    const icons = Array.from(page.querySelectorAll('.material-symbols-rounded'));
    expect(icons.length).toBeGreaterThan(3);
    expect(icons.every(icon => icon.getAttribute('aria-hidden') === 'true')).toBe(true);
    // A button with nothing but an icon has a name of its own.
    expect(rows()[0].querySelector('button')!.getAttribute('aria-label')).toBe('Remove role Backend Engineer');
  });

  it('shows the reasons the API gives when it refuses, and keeps what the user entered', async () => {
    await open(preferences({ roleFamilies: [{ name: 'Backend Engineer', aliases: [] }] }));
    api.updateJobSearchPreferences.mockRejectedValue(new HttpErrorResponse({
      status: 400, error: { title: 'One or more validation errors occurred.', errors: { priorityCountries: ['A priority country must be one of your target countries. Not among them: Singapore.'] } }
    }));
    await type(inputs(rows()[0])[0], 'Staff Engineer');

    await submit();

    expect(text('preferences-error')).toContain('A priority country must be one of your target countries. Not among them: Singapore.');
    expect(inputs(rows()[0])[0].value).toBe('Staff Engineer');
    expect(notify.success).not.toHaveBeenCalled();
  });

  it('says that the preferences could not be loaded, and loads them when asked again', async () => {
    api.jobSearchPreferences.mockRejectedValueOnce(new HttpErrorResponse({ status: 500, error: { detail: 'The preferences file could not be read.' } }));
    fixture = TestBed.createComponent(JobSearchPreferencesComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
    expect(text('preferences-error')).toContain('The preferences file could not be read.');
    expect(page.querySelector('form')).toBeNull();

    api.jobSearchPreferences.mockResolvedValue(preferences());
    await click('[data-testid="preferences-error"] button');

    expect(page.querySelector('form')).not.toBeNull();
    expect(text('preferences-error')).toBeNull();
  });

  it('separates aliases at commas, semicolons and line breaks, without blanks and repeats', () => {
    expect(splitAliases(' Backend Developer, API Engineer ;backend developer\n  Server Engineer ,, ')).toEqual(['Backend Developer', 'API Engineer', 'Server Engineer']);
    expect(splitAliases('  ')).toEqual([]);
  });

  it('lists a few values in full, and many as the first ones and how many more', () => {
    expect(listed(['A', 'B'])).toBe('A, B');
    expect(listed(['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H'])).toBe('A, B, C, D, E, F and 2 more');
  });
});
