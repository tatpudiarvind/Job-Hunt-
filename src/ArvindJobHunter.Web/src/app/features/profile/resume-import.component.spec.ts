import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { ResumeImportItem, ResumeImportPreview, ResumeImportResult, Settings } from '../../core/models';
import { ResumeImportComponent } from './resume-import.component';

const settings: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: 'C:\\data\\resumes\\master-Resume.docx', masterResumeExists: true, dataDirectory: 'C:\\data'
};

function item(id: string, name: string, status: ResumeImportItem['status'], extra: Partial<ResumeImportItem> = {}): ResumeImportItem {
  return {
    id, factType: 'SKILL', name, value: name, status, section: 'Skills', paragraph: 4, excerpt: 'C#, Azure, Docker',
    existingFactId: null, existingValue: null, existingIsVerified: null, existingSourceType: null, sourceAlreadyRecorded: false, ...extra
  };
}

const preview: ResumeImportPreview = {
  previewId: 'preview-1', documentName: 'master-Resume.docx', documentHash: 'a'.repeat(64), method: 'HEURISTIC', llmProvider: null, llmModel: null,
  extractedAt: '2026-11-23T09:00:00Z', expiresAt: '2026-11-23T11:00:00Z',
  profile: [
    { field: 'NAME', current: null, proposed: 'Asha Verma', status: 'NEW', section: null, paragraph: 0, excerpt: 'Asha Verma' },
    { field: 'CURRENT_ROLE', current: null, proposed: 'Senior Backend Engineer', status: 'NEW', section: null, paragraph: 1, excerpt: 'Senior Backend Engineer' },
    { field: 'CURRENT_COMPANY', current: null, proposed: null, status: 'NONE', section: null, paragraph: null, excerpt: null }
  ],
  linkedIn: { detected: 'https://www.linkedin.com/in/asha-verma', manual: null, stored: null, status: 'NEW', paragraph: 2, excerpt: 'https://www.linkedin.com/in/asha-verma' },
  items: [
    item('i1', 'C#', 'NEW'),
    item('i2', 'Azure', 'NEW'),
    item('i3', 'Leadership', 'CONFLICT', { existingFactId: 'fact-1', existingValue: 'Led a team of five', existingIsVerified: true, existingSourceType: 'MANUAL' }),
    item('i4', 'Docker', 'DUPLICATE', { existingFactId: 'fact-2', existingValue: 'Docker', existingIsVerified: true, existingSourceType: 'RESUME' }),
    item('i5', 'Git', 'DUPLICATE', { existingFactId: 'fact-3', existingValue: 'Git', existingIsVerified: false, existingSourceType: 'RESUME', sourceAlreadyRecorded: true })
  ],
  unsupported: [{ factType: 'CERTIFICATION', text: 'Azure Solutions Architect Expert', reason: 'This is not written in the resume.' }],
  importedEarlierNotInDocument: [],
  warnings: []
};

const saved: ResumeImportResult = { created: [], sourceAdded: [], valueReplaced: [], updatedProfileFields: [], linkedInUrlAccepted: false, skipped: [] };

