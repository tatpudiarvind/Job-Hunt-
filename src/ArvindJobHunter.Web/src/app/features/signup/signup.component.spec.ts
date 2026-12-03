import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { Router, provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { AuthService } from '../../core/auth.service';
import { SignupComponent } from './signup.component';

describe('SignupComponent', () => {
  const password = 'correct-horse-battery-staple';
  let auth: { isAuthenticated: boolean; status: ReturnType<typeof vi.fn>; signup: ReturnType<typeof vi.fn>; login: ReturnType<typeof vi.fn> };
  let router: Router;
  let fixture: ComponentFixture<SignupComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    sessionStorage.clear();
    auth = {
      isAuthenticated: false,
      status: vi.fn().mockResolvedValue({ configured: false, authenticated: false }),
      signup: vi.fn().mockResolvedValue({ recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' }),
      login: vi.fn().mockImplementation(async () => { auth.isAuthenticated = true; })
    };
    TestBed.configureTestingModule({
      imports: [SignupComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: AuthService, useValue: auth }]
    });
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(SignupComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  });

  async function createAccount(): Promise<void> {
    const component = fixture.componentInstance;
    component.username = 'jordan';
    component.password = password;
    component.confirmPassword = password;
    await component.submit();
    await settle();
  }

  it('shows the recovery code once the account is created, and goes on only after it is confirmed as saved', async () => {
    expect(page.querySelector('[data-testid="recovery-code"]')).toBeNull();

    await createAccount();

    expect(auth.signup).toHaveBeenCalledWith('jordan', password);
    expect(auth.login).toHaveBeenCalledWith('jordan', password);
    expect(page.querySelector('[data-testid="recovery-code-value"]')!.textContent).toBe('K7QXM-2RWHD-9TBNC-P4VGA');
    expect(page.textContent).toContain('It is shown only this once');
    // The page does not move on by itself, and the form is gone.
    expect(router.navigateByUrl).not.toHaveBeenCalled();
    expect(page.querySelector('form')).toBeNull();
    const go = Array.from(page.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('Continue to the app'))!;
    expect(go.disabled).toBe(true);

    page.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    expect(go.disabled).toBe(false);
    go.click();

    expect(router.navigateByUrl).toHaveBeenCalledWith('/dashboard');
    // The code was never put where another page or a later visit could read it.
    expect(sessionStorage.length + localStorage.length).toBe(0);
  });

  it('still shows the recovery code when signing in afterwards fails, and then leads to the sign-in page', async () => {
    auth.login.mockRejectedValue(new HttpErrorResponse({ status: 429, statusText: 'Too Many Requests' }));

    await createAccount();

    expect(page.querySelector('[data-testid="recovery-code-value"]')!.textContent).toBe('K7QXM-2RWHD-9TBNC-P4VGA');
    expect(page.querySelector('.alert.error')!.textContent).toContain('429 Too Many Requests');
    page.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    Array.from(page.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('Continue to sign in'))!.click();

    expect(router.navigateByUrl).toHaveBeenCalledWith('/login');
  });

  it('creates no account when the two passwords differ', async () => {
    const component = fixture.componentInstance;
    component.username = 'jordan';
    component.password = password;
    component.confirmPassword = 'another-correct-horse-battery';
    await component.submit();
    await settle();

    expect(auth.signup).not.toHaveBeenCalled();
    expect(page.querySelector('.alert.error')!.textContent).toContain('Passwords do not match.');
    expect(page.querySelector('[data-testid="recovery-code"]')).toBeNull();
  });
});
