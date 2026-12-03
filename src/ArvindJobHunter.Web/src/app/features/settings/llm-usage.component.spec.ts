import { ComponentFixture, TestBed } from '@angular/core/testing';
import { providePrimeNG } from 'primeng/config';
import { ApiService } from '../../core/api.service';
import { LlmUsageLine, LlmUsageReport } from '../../core/models';
import { NotifyService } from '../../shared/notify.service';
import { LlmUsageComponent, priceRows, pricesToSave } from './llm-usage.component';

function line(prompt: string, more: Partial<LlmUsageLine> = {}): LlmUsageLine {
  return {
    provider: 'OpenAI', model: 'gpt-4o-mini', prompt, calls: 3, answered: 2, unusable: 1, failed: 0, retries: 1,
    promptTokens: 12000, completionTokens: 3400, cost: null, currency: null, ...more
  };
}

const report: LlmUsageReport = {
  months: [{
    month: '2026-11', calls: 4, promptTokens: 13000, completionTokens: 3600, costs: [{ currency: 'USD', amount: 0.0039 }], unpricedLines: 1,
    lines: [line('job-analysis@1', { cost: 0.0039, currency: 'USD' }), line('resume-import@1', { provider: 'Gateway', model: 'llama3.1:8b', calls: 1 })]
  }],
  prices: [{ provider: 'OpenAI', model: 'gpt-4o-mini', inputPerMillion: 0.15, outputPerMillion: 0.6, currency: 'USD' }]
};

describe('LlmUsageComponent', () => {
  let api: { llmUsage: ReturnType<typeof vi.fn>; saveLlmPrices: ReturnType<typeof vi.fn> };
  let notify: { success: ReturnType<typeof vi.fn> };
  let fixture: ComponentFixture<LlmUsageComponent>;

  function page(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  async function render(answer: LlmUsageReport = report): Promise<void> {
    api.llmUsage.mockResolvedValue(answer);
    fixture = TestBed.createComponent(LlmUsageComponent);
    await new Promise(resolve => setTimeout(resolve));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(() => {
    api = { llmUsage: vi.fn(), saveLlmPrices: vi.fn().mockResolvedValue(report) };
    notify = { success: vi.fn() };
    TestBed.configureTestingModule({ imports: [LlmUsageComponent], providers: [providePrimeNG(), { provide: ApiService, useValue: api }, { provide: NotifyService, useValue: notify }] });
  });

  it('shows each month with its calls and tokens, and a cost only for a model with a price', async () => {
    await render();

    expect(page().querySelector('h3')!.textContent).toBe('November 2026');
    expect(page().querySelector('.summary')!.textContent!.replace(/\s+/g, ' ').trim()).toBe('4 calls · 13,000 tokens sent · 3,600 received · USD 0.0039 · 1 line without a price');
    const rows = Array.from(page().querySelectorAll('.usage tbody tr'));
    const cells = (row: Element) => Array.from(row.querySelectorAll('th span, td')).map(cell => cell.textContent!.trim());
    expect(cells(rows[0])).toEqual(['job-analysis@1', 'OpenAI · gpt-4o-mini', '3', '1', '0', '1', '12,000', '3,400', 'USD 0.0039']);
    expect(cells(rows[1]).at(-1)).toBe('no price');
  });

  it('says so when no call was counted', async () => {
    await render({ months: [], prices: [] });

    expect(page().querySelector('[data-testid="no-usage"]')!.textContent).toBe('No call to an AI provider has been counted yet.');
    expect(page().querySelector('.prices')).toBeNull();
  });

  it('offers a price for each model priced or used, once, and saves only the models with both amounts', async () => {
    await render();
    expect(fixture.componentInstance.rows.map(row => `${row.provider} ${row.model} ${row.input} ${row.output} ${row.currency}`))
      .toEqual(['Gateway llama3.1:8b null null USD', 'OpenAI gpt-4o-mini 0.15 0.6 USD']);

    fixture.componentInstance.rows[0] = { ...fixture.componentInstance.rows[0], input: 0, output: 0, currency: ' EUR ' };
    await fixture.componentInstance.savePrices();

    expect(api.saveLlmPrices).toHaveBeenCalledWith([
      { provider: 'Gateway', model: 'llama3.1:8b', inputPerMillion: 0, outputPerMillion: 0, currency: 'EUR' },
      { provider: 'OpenAI', model: 'gpt-4o-mini', inputPerMillion: 0.15, outputPerMillion: 0.6, currency: 'USD' }
    ]);
    expect(notify.success).toHaveBeenCalledWith('Prices saved for 2 models.');
  });

  it('saves nothing when a model has only one of its two amounts, and says which', async () => {
    await render();
    fixture.componentInstance.rows[0] = { ...fixture.componentInstance.rows[0], input: 0.2 };

    await fixture.componentInstance.savePrices();
    fixture.detectChanges();

    expect(api.saveLlmPrices).not.toHaveBeenCalled();
    expect(page().querySelector('[role="alert"]')!.textContent).toContain('Enter both amounts for Gateway llama3.1:8b, or neither.');
  });

  it('keeps a model priced once, whatever the case of its name', () => {
    const rows = priceRows({ ...report, months: [{ ...report.months[0], lines: [line('job-analysis@1', { provider: 'openai', model: 'GPT-4O-MINI' })] }] });

    expect(rows.length).toBe(1);
    expect(pricesToSave([])).toEqual([]);
  });
});
