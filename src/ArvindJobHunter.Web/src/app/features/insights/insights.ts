import { Ratio } from '../../core/models';

/** A range of days: from local midnight of its first day, to local midnight after its last. */
export interface DateRange { from: Date; to: Date; }

export type RangePreset = '30' | '90' | '365' | 'all';

/** The start of all time for the Insights page: before any job the app could have stored. */
const BEGINNING = new Date(2000, 0, 1);

function midnight(day: Date, plusDays = 0): Date {
  return new Date(day.getFullYear(), day.getMonth(), day.getDate() + plusDays);
}

/** The last 30, 90 or 365 days, today included; or every day up to today. */
export function presetRange(preset: RangePreset, today: Date): DateRange {
  const to = midnight(today, 1);
  return { from: preset === 'all' ? BEGINNING : midnight(today, 1 - Number(preset)), to };
}

/** The days from one date to another, both included, as the date inputs give them (yyyy-MM-dd); or what is wrong. */
export function customRange(from: string, to: string): DateRange | string {
  const [start, end] = [from, to].map(value => /^\d{4}-\d{2}-\d{2}$/.test(value) ? value.split('-').map(Number) : null);
  if (!start || !end) return 'Choose the first and the last day.';
  const range = { from: new Date(start[0], start[1] - 1, start[2]), to: new Date(end[0], end[1] - 1, end[2] + 1) };
  return range.to > range.from ? range : 'The last day comes before the first.';
}

/** "3 of 12 (25%)" when there are enough to compare, "3 of 12" when not, and a dash when there are none. */
export function rateText(ratio: Ratio): string {
  if (ratio.of === 0) return '\u2014';
  return ratio.percent === null ? `${ratio.count} of ${ratio.of}` : `${ratio.count} of ${ratio.of} (${ratio.percent}%)`;
}

/** Some to count, but fewer than the minimum a share is given of. */
export function tooFew(ratio: Ratio): boolean { return ratio.percent === null && ratio.of > 0; }

/** The width of a bar, in percent of the largest. */
export function barWidth(count: number, largest: number): number {
  return largest > 0 ? Math.round(count * 1000 / largest) / 10 : 0;
}
