import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { SettingsStateService } from '../core/settings-state.service';
import { Settings } from '../core/models';
import { LlmNoticeComponent, providerHost, usesRemoteModel } from './llm-notice.component';

const demo: Settings = {
  mode: 'DEMO', llmProvider: 'Demo', llmDisplayName: 'Demo', llmBaseUrl: 'https://api.openai.com/v1/', llmConfigured: false, llmModel: 'gpt-4o-mini',
  openAiConfigured: false, masterResumePath: '', masterResumeExists: false, dataDirectory: 'C:\\data'
};
const cloud: Settings = { ...demo, llmProvider: 'OpenAI', llmDisplayName: 'Gateway', llmBaseUrl: 'https://llm.example.com:8443/v1/', llmModel: 'llama3.1:8b', llmConfigured: true };

describe('LlmNoticeComponent', () => {
  let fixture: ComponentFixture<LlmNoticeComponent>;
  const state = { settings: signal<Settings | null>(null), refresh: vi.fn().mockResolvedValue(demo) };

  function show(settings: Settings | null): string {
    state.settings.set(settings);
    fixture = TestBed.createComponent(LlmNoticeComponent);
    fixture.detectChanges();
    return (fixture.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ').trim();
  }

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [LlmNoticeComponent], providers: [{ provide: SettingsStateService, useValue: state }] });
  });

  it('names the provider and says what each action sends to it, whatever the execution mode', () => {
    const text = show(cloud);

    expect(text).toContain('Gateway (llama3.1:8b at llm.example.com:8443) analyses jobs and writes the proposals.');
    expect(text).toContain("Analysing a job sends it the job's title, company and description. The fit score is then worked out on this computer, so your skills are not sent for it.");
    expect(text).toContain('Preparing an application (“Apply” in the job list) also sends your name, the names of your verified facts and the text of the master resume used for the job, contact details included.');
    expect(text).toContain('Drafting a recruiter email sends the job title, the company, your name and the names of your verified facts.');
    // A letter or an email can start an analysis, and an analysis sends the description.
    expect(text).toContain('A job that was not analysed yet is analysed first, which sends its description as well. A match that is out of date is worked out again on this computer, and nothing is sent for that.');
    expect(text).toContain('it applies in DEMO and DRY_RUN as well');
  });

  it('does not repeat what it knew before when the saved provider cannot be read', async () => {
    // The settings in memory say Demo, but they may have been changed in another window since.
    state.refresh.mockRejectedValueOnce(new Error('The API cannot be reached.'));

    show(demo);
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();

    const page = fixture.nativeElement as HTMLElement;
    expect(page.querySelector('[data-testid="llm-notice"]')).toBeNull();
    expect(page.textContent).not.toContain('Nothing is sent to an AI provider');
    expect(page.querySelector('[data-testid="llm-unknown"]')!.textContent).toContain('The saved AI provider could not be read');
  });

  it('says that nothing is sent when the offline provider does the work', () => {
    const text = show(demo);

    expect(text).toContain('The offline Demo provider analyses jobs and writes the proposals on this computer. Nothing is sent to an AI provider.');
    expect(text).not.toContain('sends it');
  });

  it('says that a provider without an API key receives nothing and that the work fails until it has one', () => {
    const text = show({ ...cloud, llmConfigured: false });

    expect(text).toContain('Gateway is selected but has no API key. Nothing is sent to it, and analysing a job or preparing an application fails until a key is saved in Settings.');
    expect(text).not.toContain('sends it');
  });

  it('shows nothing until the settings are known, and asks for the saved ones', () => {
    state.refresh.mockClear();

    expect(show(null)).toBe('');
    expect(state.refresh).toHaveBeenCalledTimes(1);
  });

  it('passes on what the API says about an address that exposes what is sent, and only while that address is used', () => {
    const warning = 'The provider address uses http, so the API key and everything sent to llm.example.com travel unencrypted.';

    expect(show({ ...cloud, llmWarning: warning })).toContain(warning);
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="llm-warning"]')).not.toBeNull();

    show(cloud);
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="llm-warning"]')).toBeNull();
    show({ ...demo, llmWarning: warning });
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="llm-warning"]')).toBeNull();
  });

  it('tells a provider that is used from one that is only selected', () => {
    expect(usesRemoteModel(cloud)).toBe(true);
    expect(usesRemoteModel({ ...cloud, llmConfigured: false })).toBe(false);
    expect(usesRemoteModel({ ...demo, llmConfigured: true })).toBe(false);
    expect(providerHost('http://localhost:11434/v1/')).toBe('localhost:11434');
    expect(providerHost('not a url')).toBe('not a url');
  });
});
