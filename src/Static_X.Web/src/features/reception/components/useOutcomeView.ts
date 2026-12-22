import { FeeStatus } from '@/components/ui/Badge';
import { latestValid, useStudentHistory } from '@/features/payments/api';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { fullName, useStudent } from '@/features/students/api';
import { businessToday } from '@/lib/dates';
import { formatDate } from '@/lib/format';
import { isAdmittedReason, type ReceptionReason } from '../api';
import { coverageHeadline, type CoverageHeadline } from '../labels';
import type { AttemptOutcome } from './useAttemptFlow';

const STATUS: Partial<Record<ReceptionReason, FeeStatus>> = {
  PaidCoverage: FeeStatus.Current,
  CoverageExpiringSoon: FeeStatus.ExpiringSoon,
  CoverageExpired: FeeStatus.Expired,
  NoPayment: FeeStatus.NoPayments,
};
const FALLBACK: Partial<Record<ReceptionReason, string>> = {
  PaidCoverage: 'Al día', CoverageExpiringSoon: 'Por vencer', CoverageExpired: 'Vencida', NoPayment: 'Sin pagos',
};

export interface OutcomeView { name: string | null; headline: CoverageHeadline; verdict: string; admitted: boolean; studentId: number }

/**
 * Presents a recorded decision: the server reason decides admission and the cuota word; the ficha and its ledger
 * (read-only, the ledger needs Payments:View) only add the name and the covered days.
 */
export function useOutcomeView(outcome: AttemptOutcome | null): OutcomeView | null {
  const studentId = outcome?.receipt.studentId ?? 0;
  const { can } = useCan();
  const student = useStudent(studentId);
  const history = useStudentHistory(studentId, studentId > 0 && can(Module.Payments, Action.View));
  if (!outcome) return null;
  const { reason, admitted } = outcome.receipt;
  const latest = history.data ? latestValid(history.data.pages.flat()) : null;
  const end = latest?.coverageEndExclusive ?? null;
  const today = businessToday();
  const status = STATUS[reason];
  let headline: CoverageHeadline;
  if (status !== undefined) {
    headline = status === FeeStatus.NoPayments || end
      ? coverageHeadline(status, status === FeeStatus.NoPayments ? null : end, today)
      : { tone: 'bad', title: FALLBACK[reason] ?? '', detail: '', days: null };
  } else if (reason === 'CoverageNotStarted') {
    headline = { tone: 'bad', title: 'Cuota sin empezar', detail: latest ? `La cobertura empieza el ${formatDate(latest.coverageStart)}.` : 'La cobertura todavía no empezó.', days: null };
  } else if (reason === 'InactiveStudent') {
    headline = { tone: 'bad', title: 'Ficha inactiva', detail: 'La ficha está desactivada. Revisala en Alumnos.', days: null };
  } else {
    headline = { tone: 'ok', title: 'Ingreso registrado', detail: '', days: null };
  }
  // The recorded decision always wins over the ledger-derived tone.
  if (admitted) headline = { ...headline, tone: reason === 'CoverageExpiringSoon' ? 'warn' : 'ok' };
  else headline = { ...headline, tone: 'bad' };
  const name = outcome.name ?? (student.data ? fullName(student.data) : null);
  return {
    name, headline, admitted: isAdmittedReason(reason), studentId,
    verdict: admitted ? (outcome.payment ? 'Pago registrado' : 'Adelante') : 'No pasa',
  };
}
