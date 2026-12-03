import { ResumeChange, ResumeVersion } from '../../core/models';

/** A change counts as accepted when the user accepted it, or when it was stored before changes had decisions. */
export function isAccepted(change: ResumeChange): boolean {
  return change.decision == null || change.decision === 'ACCEPTED';
}

export interface DecisionCounts { accepted: number; rejected: number; undecided: number; }

export function decisionCounts(resume: Pick<ResumeVersion, 'changes'>): DecisionCounts {
  const counts: DecisionCounts = { accepted: 0, rejected: 0, undecided: 0 };
  for (const change of resume.changes) {
    if (isAccepted(change)) counts.accepted++;
    else if (change.decision === 'REJECTED') counts.rejected++;
    else counts.undecided++;
  }
  return counts;
}

/** The decision in words, for the header of a change. */
export function decisionLabel(change: ResumeChange): string {
  return isAccepted(change) ? 'Accepted' : change.decision === 'REJECTED' ? 'Rejected' : 'To decide';
}

/** What asking for approval now covers, or why it cannot be asked for. */
export function approvalScope(resume: Pick<ResumeVersion, 'changes' | 'status'>): string {
  if (resume.status === 'GENERATED') return 'This tailored resume is written. Prepare the application again to change it.';
  const { accepted, rejected, undecided } = decisionCounts(resume);
  if (accepted === 0) return 'Accept at least one change to ask for approval.';
  const left = [rejected ? `${rejected} rejected` : '', undecided ? `${undecided} undecided` : ''].filter(Boolean);
  return `Approval covers the ${accepted} accepted change(s)` + (left.length ? `; ${left.join(' and ')} stay out of the resume.` : '.');
}
