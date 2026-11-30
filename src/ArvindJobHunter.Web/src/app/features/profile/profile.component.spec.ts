import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { CandidateFact, CandidateProfile, ProfileChange } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { ProfileComponent } from './profile.component';

const profile: CandidateProfile = { id: 'candidate-1', name: 'Asha Verma', currentRole: 'Senior Backend Engineer', currentCompany: null, updatedAt: '2026-11-23T09:00:00Z', version: '' };

function change(revision: number, field: string, from: string | null, to: string | null, source = 'MANUAL', sourceReference: string | null = null): ProfileChange {
  return { at: `2026-11-${String(10 + revision).padStart(2, '0')}T09:00:00Z`, revision, field, from, to, source, sourceReference };
}

function fact(id: string, name: string, extra: Partial<CandidateFact>): CandidateFact {
  return {
    id, factType: 'SKILL', name, value: name, sourceType: 'RESUME', sourceReference: 'master-Resume.docx', isVerified: false, verifiedAt: null,
    createdAt: '2026-11-23T09:00:00Z', updatedAt: '2026-11-23T09:00:00Z', needsReview: true, provenance: [], ...extra
  };
}

const facts: CandidateFact[] = [
  fact('typed', 'Leadership', { value: 'Led a team of five', sourceType: 'MANUAL', sourceReference: 'Performance review 2025', isVerified: true, verifiedAt: '2026-11-20T09:00:00Z', needsReview: false }),
  fact('imported', 'C#', {
    provenance: [{
      documentName: 'master-Resume.docx', documentHash: 'a'.repeat(64), section: 'Skills', paragraph: 4, excerpt: 'C#, Azure, Docker',
      method: 'LLM', llmProvider: 'Gateway', llmModel: 'llama3.1:8b', importedAt: '2026-11-23T09:00:00Z'
    }]
  }),
  fact('earlier', 'Kubernetes', {})
];

