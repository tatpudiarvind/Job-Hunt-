import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { AuthService } from './auth.service';
import { environment } from '../../environments/environment';

describe('AuthService', () => {
  let service: AuthService;
  let http: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])]
    });
    service = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
  });

  afterEach(() => http.verify());

  it('starts unauthenticated when no token is stored', () => {
    expect(service.isAuthenticated).toBe(false);
    expect(service.token()).toBeNull();
  });

  it('signup posts credentials to the signup endpoint and hands back the recovery code without storing it', async () => {
    const pending = service.signup('jordan', 'correct-horse-battery-staple');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/auth/signup`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ username: 'jordan', password: 'correct-horse-battery-staple' });
    req.flush({ recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' });

    expect(await pending).toEqual({ recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' });
    expect(sessionStorage.length + localStorage.length).toBe(0);
  });

  it('resetPassword posts the current and new password payload to the reset endpoint', async () => {
    const pending = service.resetPassword('jordan', { currentPassword: 'correct-horse-battery-staple' }, 'new-correct-horse-battery-staple');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/auth/reset-password`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ username: 'jordan', currentPassword: 'correct-horse-battery-staple', newPassword: 'new-correct-horse-battery-staple' });
    req.flush({ recoveryCode: null });

    expect(await pending).toEqual({ recoveryCode: null });
  });

  it('resetPassword can prove ownership with the recovery code instead, and hands back the next code', async () => {
    const pending = service.resetPassword('jordan', { recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' }, 'new-correct-horse-battery-staple');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/auth/reset-password`);
    expect(req.request.body).toEqual({ username: 'jordan', recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA', newPassword: 'new-correct-horse-battery-staple' });
    req.flush({ recoveryCode: 'M3NPQ-RSTVW-XYZ23-45678' });

    expect(await pending).toEqual({ recoveryCode: 'M3NPQ-RSTVW-XYZ23-45678' });
    expect(sessionStorage.length + localStorage.length).toBe(0);
  });

  it('newRecoveryCode confirms with the password', async () => {
    const pending = service.newRecoveryCode('correct-horse-battery-staple');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/auth/recovery-code`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ password: 'correct-horse-battery-staple' });
    req.flush({ recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' });

    expect(await pending).toEqual({ recoveryCode: 'K7QXM-2RWHD-9TBNC-P4VGA' });
  });

  it('login stores the session token in sessionStorage and the signal', async () => {
    const pending = service.login('jordan', 'secret');
    const req = http.expectOne(`${environment.apiBaseUrl}/api/auth/login`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ username: 'jordan', password: 'secret' });
    req.flush({ token: 'tok-123', expiresAt: '2099-01-01T00:00:00Z' });
    await pending;

    expect(service.isAuthenticated).toBe(true);
    expect(service.token()).toBe('tok-123');
    expect(sessionStorage.getItem('ajh.session')).toBe('tok-123');
  });

  it('logout clears the token even when the API call fails and redirects to login', async () => {
    sessionStorage.setItem('ajh.session', 'tok');
    service.token.set('tok');

    const pending = service.logout();
    http.expectOne(`${environment.apiBaseUrl}/api/auth/logout`).flush('gone', { status: 401, statusText: 'Unauthorized' });
    await pending;

    expect(service.isAuthenticated).toBe(false);
    expect(sessionStorage.getItem('ajh.session')).toBeNull();
    expect(router.navigateByUrl).toHaveBeenCalledWith('/login');
  });
});
