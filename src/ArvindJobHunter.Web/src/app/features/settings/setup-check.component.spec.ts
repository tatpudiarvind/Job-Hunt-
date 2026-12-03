import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { DiagnosticsReport } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { SetupCheckComponent } from './setup-check.component';

const report: DiagnosticsReport = {
  checkedAt: '2026-12-01T09:00:00Z', appVersion: '1.0.0', runtime: '.NET 10.0.0', operatingSystem: 'Microsoft Windows 10.0.26100',
  checks: [
    { key: 'DATA_FOLDER', title: 'Data folder', status: 'OK', detail: 'C:\\data can be written to; 120.5 GB free.' },
    { key: 'WORKER', title: 'Worker', status: 'OFF', detail: 'Not set up.' },
    { key: 'AI_PROVIDER', title: 'AI provider', status: 'FAIL', detail: 'Gateway is chosen but has no API key.' },
    { key: 'FOLLOW_UPS', title: 'Follow-up check', status: 'WARN', detail: 'The last check failed.' }
  ]
};

describe('SetupCheckComponent', () => {
  let api: { diagnostics: ReturnType<typeof vi.fn>; diagnosticsBundle: ReturnType<typeof vi.fn> };
  let notify: { success: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<SetupCheckComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  async function render(): Promise<void> {
    fixture = TestBed.createComponent(SetupCheckComponent);
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
  }

  beforeEach(() => {
    api = { diagnostics: vi.fn().mockResolvedValue(report), diagnosticsBundle: vi.fn().mockResolvedValue(new Blob(['{}'], { type: 'application/json' })) };
    notify = { success: vi.fn() };
    TestBed.configureTestingModule({ imports: [SetupCheckComponent], providers: [providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }] });
  });

  it('shows each check with its state in words, not only in colour, and what it found', async () => {
    await render();

    const shown = Array.from(page().querySelectorAll('.checks li')).map(item => [
      item.querySelector('.title')!.textContent, item.querySelector('.chip')!.textContent, item.querySelector('.chip')!.className, item.querySelector('.detail')!.textContent
    ]);
    expect(shown).toEqual([
      ['Data folder', 'In order', 'chip success', 'C:\\data can be written to; 120.5 GB free.'],
      ['Worker', 'Not set up', 'chip', 'Not set up.'],
      ['AI provider', 'Not working', 'chip danger', 'Gateway is chosen but has no API key.'],
      ['Follow-up check', 'Look at this', 'chip warn', 'The last check failed.']
    ]);
    expect(page().querySelector('.versions')!.textContent).toContain('Version 1.0.0 · .NET 10.0.0 · Microsoft Windows 10.0.26100');
  });

  it('checks again when asked, and saves the diagnostics file', async () => {
    await render();
    const create = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:diagnostics');
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined);
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);

    await fixture.componentInstance.check();
    await fixture.componentInstance.saveBundle();

    expect(api.diagnostics).toHaveBeenCalledTimes(2);
    expect(api.diagnosticsBundle).toHaveBeenCalled();
    expect(click).toHaveBeenCalled();
    expect(notify.success).toHaveBeenCalledWith('Diagnostics file saved. Read it before you share it.');
    create.mockRestore(); revoke.mockRestore(); click.mockRestore();
  });

  it('says what went wrong with the reference the API log knows it by', async () => {
    api.diagnostics.mockRejectedValue(new HttpErrorResponse({ status: 500, headers: new HttpHeaders({ 'X-Correlation-Id': 'abc:1' }), error: { title: 'An error occurred.' } }));
    await render();

    expect(page().querySelector('[role="alert"]')!.textContent).toContain('An error occurred. (Reference: abc:1)');
  });
});
