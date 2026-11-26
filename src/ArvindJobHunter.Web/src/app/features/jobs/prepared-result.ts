import { JobPipelineResult } from '../../core/models';

/** What "Prepare application" produced, in words, so that a run which proposed nothing does not read as a success. */
export function describePrepared(result: Pick<JobPipelineResult, 'resume' | 'coverLetter' | 'resumeApproval' | 'notes'>): string {
  const made: string[] = [];
  if (result.resume) made.push(result.resumeApproval ? 'Resume changes proposed. Approve them in Approvals before anything is written.' : 'Resume changes proposed.');
  if (result.coverLetter) made.push('Cover letter drafted.');
  return [...(made.length ? made : ['Nothing was prepared.']), ...(result.notes ?? [])].join(' ');
}
