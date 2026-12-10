import { addDays, BUSINESS_TIME_ZONE, businessToday } from '@/lib/dates';

/* Class instants travel as UTC; the gym agenda is laid out in the Buenos Aires business calendar. */

const offsetFormat = new Intl.DateTimeFormat('en-US', { timeZone: BUSINESS_TIME_ZONE, timeZoneName: 'longOffset' });
const clockFormat = new Intl.DateTimeFormat('en-GB', { timeZone: BUSINESS_TIME_ZONE, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });

const SHORT_DAYS = ['Dom', 'Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb'];
const LONG_DAYS = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'];

/** Numeric UTC offset ("-03:00") of the business time zone at a given instant. */
export function businessOffset(at: Date): string {
  const name = offsetFormat.formatToParts(at).find((part) => part.type === 'timeZoneName')?.value ?? '';
  const match = /GMT([+-]\d{2}):?(\d{2})?/.exec(name);
  return match ? `${match[1]}:${match[2] ?? '00'}` : '+00:00';
}

/** Explicit-offset ISO timestamp with seconds for a business date and "HH:mm" clock, as the API requires. */
export function businessInstant(date: string, clock: string): string {
  const probe = new Date(`${date}T12:00:00Z`);
  return `${date}T${clock}:00${businessOffset(probe)}`;
}

/** Business date (yyyy-MM-dd) of a UTC instant. */
export const businessDateOf = (instant: string | Date) => businessToday(typeof instant === 'string' ? new Date(instant) : instant);

/** 24-hour business clock time of a UTC instant: "19:00". */
export const businessClock = (instant: string) => clockFormat.format(new Date(instant));

/** Minutes after business midnight of a UTC instant. */
export function businessMinutes(instant: string): number {
  const [hours, minutes] = businessClock(instant).split(':').map(Number);
  return (hours ?? 0) * 60 + (minutes ?? 0);
}

const weekday = (date: string) => new Date(`${date}T12:00:00Z`).getUTCDay();

/** Monday of the week that contains `date`. */
export const mondayOf = (date: string) => addDays(date, -((weekday(date) + 6) % 7));

/** "Lun", "Mar"… for a business date. */
export const shortDay = (date: string) => SHORT_DAYS[weekday(date)] ?? '';

/** "Jueves" for a business date. */
export const longDay = (date: string) => LONG_DAYS[weekday(date)] ?? '';

/** Day of month as a number. */
export const dayNumber = (date: string) => Number(date.slice(8, 10));

/** "3/12" for a business date. */
export const dayMonth = (date: string) => `${dayNumber(date)}/${date.slice(5, 7)}`;

/** "30/11" with two digits for headings. */
export const dayMonthPadded = (date: string) => `${date.slice(8, 10)}/${date.slice(5, 7)}`;

/** Agenda query window from `from` (inclusive business midnight) spanning `days` days, URL-encoded (`+` as %2B). */
export function agendaWindow(from: string, days: number): string {
  const start = businessInstant(from, '00:00');
  const end = businessInstant(addDays(from, days), '00:00');
  return `from=${encodeURIComponent(start)}&to=${encodeURIComponent(end)}`;
}

/** "Hoy", "Mañana" or "Sáb 5" relative to today's business date. */
export function relativeDay(date: string, today: string = businessToday()): string {
  if (date === today) return 'Hoy';
  if (date === addDays(today, 1)) return 'Mañana';
  return `${shortDay(date)} ${dayNumber(date)}`;
}

/** Remaining time as "mm:ss" (or "h:mm:ss"), never negative. */
export function countdownLabel(milliseconds: number): string {
  const total = Math.max(0, Math.ceil(milliseconds / 1000));
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const seconds = total % 60;
  const mm = String(minutes).padStart(2, '0');
  const ss = String(seconds).padStart(2, '0');
  return hours > 0 ? `${hours}:${mm}:${ss}` : `${mm}:${ss}`;
}

/** Series tone for a class name: the first three names of the period get chart-1..3, the rest share chart-other. */
export function seriesIndex(name: string, names: string[]): 0 | 1 | 2 | 3 {
  const index = names.indexOf(name);
  return index >= 0 && index < 3 ? (index as 0 | 1 | 2) : 3;
}
