import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { describeError } from '../../core/auth.interceptor';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { RecoveryCodeComponent } from '../../shared/recovery-code.component';

@Component({
  selector: 'app-forgot-password',
  standalone: true,
  imports: [ButtonModule, InputTextModule, ProgressBarModule, FormsModule, RouterLink, RecoveryCodeComponent],
  template: `
    <div class="wrap">
      <section class="card panel">
        @if (busy()) { <p-progressbar mode="indeterminate" styleClass="busy-bar" /> }
        <header class="card-header">
          <h2 class="card-heading">{{ newRecoveryCode() ? 'Password updated' : 'Forgot password' }}</h2>
          <p class="muted" data-testid="reset-intro">{{ intro() }}</p>
        </header>
        <div class="card-body">
          @if (newRecoveryCode(); as code) {
            <app-recovery-code [code]="code" continueLabel="Continue to sign in" (done)="toSignIn()" />
          } @else if (!configured()) {
            <div class="stack">
              <div class="alert info"><span class="material-symbols-rounded">info</span><span>No local account exists yet. Create one first.</span></div>
              <a pButton routerLink="/signup" class="submit">Open sign up</a>
            </div>
          } @else {
            <form class="stack" (ngSubmit)="submit()">
              <div class="field">
                <label class="field-label" for="f-username">Username</label>
                <span class="material-symbols-rounded field-prefix">person</span>
                <input id="f-username" pInputText name="username" [(ngModel)]="username" autocomplete="username" required />
              </div>
              <div class="proof" role="group" aria-label="How to prove that the account is yours">
                <button pButton type="button" [outlined]="useRecoveryCode()" data-testid="proof-password" (click)="useRecoveryCode.set(false)">I know my current password</button>
                <button pButton type="button" [outlined]="!useRecoveryCode()" data-testid="proof-code" (click)="useRecoveryCode.set(true)">I have my recovery code</button>
              </div>
              @if (useRecoveryCode()) {
                <div class="field">
                  <label class="field-label" for="f-recoveryCode">Recovery code</label>
                  <span class="material-symbols-rounded field-prefix">key</span>
                  <input id="f-recoveryCode" pInputText name="recoveryCode" [(ngModel)]="recoveryCode" autocomplete="off" autocapitalize="characters" spellcheck="false" placeholder="XXXXX-XXXXX-XXXXX-XXXXX" required />
                  <small class="field-hint">The code you were shown when the account was created, or the last one you asked for in Settings. It works once.</small>
                </div>
              } @else {
                <div class="field">
                  <label class="field-label" for="f-currentPassword">Current password</label>
                  <span class="material-symbols-rounded field-prefix">lock</span>
                  <input id="f-currentPassword" pInputText class="password-input" name="currentPassword" [type]="showCurrentPassword() ? 'text' : 'password'" [(ngModel)]="currentPassword" autocomplete="current-password" required />
                  <button pButton text rounded severity="secondary" data-icon class="field-suffix" type="button" (click)="showCurrentPassword.set(!showCurrentPassword())" [attr.aria-label]="showCurrentPassword() ? 'Hide password' : 'Show password'">
                    <span class="material-symbols-rounded">{{ showCurrentPassword() ? 'visibility_off' : 'visibility' }}</span>
                  </button>
                </div>
              }
              <div class="field">
                <label class="field-label" for="f-password">New password</label>
                <span class="material-symbols-rounded field-prefix">key</span>
                <input id="f-password" pInputText class="password-input" name="password" [type]="showPassword() ? 'text' : 'password'" [(ngModel)]="password" autocomplete="new-password" required minlength="12" />
                <button pButton text rounded severity="secondary" data-icon class="field-suffix" type="button" (click)="showPassword.set(!showPassword())" [attr.aria-label]="showPassword() ? 'Hide password' : 'Show password'">
                  <span class="material-symbols-rounded">{{ showPassword() ? 'visibility_off' : 'visibility' }}</span>
                </button>
                <small class="field-hint">Minimum 12 characters</small>
              </div>
              <div class="field">
                <label class="field-label" for="f-confirmPassword">Confirm new password</label>
                <span class="material-symbols-rounded field-prefix">password</span>
                <input id="f-confirmPassword" pInputText class="password-input" name="confirmPassword" [type]="showConfirm() ? 'text' : 'password'" [(ngModel)]="confirmPassword" autocomplete="new-password" required minlength="12" />
                <button pButton text rounded severity="secondary" data-icon class="field-suffix" type="button" (click)="showConfirm.set(!showConfirm())" [attr.aria-label]="showConfirm() ? 'Hide password' : 'Show password'">
                  <span class="material-symbols-rounded">{{ showConfirm() ? 'visibility_off' : 'visibility' }}</span>
                </button>
              </div>
              @if (message()) { <div class="alert" [class.success]="success()" [class.error]="!success()"><span class="material-symbols-rounded">{{ success() ? 'check_circle' : 'error' }}</span><span>{{ message() }}</span></div> }
              <button pButton type="submit" class="submit" [disabled]="busy()">Save new password</button>
            </form>
          }
        </div>
        @if (!newRecoveryCode()) {
          <div class="card-actions actions">
            <a pButton text routerLink="/login">Back to sign in</a>
          </div>
        }
      </section>
    </div>
  `,
  styles: [`
    .wrap { min-height: 100vh; display: grid; place-items: center; padding: 2rem; background: linear-gradient(160deg, #f4f7fb 0%, #eef4ff 100%); }
    .panel { width: min(100%, 480px); overflow: hidden; }
    .stack { display: grid; gap: 1rem; }
    .proof { display: grid; grid-template-columns: 1fr 1fr; gap: .5rem; }
    .actions { padding: 0 1rem 1rem; }
    .alert { display: flex; gap: .5rem; align-items: flex-start; padding: .85rem 1rem; border-radius: 12px; }
    .alert.info { background: #eef4ff; color: #1f3f84; }
    .alert.success { background: #ecfdf5; color: #166534; }
    .alert.error { background: #fff1f2; color: #9f1239; }
    .submit { height: 46px; }
    :host ::ng-deep .password-input::-ms-reveal,
    :host ::ng-deep .password-input::-ms-clear { display: none; }
    :host ::ng-deep .password-input::-webkit-credentials-auto-fill-button,
    :host ::ng-deep .password-input::-webkit-textfield-decoration-container { margin-right: 0; }
  `]
})
export class ForgotPasswordComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly configured = signal(true);
  readonly busy = signal(false);
  readonly success = signal(false);
  readonly showCurrentPassword = signal(false);
  readonly showPassword = signal(false);
  readonly showConfirm = signal(false);
  readonly message = signal('');
  /** How the user proves that the account is theirs: with the current password, or with the recovery code. */
  readonly useRecoveryCode = signal(false);
  /**
   * The code this reset issued: the next one when the reset used the code up, the first one when the account had
   * none. Held here only, until the page is left.
   */
  readonly newRecoveryCode = signal<string | null>(null);
  /** Says why a code is shown. Only a reset made with the code used one up. */
  readonly intro = computed(() =>
    !this.newRecoveryCode() ? 'Set a new password for the single local account on this machine.'
      : this.useRecoveryCode() ? 'Your recovery code was used up, so here is the next one.'
      : 'This account had no recovery code yet, so here is its first one.');
  username = '';
  currentPassword = '';
  recoveryCode = '';
  password = '';
  confirmPassword = '';

  constructor() {
    if (this.auth.isAuthenticated) void this.router.navigateByUrl('/dashboard');
    this.auth.status().then(s => this.configured.set(s.configured)).catch(e => this.message.set(describeError(e)));
  }

  async submit(): Promise<void> {
    if (this.password !== this.confirmPassword) {
      this.success.set(false);
      this.message.set('Passwords do not match.');
      return;
    }

    this.busy.set(true);
    this.success.set(false);
    this.message.set('');
    try {
      const proof = this.useRecoveryCode() ? { recoveryCode: this.recoveryCode } : { currentPassword: this.currentPassword };
      const reset = await this.auth.resetPassword(this.username, proof, this.password);
      this.currentPassword = '';
      this.recoveryCode = '';
      this.password = '';
      this.confirmPassword = '';
      if (reset?.recoveryCode) {
        // A new code must be saved before going on, so the page waits for the user instead of moving by itself.
        this.newRecoveryCode.set(reset.recoveryCode);
        return;
      }

      this.success.set(true);
      this.message.set('Password updated. Sign in with your new password.');
      setTimeout(() => this.toSignIn(), 800);
    } catch (e) {
      this.success.set(false);
      this.message.set(describeError(e) || 'Password reset failed.');
    } finally {
      this.busy.set(false);
    }
  }

  toSignIn(): void { void this.router.navigateByUrl('/login'); }
}
