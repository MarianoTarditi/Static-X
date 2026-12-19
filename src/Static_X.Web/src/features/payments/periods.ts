import { addDays, daysBetween, monthEnd, monthStart } from '@/lib/dates';
import { wholePercent } from '@/lib/format';

/** Same stretch of the previous month: from its first day to the same day number (clamped to its last day). */
export function previousStretch(today: string) {
  const from = monthStart(today, -1);
  const elapsed = daysBetween(monthStart(today), today);
  const candidate = addDays(from, elapsed);
  const last = monthEnd(from);
  return { from, to: candidate > last ? last : candidate };
}

/** "6 % arriba" / "3 % abajo" (whole percent; below 0,5 % reads "igual que el") / null when there is nothing to compare. */
export function changeText(currentCents: number, previousCents: number): { text: string; delta: 'up' | 'down' } | null {
  if (previousCents <= 0) return null;
  const change = ((currentCents - previousCents) / previousCents) * 100;
  if (Math.round(Math.abs(change)) === 0) return { text: 'igual que el', delta: 'up' };
  return { text: `${wholePercent(Math.abs(change))} ${change > 0 ? 'arriba del' : 'abajo del'}`, delta: change > 0 ? 'up' : 'down' };
}

/** Last `count` calendar months ending with the current one, as inclusive ranges (the current month ends today). */
export function monthRanges(today: string, count: number) {
  return Array.from({ length: count }, (_, index) => {
    const from = monthStart(today, index - count + 1);
    return { from, to: index === count - 1 ? today : monthEnd(from) };
  });
}
