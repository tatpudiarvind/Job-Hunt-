import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { AuthService } from '../../core/auth.service';
import { describeError } from '../../core/auth.interceptor';
import { RecoveryCodeComponent } from '../../shared/recovery-code.component';

/**
 * Lets the signed-in owner replace the recovery code. An account created by an earlier version has none, and a code
 * that was lost cannot be shown again, so this is the way to get one. The password confirms that it is the owner.
 */
@Component({
  selector: 'app-account-recovery',
  standalone: true,
  imports: [ButtonModule, InputTextModule, FormsModule, RecoveryCodeComponent],
  template: `
    <section class="card" data-testid="account-recovery">
      <div class="card-title"><span class="material-symbols-rounded">key</span>Account recovery</div>
      @if (code(); as issued) {
        <app-recovery-code [code]="issued" why="It replaces any earlier code, which no longer works." continueLabel="Done" (done)="code.set(null)" />
      } @else {
        <p class="muted small">
          A recovery code sets a new password when the current one is forgotten. It works once.
          @if (codeSet() === false) { <b data-testid="no-recovery-code">This account has no recovery code yet.</b> }
          @else if (codeSet()) { This account has one. If you no longer have it, create a new one: the earlier code then stops working. }
        </p>
        <form class="row end mt" (ngSubmit)="create()">
          <div class="field grow">
            <label class="field-label" for="f-recovery-password">Your password</label>
            <input id="f-recovery-password" pInputText name="recoveryPassword" type="password" [(ngModel)]="password" autocomplete="current-password" required />
          </div>
          <button pButton outlined type="submit" [disabled]="busy() || !password">Create a new recovery code</button>
        </form>
        @if (error()) { <div class="alert error mt"><span class="material-symbols-rounded">error</span><span>{{ error() }}</span></div> }
      }
    </section>
  `
})
export class AccountRecoveryComponent {
  private readonly auth = inject(AuthService);
  /** Whether the account has a recovery code; null until the API has answered. */
  readonly codeSet = signal<boolean | null>(null);
  /** A code just issued. It is held here only, until the user confirms that it is saved. */
  readonly code = signal<string | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  password = '';

  constructor() {
    this.auth.status().then(status => this.codeSet.set(status.recoveryCodeSet ?? null)).catch(() => this.codeSet.set(null));
  }

  async create(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      const issued = await this.auth.newRecoveryCode(this.password);
      this.password = '';
      this.code.set(issued.recoveryCode);
      this.codeSet.set(true);
    } catch (e) {
      this.error.set(describeError(e) || 'A new recovery code could not be created.');
    } finally {
      this.busy.set(false);
    }
  }
}