describe('ProfileComponent', () => {
  let api: {
    profile: ReturnType<typeof vi.fn>; facts: ReturnType<typeof vi.fn>; verifyFact: ReturnType<typeof vi.fn>; updateFact: ReturnType<typeof vi.fn>;
    similarFacts: ReturnType<typeof vi.fn>; mergeFacts: ReturnType<typeof vi.fn>; deleteFact: ReturnType<typeof vi.fn>;
  };
  let notify: { success: ReturnType<typeof vi.fn>; info: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn>; confirm: ReturnType<typeof vi.fn> };

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    const component = await harness.navigateByUrl(url, ProfileComponent);
    await new Promise(resolve => setTimeout(resolve));
    harness.detectChanges();
    return { harness, component, page: harness.routeNativeElement as HTMLElement };
  }

  beforeEach(() => {
    api = {
      profile: vi.fn().mockResolvedValue(profile), facts: vi.fn().mockResolvedValue(facts), verifyFact: vi.fn().mockResolvedValue(facts[1]),
      // The API answers with the fact as it is after the edit: reworded and no longer verified.
      updateFact: vi.fn().mockResolvedValue({ ...facts[0], value: 'Led a team of six', isVerified: false, verifiedAt: null }),
      similarFacts: vi.fn().mockResolvedValue([]), mergeFacts: vi.fn().mockResolvedValue(facts[1]), deleteFact: vi.fn().mockResolvedValue(undefined)
    };
    notify = { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'profile', component: ProfileComponent }]),
        providePrimeNG(),
        { provide: ApiService, useValue: api },
        { provide: NotifyService, useValue: notify }
      ]
    });
  });

  it('marks resume facts the user has not verified, and shows where each was found and who read it', async () => {
    const { page } = await open('/profile');

    const banner = page.querySelector('[data-testid="review-banner"]')!;
    expect(banner.textContent).toContain('2 fact(s) read from your resume need your review.');
    expect(banner.textContent).toContain('not used for matching, resumes, emails or application forms');
    expect(page.querySelector('[data-testid="earlier-version-note"]')!.textContent).toContain('1 of them were read by an earlier version');

    expect(page.querySelectorAll('.fact').length).toBe(3);
    const evidence = Array.from(page.querySelectorAll('[data-testid="fact-evidence"]')).map(e => e.textContent!.trim());
    expect(evidence).toEqual(['From master-Resume.docx · Skills · paragraph 5: “C#, Azure, Docker”']);
    expect(page.textContent).toContain('Read by Gateway (llama3.1:8b)');
    expect(page.querySelector('a[href="/profile/import"]')).not.toBeNull();
  });

  it('opens on the facts that need review when asked to', async () => {
    const { component, page } = await open('/profile?filter=review');

    expect(component.filter()).toBe('REVIEW');
    const names = Array.from(page.querySelectorAll('.fact b')).map(b => b.textContent);
    expect(names).toEqual(['C#', 'Kubernetes']);
    expect(Array.from(page.querySelectorAll('.fact .chip.warn')).map(c => c.textContent)).toEqual(['needs review', 'needs review']);
  });

  it('verifies one fact at a time, only when its own button is pressed', async () => {
    const { page } = await open('/profile?filter=review');
    expect(api.verifyFact).not.toHaveBeenCalled();

    const verify = Array.from(page.querySelectorAll<HTMLButtonElement>('.fact button')).filter(b => b.textContent!.includes('Mark verified'));
    expect(verify.length).toBe(2);
    verify[0].click();
    await new Promise(resolve => setTimeout(resolve));

    expect(api.verifyFact).toHaveBeenCalledTimes(1);
    expect(api.verifyFact).toHaveBeenCalledWith('imported');
  });

  it('rewords one fact through its own form, and says that it is unverified again', async () => {
    const { harness, page } = await open('/profile');
    expect(page.querySelector('[data-testid="fact-edit"]')).toBeNull();

    // The first fact is the verified one the user typed in.
    page.querySelectorAll<HTMLButtonElement>('.fact button[aria-label="Edit wording"]')[0].click();
    harness.detectChanges();
    await harness.fixture.whenStable();

    const form = page.querySelector<HTMLFormElement>('[data-testid="fact-edit"]')!;
    expect(page.querySelectorAll('[data-testid="fact-edit"]').length).toBe(1);
    expect(form.textContent).toContain('A reworded fact is unverified, and is not used, until you verify the new wording.');
    const [name, value] = Array.from(form.querySelectorAll<HTMLInputElement>('input'));
    expect([name.value, value.value]).toEqual(['Leadership', 'Led a team of five']);

    value.value = 'Led a team of six';
    value.dispatchEvent(new Event('input'));
    form.dispatchEvent(new Event('submit'));
    await new Promise(resolve => setTimeout(resolve));
    harness.detectChanges();

    expect(api.updateFact).toHaveBeenCalledTimes(1);
    expect(api.updateFact).toHaveBeenCalledWith('typed', { name: 'Leadership', value: 'Led a team of six' });
    expect(api.verifyFact).not.toHaveBeenCalled();
    expect(notify.success).toHaveBeenCalledWith('Wording saved. The fact is unverified until you verify the new wording.');
    expect(page.querySelector('[data-testid="fact-edit"]')).toBeNull();
  });

  it('points out facts that may say the same thing, and merges only into the fact the user picks, once confirmed', async () => {
    const typed = fact('typed-csharp', 'C# (.NET)', { sourceType: 'MANUAL', sourceReference: 'typed in', isVerified: true, verifiedAt: '2026-11-20T09:00:00Z', needsReview: false });
    api.facts.mockResolvedValue([...facts, typed]);
    api.similarFacts.mockResolvedValue([{ firstId: 'imported', secondId: 'typed-csharp' }]);
    notify.confirm.mockResolvedValue(false);
    const { harness, page } = await open('/profile');

    const hints = Array.from(page.querySelectorAll('[data-testid="similar-hint"]'));
    expect(hints.map(hint => hint.closest('.fact')!.querySelector('b')!.textContent)).toEqual(['C#', 'C# (.NET)']);
    expect(hints[0].textContent).toContain('May say the same as C# (.NET), which is verified.');
    expect(hints[1].textContent).toContain('May say the same as C#.');
    expect(api.mergeFacts).not.toHaveBeenCalled();

    // Keeping the unverified fact would leave this claim unused: the dialog says so, and nothing happens on "no".
    hints[0].querySelector('button')!.click();
    await new Promise(resolve => setTimeout(resolve));
    const warned = notify.confirm.mock.calls[0][0];
    expect(warned.danger).toBe(true);
    expect(warned.message).toContain('“C# (.NET)” is verified and “C#” is not, so this claim is not used until you verify “C#”.');
    expect(api.mergeFacts).not.toHaveBeenCalled();

    notify.confirm.mockResolvedValue(true);
    hints[1].querySelector('button')!.click();
    await new Promise(resolve => setTimeout(resolve));
    harness.detectChanges();

    const kept = notify.confirm.mock.calls[1][0];
    expect(kept.danger).toBe(false);
    expect(kept.message).toContain('“C#” will be removed. The documents it was read from are kept with “C# (.NET)”, which keeps its own wording and stays verified.');
    expect(api.mergeFacts).toHaveBeenCalledTimes(1);
    expect(api.mergeFacts).toHaveBeenCalledWith('typed-csharp', 'imported');
    expect(api.verifyFact).not.toHaveBeenCalled();
    expect(notify.success).toHaveBeenCalledWith('Merged into “C# (.NET)”.');
  });

  it('merges any fact of the same type that the user chooses into the fact whose form is open', async () => {
    const certification = fact('cert', 'Kubernetes', { factType: 'CERTIFICATION', sourceType: 'MANUAL', needsReview: false });
    api.facts.mockResolvedValue([...facts, certification]);
    notify.confirm.mockResolvedValue(true);
    const { harness, component, page } = await open('/profile');

    const mergeButtons = page.querySelectorAll<HTMLButtonElement>('.fact button[aria-label="Merge with another fact"]');
    // Nothing else is a certification, so there is nothing to merge it with.
    expect(mergeButtons[3].disabled).toBe(true);
    expect(component.sameType(facts[2]).map(f => f.name)).toEqual(['Leadership', 'C#']);

    mergeButtons[2].click();
    harness.detectChanges();
    await harness.fixture.whenStable();
    const form = page.querySelector<HTMLFormElement>('[data-testid="fact-merge"]')!;
    expect(form.textContent).toContain('kept with “Kubernetes”, which keeps its wording and its verification');
    component.mergeWith = 'imported';
    form.dispatchEvent(new Event('submit'));
    await new Promise(resolve => setTimeout(resolve));
    harness.detectChanges();

    expect(api.mergeFacts).toHaveBeenCalledTimes(1);
    expect(api.mergeFacts).toHaveBeenCalledWith('earlier', 'imported');
    expect(page.querySelector('[data-testid="fact-merge"]')).toBeNull();
  });

  it('lists the latest changes of the profile, newest first, with how each was made', async () => {
    const history = [
      change(1, 'NAME', null, 'Asha Verma', 'RESUME_IMPORT', 'master-Resume.docx'),
      change(1, 'CURRENT_ROLE', null, 'Backend Engineer', 'RESUME_IMPORT', 'master-Resume.docx'),
      change(2, 'CURRENT_COMPANY', null, 'Fabrikam'),
      change(3, 'CURRENT_ROLE', 'Backend Engineer', 'Staff Engineer'),
      change(4, 'CURRENT_COMPANY', 'Fabrikam', null),
      change(5, 'CURRENT_ROLE', 'Staff Engineer', 'Senior Backend Engineer'),
      change(6, 'NAME', 'Asha Verma', 'Asha R. Verma')
    ];
    api.profile.mockResolvedValue({ ...profile, revision: 6, history });
    const { harness, page } = await open('/profile');

    const lines = () => Array.from(page.querySelectorAll('[data-testid="profile-history"] li')).map(li => li.textContent!.replace(/\s+/g, ' ').trim());
    expect(lines().length).toBe(5);
    expect(lines()[0]).toContain('Name: “Asha Verma” → “Asha R. Verma”');
    expect(lines()[0]).toContain('typed by you');
    expect(lines()[2]).toContain('Current company cleared (was “Fabrikam”)');

    Array.from(page.querySelectorAll<HTMLButtonElement>('[data-testid="profile-history"] button')).find(b => b.textContent!.includes('Show all 7 changes'))!.click();
    harness.detectChanges();

    expect(lines().length).toBe(7);
    expect(lines()[6]).toContain('Name set to “Asha Verma”');
    expect(lines()[6]).toContain('accepted from master-Resume.docx');
  });

  it('shows no history for a profile an earlier version saved', async () => {
    const { page } = await open('/profile');

    expect(page.querySelector('[data-testid="profile-history"]')).toBeNull();
  });

  it('shows the facts without hints when the hints cannot be read', async () => {
    api.similarFacts.mockRejectedValue(new Error('offline'));
    const { page } = await open('/profile');

    expect(page.querySelectorAll('.fact').length).toBe(3);
    expect(page.querySelector('[data-testid="similar-hint"]')).toBeNull();
    expect(page.querySelector('.alert.error')).toBeNull();
  });

  it('says before deleting a fact that the activity log keeps a record of it', async () => {
    notify.confirm.mockResolvedValue(true);
    const { page } = await open('/profile');

    page.querySelectorAll<HTMLButtonElement>('.fact button[aria-label="Delete"]')[1].click();
    await new Promise(resolve => setTimeout(resolve));

    expect(notify.confirm.mock.calls[0][0].message).toBe('"C#" will be removed and no longer used for matching. The activity log keeps a record of what it said and where it came from.');
    expect(api.deleteFact).toHaveBeenCalledWith('imported');
  });
});
