import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { LinkedInExport, ProfileReview, ProfileSuggestion, Settings } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { LinkedInReviewComponent } from './linkedin-review.component';

const offline: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: '', masterResumeExists: false, dataDirectory: 'C:\\data'
};
const gateway: Settings = { ...offline, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmModel: 'llama3.1:8b', llmConfigured: true };

function suggestion(id: string, extra: Partial<ProfileSuggestion>): ProfileSuggestion {
  return {
    id, section: 'HEADLINE', kind: 'STATEMENT', existing: 'Engineer', suggested: 'Senior Backend Engineer | C#', supportingFacts: [{ id: 'fact-1', name: 'C#', stillVerified: true }],
    supportingText: ['Your profile: current role “Senior Backend Engineer”'], reason: 'Your current role and your verified skills.', draftedBy: 'RULES', status: 'PROPOSED', decidedAt: null, ...extra
  };
}

const review: ProfileReview = {
  id: 'review-1', createdAt: '2026-11-29T09:00:00Z', origin: 'PASTED', originReference: null, overallScore: 48,
  profile: { headline: 'Engineer', about: null, experience: null, skills: ['C#', 'Docker'], featured: null },
  targetRoles: ['Backend Engineer'],
  scores: [
    { section: 'HEADLINE', points: 5, maxPoints: 20, findings: ['It names none of your target roles (Backend Engineer).'] },
    { section: 'SKILLS', points: 5, maxPoints: 15, findings: [] }
  ],
  suggestions: [
    suggestion('r1', {}),
    suggestion('r2', { section: 'ABOUT', existing: null, suggested: 'Senior Backend Engineer with verified experience in Kubernetes.', supportingFacts: [{ id: 'fact-2', name: 'Kubernetes', stillVerified: false }], supportingText: [] }),
    suggestion('r3', { section: 'SKILLS', kind: 'QUESTION', existing: null, suggested: 'Have you worked with Terraform?', supportingFacts: [], supportingText: [], reason: '6 of 10 postings ask for it.' })
  ],
  notes: [], rulesVersion: 1, llmProvider: null, llmModel: null
};

