import { Job, SponsorshipMode, SponsorshipStatus } from '../../core/models';
import { SPONSORSHIP_MODES, SPONSORSHIP_STATUSES, describeSponsorshipMode, passesSponsorshipSetting, sponsorshipDisplay, sponsorshipOf } from './sponsorship';

describe('sponsorship', () => {
  // The same table as the API's rule (Domain.Tests · SponsorshipEvidenceTests): the page must filter as discovery does.
  const cases: [SponsorshipStatus, boolean, boolean, boolean][] = [
    ['EXPLICITLY_AVAILABLE', true, true, true],
    ['POSSIBLE_OR_CONSIDERED', false, true, true],
    ['NOT_MENTIONED', false, true, true],
    ['UNKNOWN', false, true, true],
    ['EXPLICITLY_NOT_AVAILABLE', false, false, true]
  ];

  it.each(cases)('%s passes strict: %s, relaxed: %s, off: %s', (status, strict, relaxed, off) => {
    expect(passesSponsorshipSetting('STRICT', status)).toBe(strict);
    expect(passesSponsorshipSetting('RELAXED', status)).toBe(relaxed);
    expect(passesSponsorshipSetting('OFF', status)).toBe(off);
  });

  it('gives every status a label of its own, and only an explicit offer the look of one', () => {
    const labels = SPONSORSHIP_STATUSES.map(status => sponsorshipDisplay(status).label);

    expect(new Set(labels).size).toBe(SPONSORSHIP_STATUSES.length);
    expect(SPONSORSHIP_STATUSES.filter(status => sponsorshipDisplay(status).chip === 'success')).toEqual(['EXPLICITLY_AVAILABLE']);
    expect(sponsorshipDisplay('EXPLICITLY_NOT_AVAILABLE').chip).toBe('danger');
  });

  it('gives no status the icon of something that was verified, because a status is read by rules', () => {
    const icons = SPONSORSHIP_STATUSES.map(status => sponsorshipDisplay(status).icon);

    expect(icons.filter(icon => /verif|seal|shield|security|approv/.test(icon))).toEqual([]);
    expect(new Set(icons).size).toBe(SPONSORSHIP_STATUSES.length);
  });

  it('shows a job without evidence, or with a status it does not know, as unclear and never as an offer', () => {
    const withoutEvidence: Pick<Job, 'sponsorship'> = { sponsorship: null };

    expect(sponsorshipOf(withoutEvidence)).toBe('UNKNOWN');
    expect(sponsorshipDisplay(null).label).toBe('Sponsorship unclear');
    expect(sponsorshipDisplay('MENTIONED' as SponsorshipStatus).label).toBe('Sponsorship unclear');
    expect(passesSponsorshipSetting('STRICT', sponsorshipOf(withoutEvidence))).toBe(false);
  });

  it('describes each setting in words', () => {
    const modes: SponsorshipMode[] = ['RELAXED', 'STRICT', 'OFF'];

    expect(SPONSORSHIP_MODES.map(mode => mode.value)).toEqual(modes);
    expect(describeSponsorshipMode('STRICT')).toBe('Only postings that say sponsorship is available.');
    expect(describeSponsorshipMode('RELAXED')).toBe('Everything except postings that say sponsorship is not available.');
    expect(describeSponsorshipMode('OFF')).toBe('Sponsorship is not considered.');
  });
});
