import { formatDate, formatMoney } from '@/lib/format';
import { addDays } from '@/lib/dates';

/** Spanish labels for the PaymentAuditEvent catalog. */
export const PAYMENT_EVENT_LABEL: Record<number, string> = {
  1: 'Pago registrado', 2: 'Pago anulado', 3: 'Cambio de tarifa', 4: 'Cierre de caja',
};

/** Spanish labels for the SessionAuditEvent catalog. */
export const SESSION_EVENT_LABEL: Record<number, string> = {
  1: 'Inicio de sesión', 2: 'Inicio fallido', 3: 'Cierre de sesión', 4: 'Cerró otra sesión', 5: 'Cerró las demás sesiones',
  6: 'Sesión reemplazada', 7: 'Cambio de contraseña', 8: 'Contraseña restablecida', 9: 'Bloqueo por administrador',
};

/** Spanish labels for the LoginFailureReason catalog; shown only in the audit, never to whoever failed. */
export const FAILURE_REASON_LABEL: Record<number, string> = {
  1: 'Email inexistente', 2: 'Cuenta bloqueada', 3: 'Contraseña incorrecta', 4: 'Bloqueo por intentos fallidos',
  5: 'Cuenta sin activar', 6: 'Dado de baja en el gimnasio', 7: 'Sin acceso a un gimnasio',
};

/** How a session ended, from the machine status of the sessions report. */
export const SESSION_STATUS: Record<string, { label: string; tone: 'success' | 'neutral' | 'warning' | 'danger' }> = {
  Active: { label: 'Activa', tone: 'success' },
  Logout: { label: 'Cerrada por el usuario', tone: 'neutral' },
  Revoked: { label: 'Cerrada desde otra sesión', tone: 'neutral' },
  OtherSessionsRevoked: { label: 'Cerrada con “cerrar las demás”', tone: 'neutral' },
  Replaced: { label: 'Reemplazada por un nuevo ingreso', tone: 'neutral' },
  PasswordChanged: { label: 'Cerrada por cambio de contraseña', tone: 'warning' },
  PasswordReset: { label: 'Cerrada por restablecer la contraseña', tone: 'warning' },
  Blocked: { label: 'Cerrada por un administrador', tone: 'danger' },
  Expired: { label: 'Vencida', tone: 'neutral' },
};

const METHOD_LABEL: Record<string, string> = { 1: 'Efectivo', 2: 'Transferencia', 3: 'Tarjeta' };

/** Spanish names of the audited fields of payments, tariffs and cash closings. */
const FIELD_LABEL: Record<string, string> = {
  sequence: 'N° de pago del alumno', paidOn: 'Fecha de pago', method: 'Medio', amountCents: 'Monto', coverageStart: 'Inicio del ciclo',
  extensionStart: 'Inicio del período', coverageEndExclusive: 'Pagado hasta', priceId: 'Tarifa', voidedAt: 'Anulado el', voidReason: 'Motivo de anulación',
  effectiveFrom: 'Vigente desde', businessDate: 'Día de caja', expectedCashCents: 'Efectivo esperado', countedCashCents: 'Efectivo contado',
  explanation: 'Explicación',
};

export const fieldLabel = (field: string) => FIELD_LABEL[field] ?? field;

/** Formats an audited value for people: money, dates and payment methods. */
export function fieldValue(field: string, value: string | null): string {
  if (value === null || value === '') return '—';
  if (field.endsWith('Cents')) return formatMoney(Number(value));
  if (field === 'method') return METHOD_LABEL[value] ?? value;
  if (field === 'coverageEndExclusive') return formatDate(addDays(value, -1));
  if (/^\d{4}-\d{2}-\d{2}/.test(value)) return formatDate(value);
  return value;
}

/** "Pagado hasta" from an exclusive coverage end: the student is covered until the day before. */
export const paidUntil = (exclusiveEnd: string | null) => (exclusiveEnd ? formatDate(addDays(exclusiveEnd, -1)) : 'Sin pagos');

/** Minutes as "2 h 15 min" or "45 min". */
export function duration(minutes: number): string {
  if (minutes < 60) return `${minutes} min`;
  const days = Math.floor(minutes / 1440);
  const hours = Math.floor((minutes % 1440) / 60);
  const rest = minutes % 60;
  return [days ? `${days} d` : '', hours ? `${hours} h` : '', !days && rest ? `${rest} min` : ''].filter(Boolean).join(' ');
}

export const amount = (cents: number | null) => (cents === null ? '—' : formatMoney(cents));
