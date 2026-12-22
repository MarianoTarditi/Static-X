import { Badge, Button, Modal, Person } from '@/components/ui';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { isChargeableReason } from '../api';
import type { CoverageTone } from '../labels';
import { StudentSearch } from './StudentSearch';
import { useAttemptFlow } from './useAttemptFlow';
import { useOutcomeView } from './useOutcomeView';
import styles from './Reception.module.css';

export const TONE_BADGE: Record<CoverageTone, 'success' | 'warning' | 'danger'> = { ok: 'success', warn: 'warning', bad: 'danger' };

/** "Ingreso manual": pick a ficha, record the attempt and show the server's decision; denials can be charged here by staff who register payments. */
export function ManualEntryModal({ onClose }: { onClose: () => void }) {
  const flow = useAttemptFlow();
  const view = useOutcomeView(flow.outcome);
  const { can } = useCan();
  const chargeable = can(Module.Payments, Action.Create) && flow.outcome !== null && !flow.outcome.receipt.admitted && isChargeableReason(flow.outcome.receipt.reason);
  const name = view?.name ?? 'Alumno';

  return (
    <>
      <Modal open={!flow.charging} title="Ingreso manual" onClose={onClose} busy={flow.busy}
        description="Buscá la ficha y registrá el intento. El sistema decide con la cuota vigente y queda registrado."
        footer={view ? (
          <>
            <Button onClick={flow.reset} disabled={flow.busy}>Registrar otro</Button>
            {chargeable
              ? <Button variant="primary" icon="cash" loading={flow.busy} onClick={() => flow.startCharge(name)}>Cobrar cuota</Button>
              : <Button variant="primary" onClick={onClose}>Listo</Button>}
          </>
        ) : <Button onClick={onClose} disabled={flow.busy}>Cancelar</Button>}>
        {view ? (
          <div className={styles.outcome} data-tone={view.headline.tone} role="status">
            <div className={styles.outcomeHead}>
              <Person name={name} size="md" />
              <Badge tone={TONE_BADGE[view.headline.tone]}>{view.headline.title}</Badge>
            </div>
            <p className={styles.verdict}>{view.verdict}</p>
            {view.headline.detail ? <p className="sx-hint">{view.headline.detail}</p> : null}
          </div>
        ) : (
          <>
            <StudentSearch autoFocus busy={flow.busy} onPick={(student) => void flow.recordManual(student.id, student.name)} />
            {flow.failure === 'notFound' ? <p className={styles.err} role="alert">No encontramos esa ficha en este gimnasio.</p> : null}
          </>
        )}
      </Modal>
      {flow.charging ? <RegisterPaymentModal open student={flow.charging} onRegistered={flow.noteRegistered} onClose={() => void flow.finishCharge()} /> : null}
    </>
  );
}
