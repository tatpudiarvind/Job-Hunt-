import { Component, computed, inject, signal } from '@angular/core';
import { SettingsStateService } from '../core/settings-state.service';
import { Settings } from '../core/models';

/** Whether an AI provider other than the offline one is selected and has a key. Without a key nothing is sent to it. */
export function usesRemoteModel(settings: Settings): boolean {
  return settings.llmProvider.toLowerCase() !== 'demo' && settings.llmConfigured;
}

/** The host a provider's address names, or the address as written when it is not a web address. */
export function providerHost(baseUrl: string): string {
  try { return new URL(baseUrl).host; } catch { return baseUrl; }
}

/**
 * Says, next to the buttons that start it, who analyses a job and writes the proposals, and what is sent there.
 * The provider is chosen apart from the execution mode, so with a cloud provider this holds in DEMO and DRY_RUN too.
 */
@Component({
  selector: 'app-llm-notice',
  standalone: true,
  template: `
    @if (settings(); as s) {
      <div class="llm-notice small" data-testid="llm-notice">
        <span class="material-symbols-rounded">{{ remote() ? 'cloud_upload' : 'computer' }}</span>
        @if (remote()) {
          <span>
            <b>{{ s.llmDisplayName }}</b> ({{ s.llmModel }} at {{ host() }}) analyses jobs and writes the proposals.
            Analysing a job sends it the job's title, company and description. The fit score is then worked out on this computer, so your skills are not sent for it.
            Preparing an application (“Apply” in the job list) also sends your name, the names of your verified facts and the text of the master resume used for the job, contact details included.
            Drafting a recruiter email sends the job title, the company, your name and the names of your verified facts.
            A job that was not analysed yet is analysed first, which sends its description as well. A match that is out of date is worked out again on this computer, and nothing is sent for that.
            The execution mode does not change this: it applies in DEMO and DRY_RUN as well.
          </span>
        } @else if (s.llmProvider.toLowerCase() === 'demo') {
          <span>The offline Demo provider analyses jobs and writes the proposals on this computer. Nothing is sent to an AI provider.</span>
        } @else {
          <span>{{ s.llmDisplayName }} is selected but has no API key. Nothing is sent to it, and analysing a job or preparing an application fails until a key is saved in Settings.</span>
        }
      </div>
      @if (remote() && s.llmWarning) {
        <div class="llm-notice warning small" data-testid="llm-warning">
          <span class="material-symbols-rounded">warning</span>
          <span>{{ s.llmWarning }}</span>
        </div>
      }
    } @else if (unknown()) {
      <div class="llm-notice warning small" data-testid="llm-unknown">
        <span class="material-symbols-rounded">warning</span>
        <span>The saved AI provider could not be read, so this page cannot say where a job is sent for analysis. Reload the page before you analyse a job or prepare an application.</span>
      </div>
    }
  `,
  styles: [`
    :host { display: grid; gap: .35rem; }
    .llm-notice { display: flex; gap: .5rem; align-items: flex-start; color: var(--ajh-muted); line-height: 1.5; }
    .llm-notice .material-symbols-rounded { font-size: 1.1rem; width: 1.1rem; height: 1.1rem; flex: none; margin-top: .15rem; }
    .llm-notice b { color: var(--ajh-text); }
    .llm-notice.warning { color: var(--ajh-warn); }
  `]
})
export class LlmNoticeComponent {
  private readonly state = inject(SettingsStateService);
  /** True once the saved settings could not be read. What was known before may be out of date, so it is not shown as fact. */
  readonly unknown = signal(false);
  readonly settings = computed(() => this.unknown() ? null : this.state.settings());
  readonly remote = computed(() => { const s = this.settings(); return s !== null && usesRemoteModel(s); });
  readonly host = computed(() => providerHost(this.settings()?.llmBaseUrl ?? ''));

  constructor() {
    // Asked again each time a page shows the notice: what it says must match the provider that is saved now,
    // also when the settings were changed in another window.
    void this.state.refresh().catch(() => this.unknown.set(true));
  }
}
