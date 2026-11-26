import { Component, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';

/**
 * Shows a recovery code the one time it can be shown. The server keeps only a hash of it, so the page asks for a
 * confirmation that the code was saved before it lets the user go on.
 */
@Component({
  selector: 'app-recovery-code',
  standalone: true,
  imports: [ButtonModule, FormsModule],
  template: `
    <div class="recovery" data-testid="recovery-code">
      <div class="notice">
        <span class="material-symbols-rounded">key</span>
        <span><b>Save this recovery code now.</b> {{ why() }} It is shown only this once: the app keeps no copy that can be read.</span>
      </div>
      <code class="code" data-testid="recovery-code-value">{{ code() }}</code>
      <div class="row">
        <button pButton outlined type="button" (click)="copy()"><span class="material-symbols-rounded">content_copy</span>{{ copied() ? 'Copied' : 'Copy' }}</button>
      </div>
      <label class="check"><input type="checkbox" name="recoverySaved" [ngModel]="saved()" (ngModelChange)="saved.set($event)" /> I have saved the code somewhere safe</label>
      <button pButton type="button" class="go" [disabled]="!saved()" (click)="done.emit()">{{ continueLabel() }}</button>
    </div>
  `,
  styles: [`
    .recovery { display: grid; gap: 1rem; }
    .notice { display: flex; gap: .5rem; align-items: flex-start; padding: .85rem 1rem; border-radius: 12px; background: var(--ajh-warn-soft); color: var(--ajh-text); }
    .notice .material-symbols-rounded { color: var(--ajh-warn); }
    .code { display: block; padding: .9rem 1rem; border: 1px dashed var(--ajh-border); border-radius: 10px; background: var(--ajh-bg); font-size: 1.15rem; letter-spacing: .08em; text-align: center; user-select: all; overflow-wrap: anywhere; }
    .check { display: flex; gap: .5rem; align-items: center; cursor: pointer; }
    .go { height: 46px; }
  `]
})
export class RecoveryCodeComponent {
  readonly code = input.required<string>();
  readonly why = input('It is the only way to set a new password if you forget the one you have.');
  readonly continueLabel = input('Continue');
  readonly done = output<void>();
  readonly saved = signal(false);
  readonly copied = signal(false);

  async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.code());
      this.copied.set(true);
    } catch {
      // The clipboard is not available everywhere. The code can still be selected and copied by hand.
    }
  }
}
