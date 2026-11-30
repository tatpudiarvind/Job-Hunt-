import { JobPipelineResult } from '../../core/models';

/** What "Prepare application" produced, in words, so that a run which proposed nothing does not read as a success. */
export function describePrepared(result: Pick<JobPipelineResult, 'resume' | 'coverLetter' | 'resumeApproval' | 'notes'>): string {
  const made: string[] = [];
  if (result.resume) {
    // An earlier API asked for approval at once; now the user decides on each change first.
    made.push(result.resumeApproval
      ? 'Resume changes proposed. Approve them in Approvals before anything is written.'
      : `${result.resume.changes?.length ?? 0} resume change(s) proposed. Accept or reject each one under “Resume & emails”, then ask for approval of the ones you accepted.`);
  }
  if (result.coverLetter) made.push('Cover letter drafted.');
  return [...(made.length ? made : ['Nothing was prepared.']), ...(result.notes ?? [])].join(' ');
}
