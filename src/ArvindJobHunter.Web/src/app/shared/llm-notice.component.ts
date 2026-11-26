import { Component, computed, inject } from '@angular/core';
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
            Analysing a job sends it the job posting and the names of your verified skills.
            Preparing an application (“Apply” in the job list) also sends your name, the text of your master resume and your verified facts.
            Drafting a recruiter email sends the job title, the company, your name and your verified facts.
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
  readonly settings = this.state.settings;
  readonly remote = computed(() => { const s = this.settings(); return s !== null && usesRemoteModel(s); });
  readonly host = computed(() => providerHost(this.settings()?.llmBaseUrl ?? ''));

  constructor() {
    // Asked again each time a page shows the notice: what it says must match the provider that is saved now,
    // also when the settings were changed in another window.
    void this.state.refresh().catch(() => undefined);
  }
}
