import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Badge, Breadcrumbs, Button, DataTable, EmptyState, MetricCard, Person, Skeleton, type DataTableColumn } from '@/components/ui';
import { usePageTitle } from '@/lib/usePageTitle';
import { AUDIT_PAGE_SIZE, useStudentTrace, type PaymentAuditItem } from '../api';
import { PAYMENT_EVENT_LABEL, paidUntil } from '../labels';
import { ChangesModal, PAYMENT_EVENT_TONE, PaymentAuditSummary, When } from '../components/PaymentAuditPanel';
import styles from '../components/Audit.module.css';

/** Trazabilidad de la cuota: original state, ordered transformations and current state of a student's fee. */
export function StudentTraceScreen() {
  usePageTitle('Trazabilidad de la cuota');
  const studentId = Number(useParams().id);
  const trace = useStudentTrace(studentId);
  const [detail, setDetail] = useState<PaymentAuditItem | null>(null);
  const [page, setPage] = useState(1);
  const data = trace.data;
  // The endpoint returns the whole history, so the table is paged here.
  const total = data?.transformations.length ?? 0;
  const currentPage = Math.min(page, Math.max(1, Math.ceil(total / AUDIT_PAGE_SIZE)));
  const crumbs = <Breadcrumbs items={[{ label: 'Auditoría', to: '/auditoria?tab=cobros' }, { label: data?.studentName ?? 'Trazabilidad' }]} />;
  if (trace.isError) {
    return <>
      {crumbs}
      <EmptyState title="No pudimos cargar la trazabilidad" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void trace.refetch()}>Probar de nuevo</Button>}>Puede que el alumno no exista en este gimnasio.</EmptyState>
    </>;
  }
  const columns: DataTableColumn<PaymentAuditItem>[] = [
    { key: 'order', header: 'N°', width: '56px', cell: (item) => <span className={`sx-num ${styles.secondary}`}>{(data?.transformations.indexOf(item) ?? 0) + 1}</span> },
    { key: 'when', header: 'Fecha', width: '110px', cell: (item) => <When value={item.occurredAt} /> },
    { key: 'event', header: 'Transformación', width: '170px', cell: (item) => <Badge tone={PAYMENT_EVENT_TONE[item.event] ?? 'neutral'}>{PAYMENT_EVENT_LABEL[item.event]}</Badge> },
    { key: 'change', header: 'Pagado hasta / importe', width: '230px', cell: (item) => <PaymentAuditSummary item={item} /> },
    { key: 'user', header: 'Usuario', cell: (item) => <Person name={item.actorName} /> },
    { key: 'reason', header: 'Motivo', cell: (item) => item.detail ? <span className={styles.wrap}>{item.detail}</span> : <span className={styles.secondary}>—</span> },
  ];
  return <>
    {crumbs}
    <div className={styles.trace}>
      <div className={styles.head}><div className="sx-page-head"><div><h1>Trazabilidad de la cuota</h1></div></div>
        {data?.isDeleted ? <Badge tone="warning">Ficha dada de baja</Badge> : null}</div>
      <section className={styles.g3} aria-label="Estados de la cuota">
        <MetricCard label="Estado original" icon="calendar" value={data ? paidUntil(data.originalPaidUntil) : <Skeleton width={120} height={28} />}
          context={data ? <small>{data.originalBeforeAudit ? 'Anterior a la auditoría: sin autor ni fecha' : data.transformations.length > 0 ? 'Sin pagos al empezar la auditoría' : 'Todavía no tiene pagos'}</small> : undefined} />
        <MetricCard label="Transformaciones" icon="refresh" value={data ? data.transformations.length : <Skeleton width={60} height={28} />}
          context={<small>pagos y anulaciones registrados</small>} />
        <MetricCard brand label="Estado actual" icon="success" value={data ? paidUntil(data.currentPaidUntil) : <Skeleton width={120} height={28} />}
          context={data ? <small>{data.validPayments === 1 ? '1 pago válido' : `${data.validPayments} pagos válidos`}</small> : undefined} />
      </section>
      <DataTable label="Transformaciones" columns={columns} rows={data?.transformations.slice((currentPage - 1) * AUDIT_PAGE_SIZE, currentPage * AUDIT_PAGE_SIZE)} rowKey={(item) => item.id} skeletonRows={3}
        heading={<div><h2>Transformaciones</h2><p>Cada pago y cada anulación, en orden.</p></div>}
        rowActions={(item) => [{ label: 'Ver detalle', icon: 'eye', onSelect: () => setDetail(item) }]}
        actionsLabel={(item) => `Acciones del registro ${item.id}`}
        empty={<EmptyState title="Sin transformaciones">No hubo pagos ni anulaciones desde que empezó la auditoría.</EmptyState>}
        pagination={data ? { page: currentPage, pageSize: AUDIT_PAGE_SIZE, totalCount: total, noun: total === 1 ? 'transformación' : 'transformaciones', onPageChange: setPage } : null} />
    </div>
    <ChangesModal item={detail} onClose={() => setDetail(null)} />
  </>;
}
