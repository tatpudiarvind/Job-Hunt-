import { Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthStatus, RecoveryCodeResult, Session } from './models';

const TOKEN_KEY = 'ajh.session';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  readonly token = signal<string | null>(sessionStorage.getItem(TOKEN_KEY));

  get isAuthenticated(): boolean { return this.token() !== null; }

  status(): Promise<AuthStatus> {
    return firstValueFrom(this.http.get<AuthStatus>(`${environment.apiBaseUrl}/api/auth/status`));
  }

  /** Creates the account. The answer carries its recovery code, which is never stored in the browser. */
  setup(username: string, password: string): Promise<RecoveryCodeResult> {
    return firstValueFrom(this.http.post<RecoveryCodeResult>(`${environment.apiBaseUrl}/api/auth/setup`, { username, password }));
  }

  signup(username: string, password: string): Promise<RecoveryCodeResult> {
    return firstValueFrom(this.http.post<RecoveryCodeResult>(`${environment.apiBaseUrl}/api/auth/signup`, { username, password }));
  }

  /**
   * Sets a new password. The proof is the current password or, when it is forgotten, the recovery code.
   * A recovery code works once, so a reset that used it answers with the next one.
   */
  resetPassword(username: string, proof: { currentPassword?: string; recoveryCode?: string }, newPassword: string): Promise<RecoveryCodeResult> {
    return firstValueFrom(this.http.post<RecoveryCodeResult>(`${environment.apiBaseUrl}/api/auth/reset-password`, { username, ...proof, newPassword }));
  }

  /** Replaces the recovery code of the signed-in account. The password confirms that it is the owner who asks. */
  newRecoveryCode(password: string): Promise<RecoveryCodeResult> {
    return firstValueFrom(this.http.post<RecoveryCodeResult>(`${environment.apiBaseUrl}/api/auth/recovery-code`, { password }));
  }

  async login(username: string, password: string): Promise<void> {
    const session = await firstValueFrom(this.http.post<Session>(`${environment.apiBaseUrl}/api/auth/login`, { username, password }));
    sessionStorage.setItem(TOKEN_KEY, session.token);
    this.token.set(session.token);
  }

  async logout(): Promise<void> {
    try { await firstValueFrom(this.http.post<void>(`${environment.apiBaseUrl}/api/auth/logout`, {})); } catch { /* session may already be gone */ }
    this.clear();
  }

  clear(): void {
    sessionStorage.removeItem(TOKEN_KEY);
    this.token.set(null);
    void this.router.navigateByUrl('/login');
  }
}
