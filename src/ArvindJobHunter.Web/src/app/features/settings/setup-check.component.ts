import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ButtonModule } from 'primeng/button';
import { ApiService } from '../../core/api.service';
import { describeError } from '../../core/auth.interceptor';
import { DiagnosticCheck, DiagnosticsReport } from '../../core/models';
import { LoadingSkeletonComponent } from '../../shared/loading-skeleton.component';
import { NotifyService } from '../../shared/notify.service';

const SHOWN: Record<DiagnosticCheck['status'], { label: string; icon: string; tone: string }> = {
  OK: { label: 'In order', icon: 'check_circle', tone: 'success' },
  WARN: { label: 'Look at this', icon: 'warning', tone: 'warn' },
  FAIL: { label: 'Not working', icon: 'error', tone: 'danger' },
  OFF: { label: 'Not set up', icon: 'do_not_disturb_on', tone: '' }
};

/**
 * The setup check of this installation: the data folder, the data files, the Worker, the AI provider's settings and the
 * follow-up task, each with what is wrong and what to do; and a diagnostics file the user can save and read.
 */
@Component({
  selector: 'app-setup-check',
  standalone: true,
  imports: [DatePipe, ButtonModule, LoadingSkeletonComponent],
  template: `
    <section class="card" aria-labelledby="setup-check-title">
      <div class="head">
        <h2 class="card-title" id="setup-check-title"><span class="material-symbols-rounded" aria-hidden="true">health_and_safety</span>Setup check</h2>
        <button pButton outlined type="button" [disabled]="busy()" (click)="check()"><span class="material-symbols-rounded" aria-hidden="true">refresh</span>Check again</button>
      </div>
      <p class="lead">Checks the parts of this installation, on this computer. No call is made to the AI provider, and nothing is sent anywhere.</p>
      @if (error()) { <div class="alert error" role="alert"><span class="material-symbols-rounded" aria-hidden="true">error</span><span>{{ error() }}</span></div> }
      @if (report(); as r) {
        <ul class="checks">
          @for (c of r.checks; track c.key) {
            <li [attr.data-check]="c.key" [attr.data-status]="c.status">
              <span class="material-symbols-rounded icon" [class]="shown(c).tone" aria-hidden="true">{{ shown(c).icon }}</span>
              <div class="text">
                <div class="title-row"><span class="title">{{ c.title }}</span><span class="chip" [class]="shown(c).tone">{{ shown(c).label }}</span></div>
                <p class="detail">{{ c.detail }}</p>
              </div>
            </li>
          }
        </ul>
        <p class="versions">Version {{ r.appVersion }} · {{ r.runtime }} · {{ r.operatingSystem }} · checked {{ r.checkedAt | date:'medium' }}</p>
      } @else if (!error()) {
        <app-loading-skeleton variant="list" [rows]="5" label="Checking the setup" />
      }
      <div class="bundle">
        <p>A diagnostics file holds these checks, your settings without secrets, and the last 200 lines of the log with secrets taken out. It is saved on this computer and sent nowhere; read it before you share it.</p>
        <button pButton text type="button" [disabled]="busy()" (click)="saveBundle()"><span class="material-symbols-rounded" aria-hidden="true">download</span>Save diagnostics file</button>
      </div>
    </section>
  `,
  styles: [`
    :host { display: block; min-width: 0; }
    .head { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: .75rem; margin-bottom: 1rem; }
    .head .card-title { margin-bottom: 0; }
    .lead { color: var(--ajh-muted); font-size: .88rem; line-height: 1.5; max-width: 75ch; margin: -.35rem 0 1rem; }
    .checks { list-style: none; margin: 0; padding: 0; display: grid; }
    .checks li { display: grid; grid-template-columns: 1.5rem minmax(0, 1fr); gap: .65rem; padding: .7rem 0; border-top: 1px solid var(--ajh-border); }
    .checks li:first-child { border-top: 0; padding-top: 0; }
    .icon { font-size: 1.35rem; color: var(--ajh-muted); margin-top: .05rem; }
    .icon.success { color: var(--ajh-success); }
    .icon.warn { color: var(--ajh-warn); }
    .icon.danger { color: var(--ajh-danger); }
    .text { display: grid; gap: .2rem; min-width: 0; }
    .title-row { display: flex; flex-wrap: wrap; align-items: center; gap: .4rem .6rem; }
    .title { font-weight: 600; }
    .detail { font-size: .88rem; line-height: 1.5; overflow-wrap: anywhere; max-width: 85ch; }
    .versions { margin-top: .85rem; color: var(--ajh-muted); font-size: .8rem; overflow-wrap: anywhere; }
    .bundle { margin-top: 1.25rem; padding-top: 1rem; border-top: 1px solid var(--ajh-border); display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: .5rem 1rem; }
    .bundle p { flex: 1 1 28rem; color: var(--ajh-muted); font-size: .85rem; line-height: 1.5; max-width: 75ch; }
  `]
})
export class SetupCheckComponent {
  private readonly api = inject(ApiService);
  private readonly notify = inject(NotifyService);
  readonly report = signal<DiagnosticsReport | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);

  constructor() { void this.check(); }

  shown(check: DiagnosticCheck) { return SHOWN[check.status] ?? SHOWN.OFF; }

  async check(): Promise<void> {
    await this.run(async () => this.report.set(await this.api.diagnostics()));
  }

  async saveBundle(): Promise<void> {
    await this.run(async () => {
      const blob = await this.api.diagnosticsBundle();
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `jobhunter-diagnostics-${new Date().toISOString().slice(0, 19).replace(/[-:]/g, '').replace('T', '-')}.json`;
      link.click();
      URL.revokeObjectURL(url);
      this.notify.success('Diagnostics file saved. Read it before you share it.');
    });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try { await action(); } catch (e) { this.error.set(describeError(e)); } finally { this.busy.set(false); }
  }
}
