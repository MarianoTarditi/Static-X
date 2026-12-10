/** Pure helpers for the report charts (no React). Amounts are integer ARS cents. */
import { formatCount, formatPercent } from '@/lib/format';

export type ChartType = 'bar' | 'line' | 'pie' | 'table';

/** tone 1..4 maps to --chart-1, --chart-2, --chart-3 and --chart-other through CSS classes (never inline colors). */
export interface ChartSeries { id: string; name: string; tone: 1 | 2 | 3 | 4; values: number[] }
export interface ChartBucket { short: string; long: string; from: string; to: string }

const LOCALE = 'es-AR';

/** Signed percent change: "+6,2 %" / "−3,0 %", or null without a positive base. */
export function percentChange(current: number, previous: number): { text: string; up: boolean } | null {
  if (previous <= 0) return null;
  const change = ((current - previous) / previous) * 100;
  return { text: `${change >= 0 ? '+' : ''}${formatPercent(change)}`, up: change >= 0 };
}

/** Signed whole count: "+12", "−3", "0". */
export const signedCount = (value: number) => `${value > 0 ? '+' : value < 0 ? '−' : ''}${formatCount(Math.abs(value))}`;

const averageFormat = new Intl.NumberFormat(LOCALE, { maximumFractionDigits: 1 });
/** Average with at most one decimal: "4,5", "12". */
export const formatAverage = (value: number) => averageFormat.format(value);

/**
 * Rounds a maximum up to a readable axis top split in four steps; zero data still gets a visible axis. With `integer`
 * the four steps are whole numbers (for counts).
 */
export function niceMax(value: number, integer = false): number {
  if (integer) return Math.max(4, Math.ceil(niceMax(value) / 4) * 4);
  if (!(value > 0)) return 4;
  const quarter = value / 4;
  const power = 10 ** Math.floor(Math.log10(quarter));
  for (const step of [1, 1.5, 2, 2.5, 3, 4, 5, 6, 7.5, 8, 10]) {
    if (step * power >= quarter && !(power < 10 && step % 1)) return step * power * 4;
  }
  return 40 * power;
}

/** Compact pesos for axes and labels: "$ 42,3 M", "$ 250 mil", "$ 900". */
export function shortMoney(cents: number): string {
  const pesos = cents / 100;
  const sign = pesos < 0 ? '−' : '';
  const abs = Math.abs(pesos);
  if (abs >= 1_000_000) return `${sign}$ ${(abs / 1_000_000).toLocaleString(LOCALE, { maximumFractionDigits: 1 })} M`;
  if (abs >= 1_000) return `${sign}$ ${(abs / 1_000).toLocaleString(LOCALE, { maximumFractionDigits: 0 })} mil`;
  return `${sign}$ ${Math.round(abs).toLocaleString(LOCALE)}`;
}

/** Sum of the visible series for one bucket. */
export const bucketTotal = (series: ChartSeries[], index: number) => series.reduce((sum, item) => sum + (item.values[index] ?? 0), 0);

/** Sum of one series across all buckets. */
export const seriesTotal = (series: ChartSeries) => series.values.reduce((sum, value) => sum + value, 0);

/** Whole-number share in percent; 0 when the total is 0. */
export const share = (part: number, total: number) => (total > 0 ? Math.round((part / total) * 100) : 0);

/** SVG path for a bar whose top corners are rounded (radius 4, smaller for short bars). */
export function barPath(x: number, y: number, width: number, height: number, roundTop: boolean): string {
  const r = roundTop ? Math.min(4, height, width / 2) : 0;
  return `M${x} ${y + height} V${y + r} q0 -${r} ${r} -${r} h${width - 2 * r} q${r} 0 ${r} ${r} V${y + height} Z`;
}

/** SVG path for a donut slice between two angles (radians, clockwise from 12 o'clock when a0 = -π/2). */
export function slicePath(cx: number, cy: number, outer: number, inner: number, a0: number, a1: number): string {
  if (a1 - a0 >= Math.PI * 2 - 1e-6) {
    return `M${cx} ${cy - outer} A${outer} ${outer} 0 1 1 ${cx - 0.01} ${cy - outer} L${cx - 0.01} ${cy - inner} A${inner} ${inner} 0 1 0 ${cx} ${cy - inner} Z`;
  }
  const point = (radius: number, angle: number) => `${(cx + radius * Math.cos(angle)).toFixed(1)} ${(cy + radius * Math.sin(angle)).toFixed(1)}`;
  const large = a1 - a0 > Math.PI ? 1 : 0;
  return `M${point(outer, a0)} A${outer} ${outer} 0 ${large} 1 ${point(outer, a1)} L${point(inner, a1)} A${inner} ${inner} 0 ${large} 0 ${point(inner, a0)} Z`;
}

const pointsFormat = new Intl.NumberFormat(LOCALE, { minimumFractionDigits: 1, maximumFractionDigits: 1 });
/** Signed percentage-point difference: "+2,5 p. p.", "−1,0 p. p.". */
export const formatPoints = (value: number) => `${value > 0 ? '+' : value < 0 ? '−' : ''}${pointsFormat.format(Math.abs(value))} p. p.`;
