import { barWidth, customRange, presetRange, rateText, tooFew } from './insights';

describe('insights helpers', () => {
  it('takes the last days with today included, from local midnight to the midnight after today', () => {
    const lateToday = new Date(2026, 10, 30, 23, 59);

    expect(presetRange('30', lateToday)).toEqual({ from: new Date(2026, 10, 1), to: new Date(2026, 11, 1) });
    expect(presetRange('90', lateToday)).toEqual({ from: new Date(2026, 8, 2), to: new Date(2026, 11, 1) });
    expect(presetRange('all', lateToday).from).toEqual(new Date(2000, 0, 1));
  });

  it('takes a custom range with both days included, and says what is wrong with one it cannot use', () => {
    expect(customRange('2026-10-01', '2026-10-31')).toEqual({ from: new Date(2026, 9, 1), to: new Date(2026, 10, 1) });
    expect(customRange('2026-10-01', '2026-10-01')).toEqual({ from: new Date(2026, 9, 1), to: new Date(2026, 9, 2) });
    expect(customRange('2026-10-02', '2026-10-01')).toBe('The last day comes before the first.');
    expect(customRange('', '2026-10-01')).toBe('Choose the first and the last day.');
  });

  it('gives a share only with enough to compare, and marks the counts that are too few', () => {
    expect([rateText({ count: 5, of: 20, percent: 25 }), rateText({ count: 3, of: 12, percent: null }), rateText({ count: 0, of: 0, percent: null })])
      .toEqual(['5 of 20 (25%)', '3 of 12', '\u2014']);
    expect([tooFew({ count: 3, of: 12, percent: null }), tooFew({ count: 0, of: 0, percent: null }), tooFew({ count: 5, of: 20, percent: 25 })])
      .toEqual([true, false, false]);
    expect([barWidth(1, 3), barWidth(3, 3), barWidth(0, 0)]).toEqual([33.3, 100, 0]);
  });
});
