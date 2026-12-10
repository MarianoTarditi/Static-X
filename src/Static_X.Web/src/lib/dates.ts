/** Business calendar helpers. The API uses America/Argentina/Buenos_Aires dates serialized as yyyy-MM-dd. */
export const BUSINESS_TIME_ZONE = 'America/Argentina/Buenos_Aires';

const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;
const DAY_MS = 86_400_000;

const isoParts = new Intl.DateTimeFormat('en-CA', { timeZone: BUSINESS_TIME_ZONE, year: 'numeric', month: '2-digit', day: '2-digit' });

/** Today's business date (yyyy-MM-dd) in Buenos Aires, regardless of the device time zone. */
export function businessToday(now: Date = new Date()): string {
  const parts = Object.fromEntries(isoParts.formatToParts(now).map((part) => [part.type, part.value]));
  return `${parts.year}-${parts.month}-${parts.day}`;
}

export const isIsoDate = (value: unknown): value is string => typeof value === 'string' && ISO_DATE.test(value) &&
  toUtc(value) !== null;

function toUtc(value: string): number | null {
  const match = ISO_DATE.exec(value);
  if (!match) return null;
  const time = Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
  const check = new Date(time);
  return check.getUTCMonth() === Number(match[2]) - 1 && check.getUTCDate() === Number(match[3]) ? time : null;
}

function fromUtc(time: number): string {
  const date = new Date(time);
  return `${date.getUTCFullYear()}-${String(date.getUTCMonth() + 1).padStart(2, '0')}-${String(date.getUTCDate()).padStart(2, '0')}`;
}

/** Adds whole calendar days to a yyyy-MM-dd date. */
export function addDays(value: string, days: number): string {
  const time = toUtc(value);
  if (time === null) throw new Error('Invalid date');
  return fromUtc(time + days * DAY_MS);
}

/** Whole calendar days from `from` to `to` (positive when `to` is later). */
export function daysBetween(from: string, to: string): number {
  const a = toUtc(from);
  const b = toUtc(to);
  if (a === null || b === null) throw new Error('Invalid date');
  return Math.round((b - a) / DAY_MS);
}

/** First day of the month that contains `value`, shifted by `offset` months. */
export function monthStart(value: string, offset = 0): string {
  const match = ISO_DATE.exec(value);
  if (!match) throw new Error('Invalid date');
  return fromUtc(Date.UTC(Number(match[1]), Number(match[2]) - 1 + offset, 1));
}

/** Last day of the month that contains `value`. */
export const monthEnd = (value: string) => addDays(monthStart(value, 1), -1);

const MONTHS = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
const WEEKDAYS = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'];

const monthIndex = (value: string) => Number(value.slice(5, 7)) - 1;

/** Spanish month name in lower case: "diciembre". */
export const monthName = (value: string) => MONTHS[monthIndex(value)] ?? '';

/** Capitalized month name: "Diciembre". */
export const monthTitle = (value: string) => { const name = monthName(value); return name.charAt(0).toLocaleUpperCase('es-AR') + name.slice(1); };

/** Three-letter chart label: "Dic". */
export const monthShort = (value: string) => monthTitle(value).slice(0, 3);

/** Long date for headings: "Jueves 3 de diciembre". */
export function longDate(value: string): string {
  const time = toUtc(value);
  if (time === null) return '';
  const date = new Date(time);
  return `${WEEKDAYS[date.getUTCDay()]} ${date.getUTCDate()} de ${MONTHS[date.getUTCMonth()]}`;
}