describe('LinkedInReviewComponent', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; confirm: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<LinkedInReviewComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  async function render(settings: Settings = offline, reviews: ProfileReview[] = []): Promise<void> {
    api['settings'].mockResolvedValue(settings);
    api['profileReviews'].mockResolvedValue(reviews.map(r => ({ id: r.id, createdAt: r.createdAt, origin: r.origin, overallScore: r.overallScore, suggestions: r.suggestions.length, accepted: 0 })));
    api['profileReview'].mockImplementation((id: string) => Promise.resolve(reviews.find(r => r.id === id)));
    fixture = TestBed.createComponent(LinkedInReviewComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  }

  async function type(selector: string, value: string): Promise<void> {
    const field = page.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
    await settle();
  }

  async function click(selector: string): Promise<void> {
    page.querySelector<HTMLElement>(selector)!.click();
    await settle();
  }

  beforeEach(() => {
    api = {
      settings: vi.fn(), jobSearchPreferences: vi.fn().mockResolvedValue({ effective: { roleFamilies: [{ name: 'Backend Engineer', aliases: [] }] } }),
      profileReviews: vi.fn(), profileReview: vi.fn(), reviewLinkedIn: vi.fn().mockResolvedValue(review), readLinkedInExport: vi.fn(),
      decideSuggestion: vi.fn().mockResolvedValue({ ...review, suggestions: [suggestion('r1', { status: 'ACCEPTED' }), ...review.suggestions.slice(1)] }), deleteProfileReview: vi.fn()
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn() };
    TestBed.configureTestingModule({
      imports: [LinkedInReviewComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }]
    });
  });

  it('says that LinkedIn is never contacted, reviews nothing until asked, and sends nothing to an AI provider when none is set up', async () => {
    await render();

    expect(page.querySelector('[data-testid="privacy"]')!.textContent).toContain('The app never signs in to LinkedIn, reads it or changes it.');
    expect(page.querySelector('[data-testid="rules-only"]')!.textContent).toContain('Nothing is sent anywhere.');
    expect(page.querySelector('[data-testid="draft-with-ai"]')).toBeNull();
    expect(page.querySelector('[data-testid="no-review"]')).not.toBeNull();
    expect(page.querySelector<HTMLButtonElement>('[data-testid="review"]')!.disabled).toBe(true);
    expect(page.querySelector<HTMLInputElement>('#li-roles')!.placeholder).toBe('Backend Engineer');

    await type('#li-headline', 'Engineer at Contoso');
    await type('#li-skills', 'C#, Docker');
    page.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await settle();

    expect(api['reviewLinkedIn']).toHaveBeenCalledWith({
      headline: 'Engineer at Contoso', about: null, experience: null, skills: 'C#, Docker', featured: null, targetRoles: [], draftWithAi: false, exportFileName: null
    });
    expect(page.querySelector('[data-testid="overall"]')!.textContent).toBe('48');
  });

  it('offers the AI provider only when one is set up, says what it is sent, and sends nothing unless ticked', async () => {
    await render(gateway);

    expect(page.querySelector('[data-testid="ai-notice"]')!.textContent).toContain('Your LinkedIn text, your verified facts, your current role and your target roles are sent to Gateway (llama3.1:8b).');
    await type('#li-headline', 'Engineer');
    await type('#li-roles', 'Backend Engineer, Solutions Architect ,');
    page.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await settle();
    expect(api['reviewLinkedIn']).toHaveBeenLastCalledWith(expect.objectContaining({ draftWithAi: false, targetRoles: ['Backend Engineer', 'Solutions Architect'] }));

    await click('[data-testid="draft-with-ai"]');
    page.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await settle();
    expect(api['reviewLinkedIn']).toHaveBeenLastCalledWith(expect.objectContaining({ draftWithAi: true }));
  });

  it('fills the form from LinkedIn’s export for the user to check, and the review says where the text came from', async () => {
    const read: LinkedInExport = {
      fileName: 'Basic_LinkedInDataExport.zip', headline: 'Senior Backend Engineer', about: 'I build services.', experience: 'Engineer at Contoso', skills: 'C#\nAzure', featured: null,
      notes: ['Read Profile.csv, Skills.csv (2 skills).']
    };
    api['readLinkedInExport'].mockResolvedValue(read);
    await render();

    const input = page.querySelector<HTMLInputElement>('[data-testid="export-file"]')!;
    Object.defineProperty(input, 'files', { value: [new File(['zip'], 'Basic_LinkedInDataExport.zip')], configurable: true });
    input.dispatchEvent(new Event('change'));
    await settle();

    expect(api['readLinkedInExport']).toHaveBeenCalledTimes(1);
    expect(page.querySelector<HTMLInputElement>('#li-headline')!.value).toBe('Senior Backend Engineer');
    expect(page.querySelector<HTMLTextAreaElement>('#li-skills')!.value).toBe('C#\nAzure');
    expect(page.querySelector('[data-testid="export-notes"]')!.textContent).toContain('Read Profile.csv, Skills.csv (2 skills).');
    expect(api['reviewLinkedIn']).not.toHaveBeenCalled();

    page.querySelector<HTMLFormElement>('form')!.dispatchEvent(new Event('submit'));
    await settle();
    expect(api['reviewLinkedIn']).toHaveBeenCalledWith(expect.objectContaining({ headline: 'Senior Backend Engineer', exportFileName: 'Basic_LinkedInDataExport.zip' }));
  });

  it('shows each suggestion with the facts it rests on, copies the user’s own wording, and never offers to use a question', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    await render(offline, [review]);

    // The latest review opens with its text back in the form.
    expect(page.querySelector<HTMLInputElement>('#li-headline')!.value).toBe('Engineer');
    expect(page.querySelector('[data-testid="scores"]')!.textContent).toContain('It names none of your target roles (Backend Engineer).');

    const first = page.querySelector('[data-testid="suggestion-r1"]')!;
    expect(first.textContent).toContain('rests on verified facts');
    expect(Array.from(first.querySelectorAll('[data-testid="support"]')).map(c => c.textContent)).toEqual(['C#']);
    const text = first.querySelector<HTMLTextAreaElement>('textarea')!;
    text.value = 'Senior Backend Engineer | C# and .NET';
    text.dispatchEvent(new Event('input'));
    await settle();
    Array.from(first.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('Copy'))!.click();
    await settle();
    expect(writeText).toHaveBeenCalledWith('Senior Backend Engineer | C# and .NET');

    // A fact withdrawn since the review: the page says so, and the suggestion cannot be marked as used.
    const lost = page.querySelector('[data-testid="suggestion-r2"]')!;
    expect(lost.querySelector('[data-testid="support-lost"]')!.textContent).toContain('Kubernetes · no longer verified');
    expect(Array.from(lost.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('I used this'))!.disabled).toBe(true);

    const question = page.querySelector('[data-testid="suggestion-r3"]')!;
    expect(question.textContent).toContain('question');
    expect(question.querySelector('textarea')).toBeNull();
    expect(Array.from(question.querySelectorAll('button')).map(b => b.textContent!.trim())).toEqual(['Dismiss']);
    expect(question.querySelector('a[href="/profile"]')).not.toBeNull();

    Array.from(first.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('I used this'))!.click();
    await settle();
    expect(api['decideSuggestion']).toHaveBeenCalledWith('review-1', 'r1', 'ACCEPTED');
    expect(page.querySelector('[data-testid="suggestion-r1"]')!.textContent).toContain('used');
  });
});
