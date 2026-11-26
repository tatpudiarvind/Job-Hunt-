import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { CandidateFact, CandidateProfile } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { ProfileComponent } from './profile.component';

const profile: CandidateProfile = { id: 'candidate-1', name: 'Asha Verma', currentRole: 'Senior Backend Engineer', currentCompany: null, updatedAt: '2026-11-23T09:00:00Z', version: '' };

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
  let api: { profile: ReturnType<typeof vi.fn>; facts: ReturnType<typeof vi.fn>; verifyFact: ReturnType<typeof vi.fn> };

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    const component = await harness.navigateByUrl(url, ProfileComponent);
    await new Promise(resolve => setTimeout(resolve));
    harness.detectChanges();
    return { harness, component, page: harness.routeNativeElement as HTMLElement };
  }

  beforeEach(() => {
    api = { profile: vi.fn().mockResolvedValue(profile), facts: vi.fn().mockResolvedValue(facts), verifyFact: vi.fn().mockResolvedValue(facts[1]) };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'profile', component: ProfileComponent }]),
        providePrimeNG(),
        { provide: ApiService, useValue: api },
        { provide: NotifyService, useValue: { success: vi.fn(), info: vi.fn(), error: vi.fn(), confirm: vi.fn() } }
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
});
