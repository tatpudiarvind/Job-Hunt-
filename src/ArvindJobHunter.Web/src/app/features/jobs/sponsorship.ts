import { Job, SponsorshipMode, SponsorshipStatus } from '../../core/models';

/**
 * How a sponsorship status is shown: a short label for a badge, and a sentence that says what it means.
 * The icon only repeats the label for the eye, so it is hidden from assistive technology where it is shown. None of
 * the icons is a seal: a status is read from the posting by fixed rules, and nobody has verified it.
 */
export interface SponsorshipDisplay { label: string; chip: 'success' | 'primary' | 'warn' | 'danger' | ''; icon: string; meaning: string; }

const DISPLAY: Record<SponsorshipStatus, SponsorshipDisplay> = {
  EXPLICITLY_AVAILABLE: { label: 'Sponsorship available', chip: 'success', icon: 'check', meaning: 'The posting says that visa sponsorship is available.' },
  POSSIBLE_OR_CONSIDERED: { label: 'Sponsorship possible', chip: 'primary', icon: 'help', meaning: 'The posting says that sponsorship is possible or considered, or offers help with a visa.' },
  EXPLICITLY_NOT_AVAILABLE: { label: 'No sponsorship', chip: 'danger', icon: 'block', meaning: 'The posting says that visa sponsorship is not available.' },
  NOT_MENTIONED: { label: 'Sponsorship not mentioned', chip: '', icon: 'remove', meaning: 'The posting says nothing about visas or sponsorship.' },
  UNKNOWN: { label: 'Sponsorship unclear', chip: 'warn', icon: 'question_mark', meaning: 'The posting mentions visas or sponsorship, but does not say whether sponsorship is offered.' }
};

/** The statuses in the order they are offered for a correction. */
export const SPONSORSHIP_STATUSES: SponsorshipStatus[] = ['EXPLICITLY_AVAILABLE', 'POSSIBLE_OR_CONSIDERED', 'EXPLICITLY_NOT_AVAILABLE', 'NOT_MENTIONED', 'UNKNOWN'];

/** Said wherever a status is shown: a status describes the posting, not the reader. */
export const SPONSORSHIP_CAVEAT = 'A status says what the posting says. It does not say whether you would be granted a visa.';

export function sponsorshipDisplay(status: SponsorshipStatus | null | undefined): SponsorshipDisplay {
  return DISPLAY[status ?? 'UNKNOWN'] ?? DISPLAY.UNKNOWN;
}

/** The status of a job. A job the API returned without evidence is shown as unclear, never as an offer. */
export function sponsorshipOf(job: Pick<Job, 'sponsorship'>): SponsorshipStatus {
  return job.sponsorship?.status ?? 'UNKNOWN';
}

/** The API's rule (`SponsorshipRules.Accepts`): strict lets only an explicit offer through, relaxed everything but a refusal. */
export function passesSponsorshipSetting(mode: SponsorshipMode, status: SponsorshipStatus): boolean {
  if (mode === 'STRICT') return status === 'EXPLICITLY_AVAILABLE';
  if (mode === 'RELAXED') return status !== 'EXPLICITLY_NOT_AVAILABLE';
  return true;
}

export const SPONSORSHIP_MODES: { value: SponsorshipMode; label: string; meaning: string }[] = [
  { value: 'RELAXED', label: 'Relaxed', meaning: 'Everything except postings that say sponsorship is not available.' },
  { value: 'STRICT', label: 'Strict', meaning: 'Only postings that say sponsorship is available.' },
  { value: 'OFF', label: 'Off', meaning: 'Sponsorship is not considered.' }
];

export function describeSponsorshipMode(mode: SponsorshipMode): string {
  return SPONSORSHIP_MODES.find(m => m.value === mode)?.meaning ?? '';
}
