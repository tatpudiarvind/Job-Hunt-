import { JobApplication } from '../../core/models';

/** Whether the app proposed a follow-up draft for the reminder as it stands now; a reminder moved since has none yet. */
export function followUpDraftProposed(app: JobApplication): boolean {
  return !!app.followUpProposedFor && !!app.followUpDueAt
    && new Date(app.followUpProposedFor).getTime() === new Date(app.followUpDueAt).getTime();
}
