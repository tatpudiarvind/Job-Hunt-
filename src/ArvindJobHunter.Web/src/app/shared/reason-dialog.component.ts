import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DynamicDialogConfig, DynamicDialogRef } from 'primeng/dynamicdialog';
import { ButtonModule } from 'primeng/button';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';
import { OutcomeReason, ReasonChoice } from '../core/models';

export interface ReasonDialogData {
  title: string;
  message: string;
  /** The reasons to choose from. Without any, the dialog only asks to confirm. */
  choices: ReasonChoice[];
  /** The reason given before, which the dialog starts from. */
  current?: OutcomeReason | null;
  confirmLabel?: string;
  /** A Material Symbols name shown beside the title. */
  icon?: string;
}

/** What the user chose: a reason or none, and the note that goes with a reason. */
export interface ReasonAnswer { code: string | null; note: string | null; }

/** The longest note the API keeps (OutcomeReason.MaxNoteLength). */
export const MAX_REASON_NOTE = 500;

/** Asks for a reason from a short list, which the user may leave out, and a note beside it. */
@Component({
  selector: 'app-reason-dialog',
  standalone: true,
  imports: [FormsModule, ButtonModule, SelectModule, TextareaModule],
  template: `
    <h2 class="dialog-title row"><span class="material-symbols-rounded" aria-hidden="true">{{ data.icon ?? 'help' }}</span>{{ data.title }}</h2>
    <div class="dialog-content">
      <p class="pre">{{ data.message }}</p>
      @if (data.choices.length) {
        <div class="field mt">
          <label class="field-label" for="reason-code">Reason (optional)</label>
          <p-select inputId="reason-code" [options]="data.choices" optionLabel="label" optionValue="code" [(ngModel)]="code" [showClear]="true"
            placeholder="No reason given" appendTo="body" [autofocus]="true" />
        </div>
        <div class="field">
          <label class="field-label" for="reason-note">Note (optional)</label>
          <textarea pTextarea id="reason-note" rows="3" [maxlength]="max" [(ngModel)]="note" [disabled]="!code" aria-describedby="reason-note-hint"></textarea>
          <span class="field-hint" id="reason-note-hint" data-testid="note-hint">{{ code ? note.length + ' of ' + max + ' characters' : 'Choose a reason to add a note.' }}</span>
        </div>
      }
    </div>
    <div class="dialog-actions">
      <p-button [text]="true" label="Cancel" (onClick)="ref.close(undefined)" />
      <p-button [label]="data.confirmLabel ?? 'Save'" (onClick)="confirm()" />
    </div>
  `,
  styles: [`h2 { gap: .5rem; }`]
})
export class ReasonDialogComponent {
  readonly data = inject<DynamicDialogConfig<ReasonDialogData>>(DynamicDialogConfig).data!;
  readonly ref = inject(DynamicDialogRef);
  readonly max = MAX_REASON_NOTE;
  /** The reason given before, unless the list no longer has it: then none is chosen, and saving clears it. */
  code: string | null = this.data.choices.some(choice => choice.code === this.data.current?.code) ? this.data.current!.code : null;
  note = this.code ? this.data.current?.note ?? '' : '';

  confirm(): void {
    const note = this.note.trim();
    this.ref.close({ code: this.code, note: this.code && note ? note : null } satisfies ReasonAnswer);
  }
}
