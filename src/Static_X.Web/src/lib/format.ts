import { BUSINESS_TIME_ZONE } from './dates';

const LOCALE = 'es-AR';
const integer = new Intl.NumberFormat(LOCALE, { maximumFractionDigits: 0 });
const decimal1 = new Intl.NumberFormat(LOCALE, { minimumFractionDigits: 1, maximumFractionDigits: 1 });

/** Formats whole pesos from integer cents: 4200000 → "$ 42.000" (no decimals by design rule). */
export function formatMoney(cents: number): string {
  const pesos = Math.round(cents / 100);
  const sign = pesos < 0 ? '−' : '';
  return `${sign}$ ${integer.format(Math.abs(pesos))}`;
}

/** Formats large chart amounts in millions: 8040000 pesos → "8,04 M". */
export function formatMillions(pesos: number): string {
  return `${new Intl.NumberFormat(LOCALE, { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(pesos / 1_000_000)} M`;
}

/** Formats a count with thousands separators: 1248 → "1.248". */
export const formatCount = (value: number) => integer.format(value);

/** Formats a percentage in prose: 6.2 → "6,2 %". */
export const formatPercent = (value: number) => `${value < 0 ? '−' : ''}${decimal1.format(Math.abs(value))} %`;

const pad = (value: number) => String(value).padStart(2, '0');
const NBSP = '\u00a0';

/** Whole percent with the Argentine spacing ("5 %"); `signed` adds an explicit sign ("+5 %", "−3 %"). */
export function wholePercent(value: number, signed = false): string {
  const rounded = Math.round(value);
  const sign = rounded < 0 ? '−' : signed && rounded > 0 ? '+' : '';
  return `${sign}${integer.format(Math.abs(rounded))}${NBSP}%`;
}

const businessParts = new Intl.DateTimeFormat('en-GB', {
  timeZone: BUSINESS_TIME_ZONE, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
});

interface CalendarParts { year: number; month: number; day: number; hour: number; minute: number }

/** Calendar parts: date-only strings (YYYY-MM-DD) are taken as-is; instants are read in Buenos Aires time. */
function toParts(value: string | Date): CalendarParts | null {
  if (typeof value === 'string') {
    const dateOnly = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
    if (dateOnly) return { year: Number(dateOnly[1]), month: Number(dateOnly[2]), day: Number(dateOnly[3]), hour: 0, minute: 0 };
  }
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) return null;
  const parts = Object.fromEntries(businessParts.formatToParts(date).map((part) => [part.type, Number(part.value)]));
  return { year: parts.year!, month: parts.month!, day: parts.day!, hour: parts.hour!, minute: parts.minute! };
}

/** Formats DD/MM/AAAA; with `short`, dates within the current (Buenos Aires) year render as DD/MM. */
export function formatDate(value: string | Date, options: { short?: boolean; now?: Date } = {}): string {
  const parts = toParts(value);
  if (!parts) return '—';
  const base = `${pad(parts.day)}/${pad(parts.month)}`;
  if (options.short && parts.year === toParts(options.now ?? new Date())?.year) return base;
  return `${base}/${parts.year}`;
}

/** Formats a 24-hour Buenos Aires clock time: "10:57". */
export function formatTime(value: string | Date): string {
  const parts = toParts(value);
  if (!parts) return '—';
  return `${pad(parts.hour)}:${pad(parts.minute)}`;
}

/** Formats an Argentine phone number as area code and dashed number: "3415550142" → "341 555-0142". */
export function formatPhone(digits: string): string {
  const clean = digits.replace(/\D/g, '');
  if (clean.length !== 10) return digits;
  return `${clean.slice(0, 3)} ${clean.slice(3, 6)}-${clean.slice(6)}`;
}

/** Builds up to two uppercase initials from a full name or an email address. */
export function initials(source: string): string {
  const name = source.includes('@') ? (source.split('@')[0] ?? '') : source;
  const parts = name.split(/[\s._-]+/).filter(Boolean);
  const letters = parts.length >= 2 ? `${parts[0]![0]}${parts[1]![0]}` : name.slice(0, 2);
  return letters.toLocaleUpperCase(LOCALE) || '?';
}

/** Spanish join without the "·" separator: ["a","b","c"] → "a, b y c". */
export function joinList(items: string[]): string {
  if (items.length <= 1) return items.join('');
  return `${items.slice(0, -1).join(', ')} y ${items[items.length - 1]}`;
}

/** Exact ARS cents → editable pesos text: 4200000 → "42.000", 100099 → "1.000,99". */
export function centsToPesosInput(cents: number): string {
  const whole = Math.trunc(cents / 100);
  const fraction = Math.abs(cents % 100);
  return `${integer.format(whole)}${fraction ? `,${String(fraction).padStart(2, '0')}` : ''}`;
}

/**
 * Parses a pesos amount typed in es-AR style into integer ARS cents, or null when invalid.
 * Accepts "42000", "42.000", "$ 42.000" and "1.000,99"; dots are thousands separators, the comma marks centavos.
 */
export function pesosToCents(input: string): number | null {
  const text = input.replace(/\$/g, '').replace(/\s/g, '');
  const match = /^(\d{1,3}(?:\.\d{3})+|\d+)(?:,(\d{1,2}))?$/.exec(text);
  if (!match) return null;
  const pesos = Number(match[1]!.replace(/\./g, ''));
  const centavos = match[2] ? Number(match[2].padEnd(2, '0')) : 0;
  const cents = pesos * 100 + centavos;
  return Number.isSafeInteger(cents) ? cents : null;
}

/** Formats a byte count: 18400000 → "18,4 MB" (decimal units, as the 100 MB API limit). */
export function formatBytes(bytes: number): string {
  const fixed = (value: number, digits: number) =>
    new Intl.NumberFormat(LOCALE, { minimumFractionDigits: digits, maximumFractionDigits: digits }).format(value);
  if (bytes >= 1e9) return `${fixed(bytes / 1e9, 1)} GB`;
  if (bytes >= 1e6) return `${fixed(bytes / 1e6, 1)} MB`;
  if (bytes >= 1e3) return `${fixed(bytes / 1e3, 0)} KB`;
  return `${integer.format(bytes)} B`;
}
