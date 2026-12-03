import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { JobSearchPreferences, Settings } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { SettingsComponent } from './settings.component';

const settings: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: 'C:\\data\\resumes\\master-Resume.docx', masterResumeExists: true, dataDirectory: 'C:\\data'
};

const preferences: JobSearchPreferences = {
  preferredCountries: ['Germany'], priorityCountries: [], linkedInProfileUrl: null, resumeLinkedInProfileUrl: 'https://www.linkedin.com/in/asha-verma',
  effectiveLinkedInProfileUrl: 'https://www.linkedin.com/in/asha-verma', preferredRoles: ['Backend Engineer'], roleFamilies: [{ name: 'Backend Engineer', aliases: [] }],
  workMode: null, workModes: [], salaryExpectation: null, workAuthorization: null, sponsorshipMode: 'STRICT', minimumSkillCoveragePercent: 60, minimumFitScore: null,
  includeRemoteWithoutArea: null, locationKeywords: [], knownCountries: ['Germany'], knownSources: [], disabledSources: [],
  defaults: { roleFamilies: [], countries: [], priorityCountries: [], minimumSkillCoveragePercent: 60, minimumFitScore: 60 },
  effective: {
    roleFamilies: [{ name: 'Backend Engineer', aliases: [] }], rolesAreDefaults: false, countries: ['Germany'], countriesAreDefaults: false,
    priorityCountries: [], workModes: [], minimumSkillCoveragePercent: 60, minimumSkillCoverageIsDefault: false, minimumFitScore: 60, minimumFitScoreIsDefault: true,
    includeRemoteWithoutArea: true, locationKeywords: [], countriesMatchedByNameOnly: []
  }
};

