import { ResumeChange, ResumeChangeDecision } from '../../core/models';
import { approvalScope, decisionCounts, decisionLabel, isAccepted } from './resume-decisions';

describe('resume change decisions', () => {
  const change = (decision?: ResumeChangeDecision | null): ResumeChange => ({ section: 'SUMMARY', oldText: 'a', newText: 'b', evidence: ['CandidateFact:C#'], decision });

  it('counts a change stored before decisions existed as accepted, as its approval did', () => {
    expect(isAccepted(change(undefined))).toBe(true);
    expect(isAccepted(change(null))).toBe(true);
    expect(isAccepted(change('ACCEPTED'))).toBe(true);
    expect(isAccepted(change('PROPOSED'))).toBe(false);
    expect(isAccepted(change('REJECTED'))).toBe(false);
  });

  it('counts the changes by decision and names each', () => {
    const changes = [change('ACCEPTED'), change('REJECTED'), change('PROPOSED'), change('PROPOSED'), change(null)];

    expect(decisionCounts({ changes })).toEqual({ accepted: 2, rejected: 1, undecided: 2 });
    expect(changes.map(decisionLabel)).toEqual(['Accepted', 'Rejected', 'To decide', 'To decide', 'Accepted']);
  });

  it('says what an approval covers, what stays out, and when none can be asked for', () => {
    expect(approvalScope({ status: 'PROPOSED', changes: [change('PROPOSED')] })).toBe('Accept at least one change to ask for approval.');
    expect(approvalScope({ status: 'PROPOSED', changes: [change('ACCEPTED')] })).toBe('Approval covers the 1 accepted change(s).');
    expect(approvalScope({ status: 'PROPOSED', changes: [change('ACCEPTED'), change('REJECTED'), change('PROPOSED')] }))
      .toBe('Approval covers the 1 accepted change(s); 1 rejected and 1 undecided stay out of the resume.');
    expect(approvalScope({ status: 'GENERATED', changes: [change('ACCEPTED')] })).toBe('This tailored resume is written. Prepare the application again to change it.');
  });
});
