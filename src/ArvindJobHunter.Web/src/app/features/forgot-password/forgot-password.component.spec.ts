import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { Router, provideRouter } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { AuthService } from '../../core/auth.service';
import { ForgotPasswordComponent } from './forgot-password.component';

describe('ForgotPasswordComponent', () => {
  const newPassword = 'another-correct-horse-battery';
  let auth: { isAuthenticated: boolean; status: ReturnType<typeof vi.fn>; resetPassword: ReturnType<typeof vi.fn> };
  let router: Router;
  let fixture: ComponentFixture<ForgotPasswordComponent>;
  let page: HTMLElement;

  async function settle(): Promise<void> {
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    auth = {
      isAuthenticated: false,
      status: vi.fn().mockResolvedValue({ configured: true, authenticated: false }),
      resetPassword: vi.fn()
    };
    TestBed.configureTestingModule({
      imports: [ForgotPasswordComponent],
      providers: [provideRouter([]), providePrimeNG(), { provide: AuthService, useValue: auth }]
    });
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(ForgotPasswordComponent);
    page = fixture.nativeElement as HTMLElement;
    await settle();
  });

  it('asks for the current password by default, and for the recovery code when the user has that instead', async () => {
    expect(page.querySelector('#f-currentPassword')).not.toBeNull();
    expect(page.querySelector('#f-recoveryCode')).toBeNull();

    page.querySelector<HTMLButtonElement>('[data-testid="proof-code"]')!.click();
    await settle();

    expect(page.querySelector('#f-currentPassword')).toBeNull();
    expect(page.querySelector('#f-recoveryCode')).not.toBeNull();
    expect(page.textContent).toContain('It works once.');
  });

  it('sets a new password with the recovery code, then shows the next code before leading to the sign-in page', async () => {
    auth.resetPassword.mockResolvedValue({ recoveryCode: 'M3NPQ-RSTVW-XYZ23-45678' });
    const component = fixture.componentInstance;
    component.useRecoveryCode.set(true);
    component.username = 'jordan';
    component.recoveryCode = 'K7QXM-2RWHD-9TBNC-P4VGA';
    component.password = newPassword;
    component.confirmPassword = newPassword;

    await component.submit();
    await settle();

    expect(auth.resetPassword).toHaveBeenCalledWith('jordan', { recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' }, newPassword);
    expect(page.querySelector('[data-testid="recovery-code-value"]')!.textContent).toBe('M3NPQ-RSTVW-XYZ23-45678');
    expect(page.querySelector('[data-testid="reset-intro"]')!.textContent).toBe('Your recovery code was used up, so here is the next one.');
    // What was typed is cleared, and the page waits for the user.
    expect([component.recoveryCode, component.password, component.confirmPassword]).toEqual(['', '', '']);
    expect(router.navigateByUrl).not.toHaveBeenCalled();

    page.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    await settle();
    Array.from(page.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent!.includes('Continue to sign in'))!.click();

    expect(router.navigateByUrl).toHaveBeenCalledWith('/login');
  });

  it('sets a new password with the current password, as before', async () => {
    auth.resetPassword.mockResolvedValue({ recoveryCode: null });
    const component = fixture.componentInstance;
    component.username = 'jordan';
    component.currentPassword = 'correct-horse-battery-staple';
    component.password = newPassword;
    component.confirmPassword = newPassword;

    await component.submit();
    await settle();

    expect(auth.resetPassword).toHaveBeenCalledWith('jordan', { currentPassword: 'correct-horse-battery-staple' }, newPassword);
    expect(page.querySelector('[data-testid="recovery-code"]')).toBeNull();
    expect(page.querySelector('.alert.success')!.textContent).toContain('Password updated. Sign in with your new password.');
  });

  it('shows the first recovery code of an account that had none, and does not say that one was used up', async () => {
    // An account from an earlier version: the reset with the current password issues its first code.
    auth.resetPassword.mockResolvedValue({ recoveryCode: 'M3NPQ-RSTVW-XYZ23-45678' });
    const component = fixture.componentInstance;
    component.username = 'jordan';
    component.currentPassword = 'correct-horse-battery-staple';
    component.password = newPassword;
    component.confirmPassword = newPassword;

    await component.submit();
    await settle();

    expect(page.querySelector('[data-testid="recovery-code-value"]')!.textContent).toBe('M3NPQ-RSTVW-XYZ23-45678');
    expect(page.querySelector('[data-testid="reset-intro"]')!.textContent).toBe('This account had no recovery code yet, so here is its first one.');
    expect(page.textContent).not.toContain('used up');
    expect(router.navigateByUrl).not.toHaveBeenCalled();
  });

  it('says that the reset failed without saying which part was wrong', async () => {
    auth.resetPassword.mockRejectedValue(new HttpErrorResponse({
      status: 400,
      error: { error: 'Reset password requires the existing username, the current password or the recovery code, and a new password of at least 12 characters.' }
    }));
    const component = fixture.componentInstance;
    component.useRecoveryCode.set(true);
    component.username = 'jordan';
    component.recoveryCode = 'AAAAA-AAAAA-AAAAA-AAAAA';
    component.password = newPassword;
    component.confirmPassword = newPassword;

    await component.submit();
    await settle();

    expect(page.querySelector('.alert.error')!.textContent).toContain('the current password or the recovery code');
    expect(page.querySelector('[data-testid="recovery-code"]')).toBeNull();
    expect(router.navigateByUrl).not.toHaveBeenCalled();
  });
});