describe('SettingsComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let auth: { status: ReturnType<typeof vi.fn>; newRecoveryCode: ReturnType<typeof vi.fn> };
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; confirm: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<SettingsComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    api = {
      settings: vi.fn().mockResolvedValue(settings),
      jobSearchPreferences: vi.fn().mockResolvedValue(preferences),
      googleStatus: vi.fn().mockResolvedValue({ configured: false, connected: false }),
      googleOAuthSettings: vi.fn().mockResolvedValue({ clientId: '', redirectUri: 'http://localhost:5228/api/integrations/google/callback', clientSecretConfigured: false, configured: false }),
      sites: vi.fn().mockResolvedValue([]),
      uploadMasterResume: vi.fn(),
      importData: vi.fn(),
      updateJobSearchPreferences: vi.fn().mockResolvedValue(preferences),
      llmUsage: vi.fn().mockResolvedValue({ months: [], prices: [] }),
      diagnostics: vi.fn().mockResolvedValue({ checkedAt: '2026-12-01T09:00:00Z', appVersion: '1.0.0', runtime: '.NET 10', operatingSystem: 'Windows', checks: [] })
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn().mockResolvedValue(true) };
    // An account created before recovery codes existed: the API says that it has none.
    auth = { status: vi.fn().mockResolvedValue({ configured: true, authenticated: true, recoveryCodeSet: false }), newRecoveryCode: vi.fn() };
    TestBed.configureTestingModule({
      imports: [SettingsComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: AuthService, useValue: auth }, { provide: NotifyService, useValue: notify }]
    });
    fixture = TestBed.createComponent(SettingsComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  });

  it('says after an upload that nothing was added to the profile, and links to the review', async () => {
    api['uploadMasterResume'].mockResolvedValue({ masterResumePath: settings.masterResumePath, fileName: 'Resume.docx', size: 1024, importReviewAvailable: true });
    expect(page.querySelector('[data-testid="resume-uploaded-notice"]')).toBeNull();

    fixture.componentInstance.resumeFile = new File(['resume'], 'Resume.docx');
    await fixture.componentInstance.uploadResume();
    await settle();

    const notice = page.querySelector('[data-testid="resume-uploaded-notice"]')!;
    expect(notice.textContent).toContain('Nothing was added to your profile or facts.');
    expect(notice.querySelector('a[href="/profile/import"]')).not.toBeNull();
    expect(notify.success).toHaveBeenCalledWith('Master resume uploaded: Resume.docx. Nothing was added to your profile.');
  });

  // The job search form is a component of its own since Phase 2, step 2.2. Its two tests that stood here (the LinkedIn
  // URL of a resume, the sponsorship setting) moved with it, to job-search-preferences.component.spec.ts.
  it('shows the job search preferences in a form of their own, which saves without the rest of the page', async () => {
    const card = page.querySelector<HTMLElement>('[data-testid="job-search-preferences"]')!;
    expect(card.querySelector<HTMLInputElement>('[data-testid="role-row"] input')!.value).toBe('Backend Engineer');
    expect(card.querySelector('[data-testid="sponsorship-mode-hint"]')!.textContent).toContain('Only postings that say sponsorship is available.');
    const settingsRequests = api['settings'].mock.calls.length;

    card.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(api['updateJobSearchPreferences']).toHaveBeenCalledWith(expect.objectContaining({ roleFamilies: [{ name: 'Backend Engineer', aliases: [] }], sponsorshipMode: 'STRICT', linkedInProfileUrl: null }));
    expect(notify.success).toHaveBeenCalledWith('Job search preferences saved.');
    // Saving them does not load the rest of the settings again, so an edit elsewhere on the page is not thrown away.
    expect(api['settings'].mock.calls.length).toBe(settingsRequests);
  });

  it('reads the job search preferences again after a data import, which replaces them behind the form', async () => {
    api['importData'].mockResolvedValue({ importedFiles: ['job-search-preferences.json'], skippedEntries: [], backupDirectory: 'C:\\data\\backups\\pre-import-1', factsResetForReview: 0 });
    const restored: JobSearchPreferences = { ...preferences, preferredRoles: ['Data Engineer'], roleFamilies: [{ name: 'Data Engineer', aliases: [] }] };
    const requests = api['jobSearchPreferences'].mock.calls.length;
    api['jobSearchPreferences'].mockResolvedValue(restored);

    fixture.componentInstance.importFile = new File(['zip'], 'export.zip');
    await fixture.componentInstance.importData();
    await settle();

    expect(api['jobSearchPreferences'].mock.calls.length).toBe(requests + 1);
    expect(page.querySelector<HTMLInputElement>('[data-testid="job-search-preferences"] [data-testid="role-row"] input')!.value).toBe('Data Engineer');
  });

  it('says under the execution modes who analyses jobs, so that Demo mode is not taken for offline', async () => {
    const card = page.querySelector<HTMLElement>('[data-testid="llm-notice"]')!.closest('section')!;

    expect(card.textContent).toContain('Execution mode & AI');
    expect(card.querySelector('[data-testid="llm-notice"]')!.textContent).toContain('Nothing is sent to an AI provider.');
    // The mode is described by what it does: it decides about approved actions, not about where text is analysed.
    expect(card.textContent).toContain('Approved actions are only recorded: no email is sent and no document is written.');
    expect(card.textContent).not.toContain('Nothing external');
  });

  it('reports the facts a data import put back to unverified', async () => {
    api['importData'].mockResolvedValue({ importedFiles: ['candidate-facts.json'], skippedEntries: [], backupDirectory: 'C:\\data\\backups\\pre-import-1', factsResetForReview: 2 });

    fixture.componentInstance.importFile = new File(['zip'], 'export.zip');
    await fixture.componentInstance.importData();

    expect(notify.info).toHaveBeenCalledWith(expect.stringContaining('2 resume fact(s) in the import had been marked verified without your review'));
  });

  it('gives the signed-in owner a new recovery code for the password, shows it once, and keeps no copy', async () => {
    auth.newRecoveryCode.mockResolvedValue({ recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' });
    const card = page.querySelector<HTMLElement>('[data-testid="account-recovery"]')!;
    expect(card.querySelector('[data-testid="no-recovery-code"]')!.textContent).toContain('This account has no recovery code yet.');
    expect(card.querySelector('[data-testid="recovery-code"]')).toBeNull();

    const password = card.querySelector<HTMLInputElement>('#f-recovery-password')!;
    password.value = 'correct-horse-battery-staple';
    password.dispatchEvent(new Event('input'));
    card.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(auth.newRecoveryCode).toHaveBeenCalledWith('correct-horse-battery-staple');
    expect(card.querySelector('[data-testid="recovery-code-value"]')!.textContent).toBe('K7QXM-2RWHD-9TBNC-P4VGA');
    // Going on is possible only after confirming that the code is saved; then it is gone from the page.
    const done = Array.from(card.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('Done'))!;
    expect(done.disabled).toBe(true);
    const saved = card.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    saved.click();
    await settle();
    expect(done.disabled).toBe(false);
    done.click();
    await settle();

    expect(card.querySelector('[data-testid="recovery-code"]')).toBeNull();
    expect(card.textContent).not.toContain('K7QXM');
    expect(card.querySelector('[data-testid="no-recovery-code"]')).toBeNull();
    expect(sessionStorage.length + localStorage.length).toBe(0);
  });
});
