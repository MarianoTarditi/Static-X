import { addDays, daysBetween, isIsoDate, monthEnd, monthStart } from '@/lib/dates';

export const MONTH_OPTIONS = [3, 6, 12] as const;
export type Months = (typeof MONTH_OPTIONS)[number];
/** Every report endpoint accepts 1–366 inclusive days. */
export const MAX_DAYS = 366;

export interface Period { from: string; to: string; months: Months | null }

/** Reads ?meses= (3, 6 or 12; default 6) or a valid custom ?desde=&hasta= range of at most 366 days. */
export function periodFromParams(params: URLSearchParams, today: string): Period {
  const from = params.get('desde');
  const to = params.get('hasta');
  if (isIsoDate(from) && isIsoDate(to) && from <= to && daysBetween(from, to) < MAX_DAYS) return { from, to, months: null };
  const months = Number(params.get('meses'));
  const count: Months = (MONTH_OPTIONS as readonly number[]).includes(months) ? months as Months : 6;
  return { from: monthStart(today, -(count - 1)), to: today, months: count };
}

/** Calendar-month slices of an inclusive range, clipped to its bounds (the first and last may be partial). */
export function monthRanges(from: string, to: string): Array<{ from: string; to: string }> {
  const ranges: Array<{ from: string; to: string }> = [];
  for (let start = from; start <= to; start = monthStart(start, 1)) {
    const end = monthEnd(start);
    ranges.push({ from: start, to: end < to ? end : to });
  }
  return ranges;
}

/**
 * Retention needs completed days: the selected range ends yesterday at the latest. Null when no completed day remains.
 */
export function completedRange(period: Period, today: string): { from: string; to: string } | null {
  const yesterday = addDays(today, -1);
  const to = period.to < yesterday ? period.to : yesterday;
  return to >= period.from ? { from: period.from, to } : null;
}
