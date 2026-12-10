import { useId, useState } from 'react';
import { Button, Modal, useToast } from '@/components/ui';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { formatMoney } from '@/lib/format';
import { usePaymentMutations } from '../api';
import styles from './Payments.module.css';

export interface VoidTarget { studentId: number; paymentId: number; studentName: string; amountCents: number }

/** Irreversible action: question, effects, required reason and the verb on the button (GymAdmin only). */
export function VoidPaymentModal({ target, onClose }: { target: VoidTarget | null; onClose: () => void }) {
  const toast = useToast();
  const { voidPayment } = usePaymentMutations();
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [lastTarget, setLastTarget] = useState(target);
  const fieldId = useId();
  if (target !== lastTarget) { setLastTarget(target); setReason(''); setError(null); }
  const busy = voidPayment.isPending;

  const submit = async () => {
    if (!target) return;
    const trimmed = reason.trim();
    if (!trimmed) { setError('Contá por qué lo anulás. Por ejemplo: Cargado dos veces por error'); return; }
    try {
      await voidPayment.mutateAsync({ studentId: target.studentId, paymentId: target.paymentId, reason: trimmed });
      onClose();
      toast({ tone: 'info', title: `Anulaste el pago N° ${target.paymentId}`,
        description: `Queda en el historial de ${target.studentName}, tachado y con el motivo. La cuota vuelve al pago válido anterior.` });
    } catch (caught) {
      if (isAbort(caught)) return;
      setError(caught instanceof ApiError && caught.status === 409
        ? 'Solo se puede anular el último pago válido del alumno. Si hay uno más nuevo, anulá ese primero.'
        : caught instanceof ApiError && caught.status === 404 ? 'No encontramos este pago. Puede que ya esté anulado.' : errorMessage(caught));
    }
  };

  return (
    <Modal open={target !== null} onClose={onClose} busy={busy} title={target ? `¿Anular el pago N° ${target.paymentId}?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="danger" onClick={() => void submit()} loading={busy}>{busy ? 'Anulando…' : 'Anular pago'}</Button>
      </>}>
      {target ? (
        <div className={styles.stackGap}>
          <ul className={styles.effects}>
            <li>El pago de {formatMoney(target.amountCents)} de {target.studentName} queda en el historial, tachado y con el motivo.</li>
            <li>La cuota vuelve a la cobertura del pago válido anterior. Si no hay otro, queda Sin pagos.</li>
            <li>No se puede deshacer: si fue un error, registrá el pago de nuevo.</li>
          </ul>
          <div>
            <label className="sx-label" htmlFor={fieldId}>Motivo</label>
            <textarea id={fieldId} className={`sx-input ${styles.textarea}${error ? ' is-error' : ''}`} maxLength={500} value={reason}
              aria-invalid={error ? true : undefined} aria-describedby={error ? `${fieldId}-error` : `${fieldId}-hint`}
              onChange={(event) => { setReason(event.target.value); setError(null); }} />
            {error ? <p className="sx-error-text" id={`${fieldId}-error`} role="alert">{error}</p>
              : <p className="sx-hint" id={`${fieldId}-hint`}>Lo ve solo la administración. Hasta 500 caracteres.</p>}
          </div>
        </div>
      ) : null}
    </Modal>
  );
}
