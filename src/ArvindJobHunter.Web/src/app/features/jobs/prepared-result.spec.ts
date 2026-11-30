import { ApprovalRequest, EmailDraft, ResumeVersion } from '../../core/models';
import { describePrepared } from './prepared-result';

describe('describePrepared', () => {
  const resume = {} as ResumeVersion;
  const coverLetter = {} as EmailDraft;
  const resumeApproval = {} as ApprovalRequest;

  it('says that nothing was prepared, and why, when no change and no letter came back', () => {
    const notes = ['No resume change was proposed: no fact about you is verified yet.', 'No cover letter was drafted.'];

    expect(describePrepared({ resume: null, coverLetter: null, resumeApproval: null, notes }))
      .toBe('Nothing was prepared. No resume change was proposed: no fact about you is verified yet. No cover letter was drafted.');
  });

  it('names what was prepared and points to the approval, as an earlier API asked for one at once', () => {
    expect(describePrepared({ resume, coverLetter, resumeApproval, notes: [] }))
      .toBe('Resume changes proposed. Approve them in Approvals before anything is written. Cover letter drafted.');
  });

  it('asks the user to decide on each proposed change before asking for approval', () => {
    const proposed = { changes: [{}, {}] } as ResumeVersion;

    expect(describePrepared({ resume: proposed, coverLetter, resumeApproval: null, notes: [] }))
      .toBe('2 resume change(s) proposed. Accept or reject each one under “Resume & emails”, then ask for approval of the ones you accepted. Cover letter drafted.');
  });

  it('adds what was left out to what was prepared', () => {
    expect(describePrepared({ resume: null, coverLetter, resumeApproval: null, notes: ['No resume change was proposed.'] }))
      .toBe('Cover letter drafted. No resume change was proposed.');
  });

  it('reads an answer without notes, as an earlier API version gave it', () => {
    expect(describePrepared({ resume: null, coverLetter: null, resumeApproval: null })).toBe('Nothing was prepared.');
  });
});