describe('ResumeImportComponent', () => {
  let api: { settings: ReturnType<typeof vi.fn>; previewResumeImport: ReturnType<typeof vi.fn>; confirmResumeImport: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<ResumeImportComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function render(current: Settings = settings): Promise<void> {
    api.settings.mockResolvedValue(current);
    fixture = TestBed.createComponent(ResumeImportComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  }

  async function click(selector: string): Promise<void> {
    const element = page.querySelector<HTMLElement>(selector);
    if (!element) throw new Error(`Nothing matches ${selector}`);
    element.click();
    await settle();
  }

  async function readResume(): Promise<void> {
    api.previewResumeImport.mockResolvedValue(preview);
    await click('[data-testid="read-resume"]');
  }

  const confirmButton = () => page.querySelector<HTMLButtonElement>('[data-testid="confirm"]')!;

  beforeEach(() => {
    api = { settings: vi.fn(), previewResumeImport: vi.fn(), confirmResumeImport: vi.fn() };
    TestBed.configureTestingModule({
      imports: [ResumeImportComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }]
    });
  });

  it('does not read the resume until asked, and says the built-in rules read it when no AI provider is configured', async () => {
    await render();

    expect(api.previewResumeImport).not.toHaveBeenCalled();
    expect(page.querySelector('[data-testid="reader-notice"]')!.textContent).toContain('Nothing is sent to an AI provider');
    expect(page.querySelector('[data-testid="import-start"]')!.textContent).toContain('master-Resume.docx');
    // There is nothing to choose when no AI provider would read the resume.
    expect(page.querySelector('[data-testid="on-this-computer"]')).toBeNull();
  });

  it('says which AI provider the resume text is sent to before it is sent', async () => {
    await render({ ...settings, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmModel: 'llama3.1:8b', llmConfigured: true });

    const notice = page.querySelector('[data-testid="reader-notice"]')!.textContent!;
    expect(notice).toContain('is sent to Gateway (llama3.1:8b)');
    expect(api.previewResumeImport).not.toHaveBeenCalled();
  });

  it('lets the user keep the resume on this computer although an AI provider is configured', async () => {
    await render({ ...settings, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmModel: 'llama3.1:8b', llmConfigured: true });

    await click('[data-testid="on-this-computer"]');

    const notice = page.querySelector('[data-testid="reader-notice"]')!.textContent!;
    expect(notice).toContain('The resume is read on this computer with built-in rules. Nothing is sent to Gateway.');
    expect(notice).not.toContain('is sent to Gateway (');
    await readResume();
    expect(api.previewResumeImport).toHaveBeenCalledTimes(1);
    expect(api.previewResumeImport).toHaveBeenCalledWith(true);
  });

  it('sends the resume to the AI provider unless the user chose otherwise', async () => {
    await render({ ...settings, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmModel: 'llama3.1:8b', llmConfigured: true });

    await readResume();

    expect(api.previewResumeImport).toHaveBeenCalledTimes(1);
    expect(api.previewResumeImport).toHaveBeenCalledWith(false);
  });

  it('asks for the built-in rules whenever it said that nothing is sent, so the request cannot do otherwise', async () => {
    await render();
    await readResume();
    expect(api.previewResumeImport).toHaveBeenLastCalledWith(true);

    // A provider without a key reads nothing either, and the page says so.
    await render({ ...settings, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmConfigured: false });
    expect(page.querySelector('[data-testid="reader-notice"]')!.textContent).toContain('Nothing is sent to an AI provider.');
    await readResume();
    expect(api.previewResumeImport).toHaveBeenLastCalledWith(true);
  });

  it('does not read the resume when the AI provider was changed after the page said where it is read', async () => {
    const gateway: Settings = { ...settings, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmModel: 'llama3.1:8b', llmConfigured: true };
    await render();
    expect(page.querySelector('[data-testid="reader-notice"]')!.textContent).toContain('Nothing is sent to an AI provider');
    // In another window a provider is saved.
    api.settings.mockResolvedValue(gateway);

    await readResume();

    expect(api.previewResumeImport).not.toHaveBeenCalled();
    expect(page.querySelector('[role="alert"]')!.textContent).toContain('The AI provider settings changed after this page was opened.');
    expect(page.querySelector('[data-testid="preview-summary"]')).toBeNull();
    // The page now says where the resume would go, and the user decides again.
    expect(page.querySelector('[data-testid="reader-notice"]')!.textContent).toContain('is sent to Gateway (llama3.1:8b)');
    expect(page.querySelector('[data-testid="on-this-computer"]')).not.toBeNull();

    await readResume();
    expect(api.previewResumeImport).toHaveBeenCalledTimes(1);
    expect(api.previewResumeImport).toHaveBeenCalledWith(false);

    // The same holds between two providers: the page named one, and another is saved now.
    await render(gateway);
    api.settings.mockResolvedValue({ ...gateway, llmDisplayName: 'Other gateway', llmBaseUrl: 'https://other.example.net/v1/' });
    api.previewResumeImport.mockClear();
    await readResume();
    expect(api.previewResumeImport).not.toHaveBeenCalled();
    expect(page.querySelector('[data-testid="reader-notice"]')!.textContent).toContain('is sent to Other gateway (llama3.1:8b)');
  });

  it('shows the preview with nothing ticked, so nothing can be saved by accident', async () => {
    await render();
    await readResume();

    expect(page.querySelector('[data-testid="preview-summary"]')!.textContent).toContain('Nothing has been saved.');
    const boxes = Array.from(page.querySelectorAll<HTMLInputElement>('input[type="checkbox"]'));
    expect(boxes.length).toBeGreaterThan(0);
    expect(boxes.every(box => !box.checked)).toBe(true);
    expect(confirmButton().disabled).toBe(true);
    expect(page.querySelector('[data-testid="selection-summary"]')!.textContent).toContain('Nothing selected yet.');
    // The evidence is shown where a person would look for it: section and paragraph counted from one.
    expect(page.querySelector('[data-testid="new-facts"]')!.textContent).toContain('Skills · paragraph 5: “C#, Azure, Docker”');
    expect(api.confirmResumeImport).not.toHaveBeenCalled();
  });

  it('offers no way to add what the resume does not say or what is already recorded', async () => {
    await render();
    await readResume();

    const unsupported = page.querySelector('[data-testid="unsupported"]')!;
    expect(unsupported.textContent).toContain('Azure Solutions Architect Expert');
    // Each one says why it was left out.
    expect(unsupported.textContent).toContain('This is not written in the resume.');
    expect(unsupported.querySelector('input')).toBeNull();
    expect(page.querySelector('#item-i5')).toBeNull();
    expect(page.querySelector('#item-i4')).not.toBeNull();
  });

  it('does not say the resume is empty when the reader found nothing, and shows what the reader reported', async () => {
    const warning = 'The AI provider returned no facts for this resume, and nothing was filled in in its place.';
    api.previewResumeImport.mockResolvedValue({
      ...preview, method: 'LLM', llmProvider: 'OpenAI', llmModel: 'gpt-4o-mini', items: [], unsupported: [], warnings: [warning],
      profile: preview.profile.map(f => ({ ...f, proposed: null, status: 'NONE', paragraph: null, excerpt: null })),
      linkedIn: { detected: null, manual: null, stored: null, status: 'NONE', paragraph: null, excerpt: null }
    });
    await render();
    await click('[data-testid="read-resume"]');

    expect(page.querySelector('.alert.warn')!.textContent).toContain(warning);
    expect(page.querySelector('[data-testid="nothing-found"]')).not.toBeNull();
    expect(page.querySelector('[data-testid="nothing-new"]')).toBeNull();
    expect(page.querySelector('[data-testid="new-facts"]')!.textContent).not.toContain('already on your profile');
    expect(page.querySelectorAll('input[type="checkbox"]').length).toBe(0);
    expect(confirmButton().disabled).toBe(true);
  });

  it('says so when everything the reader found is already on the profile', async () => {
    api.previewResumeImport.mockResolvedValue({ ...preview, items: preview.items.filter(i => i.status === 'DUPLICATE') });
    await render();
    await click('[data-testid="read-resume"]');

    expect(page.querySelector('[data-testid="nothing-new"]')).not.toBeNull();
    expect(page.querySelector('[data-testid="nothing-found"]')).toBeNull();
  });

  it('saves only what was ticked and then points to the review', async () => {
    api.confirmResumeImport.mockResolvedValue({ ...saved, created: [{ id: 'fact-9' }], updatedProfileFields: ['NAME', 'CURRENT_ROLE'] });
    await render();
    await readResume();

    await click('#item-i1');
    await click('#field-NAME');
    await click('#field-CURRENT_ROLE');
    expect(confirmButton().disabled).toBe(false);
    await click('[data-testid="confirm"]');

    expect(api.confirmResumeImport).toHaveBeenCalledTimes(1);
    expect(api.confirmResumeImport).toHaveBeenCalledWith({
      previewId: 'preview-1', acceptedItemIds: ['i1'], replaceValueItemIds: [], acceptedProfileFields: ['NAME', 'CURRENT_ROLE'], acceptLinkedInUrl: false
    });
    const result = page.querySelector('[data-testid="import-result"]')!;
    expect(result.textContent).toContain('1 new fact(s) added as unverified');
    expect(result.querySelector('a[href="/profile?filter=review"]')).not.toBeNull();
  });

  it('keeps the wording on the profile unless its row is ticked, and "Select all" ticks new facts only', async () => {
    api.confirmResumeImport.mockResolvedValue(saved);
    await render();
    await readResume();

    const selectAll = Array.from(page.querySelectorAll<HTMLButtonElement>('[data-testid="new-facts"] button')).find(b => b.textContent!.includes('Select all'))!;
    selectAll.click();
    await settle();
    await click('[data-testid="confirm"]');
    expect(api.confirmResumeImport).toHaveBeenLastCalledWith(expect.objectContaining({ acceptedItemIds: ['i1', 'i2'], replaceValueItemIds: [], acceptLinkedInUrl: false }));

    await click('[data-testid="start-over"]');
    await readResume();
    await click('#replace-i3');
    await click('#linkedin-url');
    await click('[data-testid="confirm"]');
    expect(api.confirmResumeImport).toHaveBeenLastCalledWith({
      previewId: 'preview-1', acceptedItemIds: [], replaceValueItemIds: ['i3'], acceptedProfileFields: [], acceptLinkedInUrl: true
    });
  });

  it('lets the user put a new fact in their own words, ticks it, and keeps the resume line beside it as evidence', async () => {
    api.confirmResumeImport.mockResolvedValue(saved);
    await render();
    await readResume();

    const rowOf = (id: string) => page.querySelector(`#item-${id}`)!.closest('.choice')!;
    const reword = Array.from(rowOf('i2').querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.trim() === 'Reword')!;
    reword.click();
    await settle();

    const form = page.querySelector<HTMLFormElement>('[data-testid="reword"]')!;
    const box = form.querySelector<HTMLTextAreaElement>('textarea')!;
    expect(box.value).toBe('Azure');
    expect(form.textContent).toContain("Saved in your words and unverified, like every fact added from here. The resume's text stays with it as evidence.");
    box.value = '  Microsoft Azure, three production subscriptions  ';
    box.dispatchEvent(new Event('input'));
    form.dispatchEvent(new Event('submit'));
    await settle();

    expect(page.querySelector('[data-testid="reword"]')).toBeNull();
    expect(page.querySelector<HTMLInputElement>('#item-i2')!.checked).toBe(true);
    expect(rowOf('i2').textContent).toContain('Microsoft Azure, three production subscriptions');
    expect(rowOf('i2').querySelector('[data-testid="your-wording"]')).not.toBeNull();
    expect(rowOf('i2').textContent).toContain('“C#, Azure, Docker”');
    expect(page.querySelector('[data-testid="selection-summary"]')!.textContent).toContain('1 new fact (1 in your words)');

    await click('[data-testid="confirm"]');
    expect(api.confirmResumeImport).toHaveBeenCalledWith({
      previewId: 'preview-1', acceptedItemIds: ['i2'], replaceValueItemIds: [], acceptedProfileFields: [], acceptLinkedInUrl: false,
      editedItems: [{ itemId: 'i2', name: 'Microsoft Azure, three production subscriptions', value: 'Microsoft Azure, three production subscriptions' }]
    });
  });

  it("sends no wording for a fact that is not ticked, or that is back in the resume's words", async () => {
    api.confirmResumeImport.mockResolvedValue(saved);
    await render();
    await readResume();
    const component = fixture.componentInstance;
    const [csharp, azure] = component.newItems();
    component.startRewording(csharp); component.draftWording = 'C# 12'; component.saveWording(csharp);
    component.startRewording(azure); component.draftWording = 'Microsoft Azure'; component.saveWording(azure);
    await settle();

    await click('#item-i1');
    const back = Array.from(page.querySelector('#item-i2')!.closest('.choice')!.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes("Use the resume's words"))!;
    back.click();
    await settle();
    expect(page.querySelector('#item-i2')!.closest('.choice')!.textContent).not.toContain('Microsoft Azure');

    await click('[data-testid="confirm"]');
    expect(api.confirmResumeImport).toHaveBeenCalledWith({
      previewId: 'preview-1', acceptedItemIds: ['i2'], replaceValueItemIds: [], acceptedProfileFields: [], acceptLinkedInUrl: false
    });
  });

  it('does not send a profile that would have no current role', async () => {
    await render();
    await readResume();

    await click('#field-NAME');

    expect(page.querySelector('[data-testid="profile-fields"]')!.textContent).toContain('A profile needs both a name and a current role');
    expect(confirmButton().disabled).toBe(true);
    await fixture.componentInstance.confirm();
    expect(api.confirmResumeImport).not.toHaveBeenCalled();
  });

  it('starts again when the preview can no longer be confirmed', async () => {
    api.confirmResumeImport.mockRejectedValue(new HttpErrorResponse({ status: 409, error: { detail: 'The resume file changed after this preview was made. Run the preview again.' } }));
    await render();
    await readResume();

    await click('#item-i1');
    await click('[data-testid="confirm"]');

    expect(page.querySelector('[role="alert"]')!.textContent).toContain('The resume file changed after this preview was made');
    expect(page.querySelector('[data-testid="preview-summary"]')).toBeNull();
    expect(page.querySelector('[data-testid="read-resume"]')).not.toBeNull();
    expect(fixture.componentInstance.acceptedItems().size).toBe(0);
  });
});
