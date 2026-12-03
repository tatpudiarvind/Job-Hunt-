import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AtsEstimate, ResumeReview } from '../../core/models';
import { beforeAndAfter, outcomeLabel, ResumeReviewComponent } from './resume-review.component';

const estimate = (score: number, requiredFound: number, source: 'MASTER' | 'TAILORED'): AtsEstimate => ({
  rulesVersion: 'ats-estimate-1', source, resumeVersionId: null, resumeFile: 'master-Resume.docx',
  required: { found: requiredFound, total: 2, percent: score }, preferred: { found: 0, total: 0, percent: null }, score,
  terms: [], checks: [], estimatedAt: '2026-11-23T09:00:00Z', disclaimer: 'An estimate by fixed rules.'
});

const review: ResumeReview = {
  resumeVersionId: 'resume-1', jobId: 'job-1', status: 'PROPOSED',
  paragraphs: [
    { index: 0, style: null, master: 'Jordan Avery', tailored: 'Jordan Avery', changed: false, changeIds: [] },
    { index: 1, style: null, master: 'Backend engineer.', tailored: 'Backend engineer on Kubernetes.', changed: true, changeIds: ['c1'] },
    { index: 3, style: null, master: 'C#, Azure', tailored: 'C#, Azure', changed: false, changeIds: [] }
  ],
  changes: [
    { id: 'c1', section: 'SUMMARY', decision: 'ACCEPTED', outcome: 'APPLIED', paragraphIndex: 1, oldText: 'Backend engineer.', newText: 'Backend engineer on Kubernetes.', evidence: ['CandidateFact:Kubernetes'] },
    { id: 'c2', section: 'SKILLS', decision: 'PROPOSED', outcome: 'NOT_ACCEPTED', paragraphIndex: 3, oldText: 'C#, Azure', newText: 'Azure, C#', evidence: ['CandidateFact:C#'] },
    { id: 'c3', section: 'SKILLS', decision: 'ACCEPTED', outcome: 'NOT_FOUND', paragraphIndex: null, oldText: 'Go', newText: 'Golang', evidence: ['CandidateFact:Go'] }
  ],
  before: estimate(50, 1, 'MASTER'), after: estimate(100, 2, 'TAILORED'), estimateUnavailable: null
};

describe('the side-by-side review', () => {
  it('says what became of each change', () => {
    expect(review.changes.map(outcomeLabel)).toEqual(['In the copy', 'Not accepted yet', 'Not in the copy: its text was not found']);
    expect(outcomeLabel({ outcome: 'NOT_ACCEPTED', decision: 'REJECTED' })).toBe('Rejected');
  });

  it('gives the estimate before and after in one sentence, and nothing without both', () => {
    expect(beforeAndAfter(review)).toBe('Estimate 50% for your master, 100% with the accepted changes: required terms 1 → 2 of 2.');
    expect(beforeAndAfter({ before: null, after: null })).toBeNull();
  });

  describe('as shown', () => {
    let fixture: ComponentFixture<ResumeReviewComponent>;
    let page: HTMLElement;
    const words = (element: Element | null) => element?.textContent?.replace(/\s+/g, ' ').trim() ?? null;

    function show(value: ResumeReview): void {
      fixture = TestBed.createComponent(ResumeReviewComponent);
      fixture.componentRef.setInput('review', value);
      fixture.detectChanges();
      page = fixture.nativeElement as HTMLElement;
    }

    it('shows both texts of every paragraph, marks the changed ones, and where a change not accepted would go', () => {
      show(review);

      const rows = Array.from(page.querySelectorAll('tbody tr'));
      expect(rows.map(row => row.classList.contains('changed'))).toEqual([false, true, false]);
      expect(words(rows[1].querySelector('.master p'))).toBe('Backend engineer.');
      expect(words(rows[1].querySelector('.tailored p'))).toBe('Backend engineer on Kubernetes.');
      expect(words(rows[1].querySelector('.tailored .chip'))).toBe('c1');
      expect(rows[0].querySelector('.tailored .chip')).toBeNull();
      expect(words(page.querySelector('[data-change="c2"]'))).toBe('Not accepted yet c2, SKILLS: would change “C#, Azure”');
      expect(words(page.querySelector('[data-testid="review-estimates"]'))).toBe(beforeAndAfter(review));
    });

    it('says why there is no estimate when there is none', () => {
      show({ ...review, before: null, after: null, estimateUnavailable: 'Analyze the job to see the estimate before and after.' });

      expect(words(page.querySelector('[data-testid="review-estimates"]'))).toBe('Analyze the job to see the estimate before and after.');
    });
  });
});
