import { useRef, useState } from 'react';
import { useToast } from '@/components/ui';
import type { Payment } from '@/features/payments/api';
import type { PaymentStudent } from '@/features/payments/components/RegisterPaymentModal';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { isChargeableReason, useReceptionMutations, type ReceptionReceipt } from '../api';

/** A recorded decision; `payment` is set when the person paid at the door and a new attempt admitted them. */
export interface AttemptOutcome { receipt: ReceptionReceipt; payment: Payment | null; name: string | null }

export type FlowFailure = 'invalidPass' | 'notFound' | null;

/**
 * Manual and QR attempts plus the door charge: after a denial for no payment or expired coverage, staff register
 * the payment with the existing payment dialog; the new payment is linked to the denied attempt and a new attempt
 * is recorded, because the original decision never changes.
 */
export function useAttemptFlow() {
  const toast = useToast();
  const { recordAttempt, redeemPass, linkNewPayment } = useReceptionMutations();
  const [outcome, setOutcome] = useState<AttemptOutcome | null>(null);
  const [failure, setFailure] = useState<FlowFailure>(null);
  const [charging, setCharging] = useState<PaymentStudent | null>(null);
  const [settling, setSettling] = useState(false);
  const registeredRef = useRef<Payment | null>(null);

  const fail = (error: unknown, title: string) => {
    if (isAbort(error)) return;
    toast({ tone: 'danger', title, description: errorMessage(error) });
  };

  /** Clears a denied outcome after a charge whose result is unknown and warns staff to check the payment history. */
  const afterUncertainCharge = (error: unknown, title: string) => {
    if (isAbort(error)) return;
    setOutcome(null);
    toast({ tone: 'danger', title, description: 'Puede que el pago se haya registrado igual. Revisá los pagos del alumno antes de volver a cobrar y registrá el ingreso de nuevo.' });
  };

  const recordManual = async (studentId: number, name: string | null) => {
    setFailure(null);
    try {
      const receipt = await recordAttempt.mutateAsync(studentId);
      setOutcome({ receipt, payment: null, name });
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) { setOutcome(null); setFailure('notFound'); return; }
      fail(error, 'No pudimos registrar el ingreso');
    }
  };

  const redeem = async (pass: string) => {
    setFailure(null);
    try {
      const receipt = await redeemPass.mutateAsync(pass);
      setOutcome({ receipt, payment: null, name: null });
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) { setOutcome(null); setFailure('invalidPass'); return; }
      fail(error, 'No pudimos leer el pase');
    }
  };

  /** Remembers the payment the dialog confirmed so the door flow links exactly that one. */
  const noteRegistered = (payment: Payment) => { registeredRef.current = payment; };

  const startCharge = (name: string) => {
    registeredRef.current = null;
    if (outcome && isChargeableReason(outcome.receipt.reason)) setCharging({ id: outcome.receipt.studentId, name });
  };

  /** Runs when the payment dialog closes, whether or not a payment was registered. */
  const finishCharge = async () => {
    const registered = registeredRef.current;
    registeredRef.current = null;
    const current = outcome;
    setCharging(null);
    if (!current) return;
    setSettling(true);
    try {
      let link;
      try {
        if (!registered) {
          toast({ tone: 'info', title: 'No se registró un pago nuevo', description: 'El intento sigue sin ingreso. Podés cobrar de nuevo o volver al inicio.' });
          return;
        }
        link = await linkNewPayment.mutateAsync({ attempt: current.receipt, payment: registered });
      } catch (error) {
        // The payment may already exist: drop the denied outcome so staff cannot charge twice from it.
        afterUncertainCharge(error, 'No pudimos confirmar el pago');
        return;
      }
      if (!link.linked) {
        // The payment exists but cannot be attributed (for example, registered on another day); admission still applies.
        toast({ tone: 'warning', title: 'El pago no quedó vinculado al intento', description: 'Igual registramos un ingreso nuevo con la cuota actualizada.' });
      }
      const receipt = await recordAttempt.mutateAsync(current.receipt.studentId);
      setOutcome({ receipt, payment: link.payment, name: current.name });
    } catch (error) {
      afterUncertainCharge(error, 'No pudimos registrar el ingreso');
    } finally {
      setSettling(false);
    }
  };

  const reset = () => { setOutcome(null); setFailure(null); };

  return {
    outcome, failure, charging, reset, recordManual, redeem, startCharge, finishCharge, noteRegistered,
    busy: recordAttempt.isPending || redeemPass.isPending || settling,
  };
}
