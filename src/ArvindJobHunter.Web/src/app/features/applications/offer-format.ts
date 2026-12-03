import { formatNumber } from '@angular/common';
import { OfferNote } from '../../core/models';

const PERIODS: Record<string, string> = { YEAR: 'a year', MONTH: 'a month', DAY: 'a day', HOUR: 'an hour' };
const WORK_MODES: Record<string, string> = { REMOTE: 'Remote', HYBRID: 'Hybrid', ONSITE: 'On-site' };

export const PAY_PERIOD_OPTIONS = [
  { label: 'A year', value: 'YEAR' }, { label: 'A month', value: 'MONTH' }, { label: 'A day', value: 'DAY' }, { label: 'An hour', value: 'HOUR' }
];
export const WORK_MODE_OPTIONS = [{ label: 'Remote', value: 'REMOTE' }, { label: 'Hybrid', value: 'HYBRID' }, { label: 'On-site', value: 'ONSITE' }];

/** The base pay in the currency the user named, for the period the user named: “SGD 72,500.55 a year”. Nothing is converted. */
export function basePayText(offer: OfferNote, locale: string): string | null {
  if (offer.basePay === null || offer.basePay === undefined) return null;
  const amount = formatNumber(offer.basePay, locale, '1.0-2');
  return [offer.currency, amount, offer.payPeriod ? PERIODS[offer.payPeriod] : null].filter(part => !!part).join(' ');
}

export function workModeText(offer: OfferNote): string | null {
  return offer.workMode ? WORK_MODES[offer.workMode] ?? offer.workMode : null;
}
