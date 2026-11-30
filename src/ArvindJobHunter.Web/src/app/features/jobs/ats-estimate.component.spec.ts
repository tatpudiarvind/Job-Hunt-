import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AtsEstimate, AtsTerm } from '../../core/models';
import { AtsEstimateComponent, estimateSummary, whereFound } from './ats-estimate.component';

const term = (name: string, more: Partial<AtsTerm> = {}): AtsTerm => ({
  term: name, importance: 'REQUIRED', found: true, foundAs: [name], sections: ['Skills'], occurrences: 1, repeated: false, evidence: [name], advice: null, ...more
});

const estimate: AtsEstimate = {
  rulesVersion: 'ats-estimate-1', source: 'MASTER', resumeVersionId: null, resumeFile: 'master-Resume.docx',
  required: { found: 2, total: 3, percent: 67 }, preferred: { found: 1, total: 2, percent: 50 }, score: 63,
  terms: [
    term('C#', { occurrences: 7, repeated: true, sections: ['Summary', 'Skills'] }),
    term('CI/CD', { foundAs: ['CI CD'], sections: ['Experience'] }),
    term('Kubernetes', { found: false, foundAs: [], sections: [], occurrences: 0, evidence: [], advice: 'Do not add unless true: no verified fact states it.' }),
    term('Terraform', { importance: 'PREFERRED' }),
    term('GraphQL', { importance: 'PREFERRED', found: false, foundAs: [], sections: [], occurrences: 0, advice: 'Not in this resume, though your verified fact “GraphQL” states it. If it matters for this job, say so in your own words.' })
  ],
  checks: [
    { key: 'headings', label: 'Section headings', outcome: 'OK', detail: 'Each of these sections has a heading.', restsOn: 'The sections a resume usually has: Summary, Experience.' },
    { key: 'tables', label: 'Tables', outcome: 'WARN', detail: '1 table(s). Some programs that read resumes read the text of a table out of order.', restsOn: 'The structure of the Word document.' }
  ],
  estimatedAt: '2026-11-23T09:00:00Z',
  disclaimer: 'An estimate by fixed rules of how much of the posting\'s wording your resume covers. It is not how any employer\'s system reads or ranks resumes.'
};

describe('the keyword estimate', () => {
  it('says the share and what it is made of, and that there is none without a term', () => {
    expect(estimateSummary(estimate)).toBe('Estimate 63%: the resume has 2 of 3 required term(s) and 1 of 2 preferred term(s) of the posting.');
    expect(estimateSummary({ ...estimate, preferred: { found: 0, total: 0, percent: null } })).toBe('Estimate 63%: the resume has 2 of 3 required term(s) of the posting.');
    expect(estimateSummary({ ...estimate, score: null })).toBe('The analysis names no skill to look for, so there is no estimate.');
  });

  it('names the forms a term is written in only when they differ from it', () => {
    expect(whereFound(term('CI/CD', { foundAs: ['CI CD', 'ci/cd'], sections: ['Experience'] }))).toBe('as “CI CD”, under Experience');
    expect(whereFound(term('C#', { foundAs: ['c#'], sections: ['Summary', 'Skills'] }))).toBe('under Summary, Skills');
  });

  describe('as shown', () => {
    let fixture: ComponentFixture<AtsEstimateComponent>;
    let page: HTMLElement;
    const words = (element: Element | null) => element?.textContent?.replace(/\s+/g, ' ').trim() ?? null;

    beforeEach(() => {
      fixture = TestBed.createComponent(AtsEstimateComponent);
      fixture.componentRef.setInput('estimate', estimate);
      fixture.detectChanges();
      page = fixture.nativeElement as HTMLElement;
    });

    it('is called an estimate, says what it is not, and how it weighs the terms', () => {
      expect(words(page.querySelector('[data-testid="ats-summary"]'))).toBe(estimateSummary(estimate));
      expect(words(page.querySelector('[data-testid="ats-disclaimer"]'))).toContain('It is not how any employer\'s system reads or ranks resumes.');
      expect(page.textContent).toContain('Required terms count for 75% and preferred terms for 25%.');
    });

    it('shows each term, where it stands, the facts that state it, and the advice for a missing one', () => {
      const row = (name: string) => words(page.querySelector(`tr[data-term="${name}"]`));

      expect(row('CI/CD')).toContain('Yes, as “CI CD”, under Experience');
      expect(row('C#')).toContain('7 times');
      expect(row('Kubernetes')).toContain('Not found');
      expect(row('Kubernetes')).toContain('Do not add unless true: no verified fact states it.');
      expect(row('Kubernetes')).toContain('required');
      expect(row('Terraform')).toContain('preferred');
      expect(row('GraphQL')).toContain('though your verified fact “GraphQL” states it');
      expect(page.querySelectorAll('[data-testid="repeated"]').length).toBe(1);
    });

    it('shows each structure check with what it reads', () => {
      expect(words(page.querySelector('[data-check="tables"] div'))).toBe('Tables (worth a look): 1 table(s). Some programs that read resumes read the text of a table out of order. Reads the structure of the Word document.');
      expect(page.querySelector('[data-check="tables"] .material-symbols-rounded')!.textContent).toBe('warning');
      expect(page.querySelector('[data-check="headings"]')!.classList).toContain('ok');
    });
  });
});
