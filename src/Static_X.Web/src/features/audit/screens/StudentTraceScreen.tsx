import { Link, useParams } from 'react-router-dom';
import { Badge, Button, EmptyState, PageHeader, Skeleton } from '@/components/ui';
import { formatDate, formatTime } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useStudentTrace } from '../api';
import { PAYMENT_EVENT_LABEL, paidUntil } from '../labels';
import { ChangesTable, PaymentAuditSummary } from '../components/PaymentAuditPanel';
import styles from '../components/Audit.module.css';

/** Trazabilidad de la cuota: original state, ordered transformations and current state of a student's fee. */
export function StudentTraceScreen() {
  usePageTitle('Trazabilidad de la cuota');
  const studentId = Number(useParams().id);
  const trace = useStudentTrace(studentId);
  const data = trace.data;
  const back = <Link to="/auditoria?tab=cobros">Volver a la auditoría</Link>;
  if (trace.isError) {
    return <>
      <PageHeader title="Trazabilidad de la cuota" actions={back} />
      <EmptyState title="No pudimos cargar la trazabilidad" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void trace.refetch()}>Probar de nuevo</Button>}>Puede que el alumno no exista en este gimnasio.</EmptyState>
    </>;
  }
  return <>
    <PageHeader title={data ? `Trazabilidad de la cuota de ${data.studentName}` : 'Trazabilidad de la cuota'}
      description={data?.isDeleted ? 'La ficha del alumno está dada de baja.' : undefined} actions={back} />
    {!data ? <Skeleton width="100%" height={240} /> : (
      <div className={styles.trace}>
        <section className="sx-card" aria-labelledby="trace-original">
          <div className="sx-card-head"><div><h2 id="trace-original">Estado original</h2></div></div>
          <div className={styles.cardBody}>
            <div className={styles.state}><span>Pagado hasta</span><strong>{paidUntil(data.originalPaidUntil)}</strong>
              {data.originalBeforeAudit ? <Badge tone="info">Anterior a la auditoría</Badge> : null}</div>
            <p className={styles.muted}>{data.originalBeforeAudit
              ? 'La cuota ya tenía pagos antes de que empezara la auditoría, así que este estado no tiene autor ni fecha.'
              : data.transformations.length > 0 ? 'El alumno no tenía pagos cuando empezó su historia auditada.' : 'El alumno todavía no tiene pagos.'}</p>
          </div>
        </section>
        <section className="sx-card" aria-labelledby="trace-steps">
          <div className="sx-card-head"><div><h2 id="trace-steps">Transformaciones</h2><p>Cada pago y cada anulación, en orden.</p></div></div>
          <div className={styles.cardBody}>
            {data.transformations.length === 0 ? <p className={styles.muted}>No hubo cambios desde que empezó la auditoría.</p> : (
              <ol className={styles.steps}>{data.transformations.map((step) => (
                <li key={step.id} className={styles.step}>
                  <div className={styles.stepHead}>
                    <Badge tone={step.event === 2 ? 'danger' : 'success'}>{PAYMENT_EVENT_LABEL[step.event]}</Badge>
                    <span className="sx-num">{formatDate(step.occurredAt)} {formatTime(step.occurredAt)}</span>
                    <span className={styles.muted}>por {step.actorName}{step.ipAddress ? ` · ${step.ipAddress}` : ''}</span>
                  </div>
                  <PaymentAuditSummary item={step} />
                  <details><summary>Campos modificados</summary><ChangesTable item={step} /></details>
                </li>
              ))}</ol>
            )}
          </div>
        </section>
        <section className="sx-card" aria-labelledby="trace-current">
          <div className="sx-card-head"><div><h2 id="trace-current">Estado actual</h2></div></div>
          <div className={styles.cardBody}>
            <div className={styles.state}><span>Pagado hasta</span><strong>{paidUntil(data.currentPaidUntil)}</strong>
              <span className={styles.muted}>{data.validPayments} {data.validPayments === 1 ? 'pago válido' : 'pagos válidos'}</span></div>
          </div>
        </section>
      </div>
    )}
  </>;
}
