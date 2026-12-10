import type { BadgeTone } from '@/components/ui/Badge';
import type { ImportStatus } from './api';

/** Spanish label and tone for each import row status (English machine values stay in the API layer). */
export const IMPORT_STATUS: Record<ImportStatus, { label: string; tone: BadgeTone }> = {
  Ready: { label: 'Listo para importar', tone: 'success' },
  Created: { label: 'Importado', tone: 'success' },
  AlreadyExists: { label: 'Ya tiene ficha', tone: 'neutral' },
  DuplicateInFile: { label: 'Correo repetido en el archivo', tone: 'warning' },
  InvalidName: { label: 'Falta el nombre o el apellido', tone: 'warning' },
  InvalidEmail: { label: 'Correo no válido', tone: 'warning' },
};

const percent = new Intl.NumberFormat('es-AR', { maximumFractionDigits: 2, useGrouping: false });

/** Basis points → editable percent text: 750 → "7,5". */
export const basisPointsToInput = (basisPoints: number) => percent.format(basisPoints / 100);

/** Basis points → prose percent: 1000 → "10 %". */
export const formatBasisPoints = (basisPoints: number) => `${percent.format(basisPoints / 100)} %`;

/** Parses "10", "7,5" or "7.25" (0 to 99,99) into basis points, or null when invalid. */
export function percentToBasisPoints(input: string): number | null {
  const match = /^(\d{1,2})(?:[.,](\d{1,2}))?$/.exec(input.replace(/%/g, '').trim());
  if (!match) return null;
  return Number(match[1]) * 100 + (match[2] ? Number(match[2].padEnd(2, '0')) : 0);
}

/** Mirrors the API phone rule: 7–15 digits, optional leading +, and spaces, parentheses, hyphens or dots. */
export const isValidPhone = (phone: string) => {
  const digits = phone.replace(/\D/g, '').length;
  return /^\+?[\d ().-]+$/.test(phone) && digits >= 7 && digits <= 15;
};

export const isValidEmail = (email: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email);
