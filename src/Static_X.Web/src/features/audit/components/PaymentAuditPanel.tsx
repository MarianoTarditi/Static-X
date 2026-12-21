import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Badge, Button, DataTable, EmptyState, Modal, type DataTableColumn } from '@/components/ui';
import type { MenuAction } from '@/components/ui/Menu';
import { formatDate, formatTime } from '@/lib/format';
import { usePaymentAudit, type AuditFilters, type PaymentAuditItem } from '../api';
import { PAYMENT_EVENT_LABEL, amount, fieldLabel, fieldValue, paidUntil } from '../labels';
import { AuditFilterBar, emptyFilters } from './AuditFilters';
import styles from './Audit.module.css';

const PAGE_SIZE = 20;
const TONE: Record<number, 'success' | 'danger' | 'info' | 'neutral'> = { 1: 'success', 2: 'danger', 3: 'info', 4: 'neutral' };

/** What changed in one record: coverage for payments and voids, the amount for tariffs and cash closings. */
export function PaymentAuditSummary({ item }: { item: PaymentAuditItem }) {
  if (item.event === 1 || item.event === 2) {
    return (
      <span className={styles.stack}>
        <span>{amount(item.amountCents)}{item.paymentId ? <span className={styles.muted}> · Pago N° {item.paymentId}</span> : null}</span>
        <span className={styles.small}><span className={styles.muted}>Pagado hasta </span><span className={styles.before}>{paidUntil(item.paidUntilBefore)}</span>
          {' → '}<span className={styles.after}>{paidUntil(item.paidUntilAfter)}</span></span>
        {item.detail ? <span className={`${styles.small} ${styles.muted}`}>Motivo: {item.detail}</span> : null}
      </span>
    );
  }
  const before = item.changes.find((c) => c.field === 'amountCents')?.before ?? null;
  return (
    <span className={styles.stack}>
      <span>{before !== null ? <><span className={styles.before}>{fieldValue('amountCents', before)}</span>{' → '}</> : null}
        <span className={styles.after}>{amount(item.amountCents)}</span></span>
      {item.event === 4 && item.detail ? <span className={`${styles.small} ${styles.muted}`}>{item.detail}</span> : null}
    </span>
  );
}

/** Field-by-field changes of one audit record: struck-through previous value and new value. */
export function ChangesTable({ item }: { item: PaymentAuditItem }) {
  if (item.changes.length === 0) return <p className={styles.muted}>Este registro no tiene cambios de campos.</p>;
  return (
    <table className={styles.changes}>
      <thead><tr><th scope="col">Campo</th><th scope="col">Antes</th><th scope="col">Después</th></tr></thead>
      <tbody>{item.changes.map((change) => (
        <tr key={change.field}><td>{fieldLabel(change.field)}</td>
          <td className={change.before !== null && change.after !== null ? styles.before : undefined}>{fieldValue(change.field, change.before)}</td>
          <td>{fieldValue(change.field, change.after)}</td></tr>
      ))}</tbody>
    </table>
  );
}

/** "Cobros" tab: every payment, void, tariff change and cash closing of the period, newest first. */
export function PaymentAuditPanel() {
  const [filters, setFilters] = useState<AuditFilters>(emptyFilters);
  const [detail, setDetail] = useState<PaymentAuditItem | null>(null);
  const navigate = useNavigate();
  const report = usePaymentAudit(filters, PAGE_SIZE);
  const columns: DataTableColumn<PaymentAuditItem>[] = [
    { key: 'when', header: 'Fecha y hora', width: '150px', cell: (item) => <span className="sx-num">{formatDate(item.occurredAt)} {formatTime(item.occurredAt)}</span> },
    { key: 'event', header: 'Evento', width: '160px', cell: (item) => <Badge tone={TONE[item.event] ?? 'neutral'}>{PAYMENT_EVENT_LABEL[item.event] ?? 'Evento'}</Badge> },
    { key: 'student', header: 'Alumno', width: '170px', cell: (item) => item.studentId
      ? <Link to={`/auditoria/alumnos/${item.studentId}`}>{item.studentName || `Alumno ${item.studentId}`}</Link>
      : <span className={styles.muted}>—</span> },
    { key: 'change', header: 'Cambio', width: '290px', cell: (item) => <PaymentAuditSummary item={item} /> },
    { key: 'user', header: 'Usuario', cell: (item) => item.actorName },
    { key: 'origin', header: 'Origen', width: '170px', cell: (item) => <span className={styles.stack}>
      <span className="sx-num">{item.ipAddress ?? '—'}</span><span className={`${styles.small} ${styles.muted}`}>{item.device ?? ''}</span></span> },
  ];
  const actions = (item: PaymentAuditItem): MenuAction[] => [
    { label: 'Ver detalle', icon: 'eye', onSelect: () => setDetail(item) },
    ...(item.studentId ? [{ label: 'Ver trazabilidad del alumno', icon: 'clock' as const, onSelect: () => navigate(`/auditoria/alumnos/${item.studentId}`) }] : []),
  ];
  const data = report.data;
  return <>
    <DataTable label="Auditoría de cobros" columns={columns} rows={data?.items} rowKey={(item) => item.id} rowActions={actions}
      actionsLabel={(item) => `Acciones del registro ${item.id}`}
      heading={<div><h2>Cobros</h2><p>{data ? `Del ${formatDate(data.from)} al ${formatDate(data.to)}.` : 'Últimos 30 días.'}</p></div>}
      toolbar={<AuditFilterBar filters={filters} onChange={setFilters} events={PAYMENT_EVENT_LABEL} student />}
      error={report.isError ? <EmptyState title="No pudimos cargar la auditoría" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void report.refetch()}>Probar de nuevo</Button>}>Revisá el período y los filtros, y probá de nuevo.</EmptyState> : undefined}
      empty={<EmptyState title="Sin movimientos" art="search">No hay cobros auditados con esos filtros.</EmptyState>}
      pagination={data ? { page: filters.page, pageSize: PAGE_SIZE, totalCount: data.totalCount, noun: data.totalCount === 1 ? 'registro' : 'registros',
        onPageChange: (page) => setFilters({ ...filters, page }) } : null} />
    <Modal open={detail !== null} onClose={() => setDetail(null)} title={detail ? `${PAYMENT_EVENT_LABEL[detail.event]} · ${formatDate(detail.occurredAt)} ${formatTime(detail.occurredAt)}` : ''}>
      {detail ? <div className={styles.trace}>
        <p className={styles.muted}>{detail.actorName}{detail.studentName ? ` · ${detail.studentName}` : ''}{detail.ipAddress ? ` · ${detail.ipAddress}` : ''}</p>
        <ChangesTable item={detail} />
      </div> : null}
    </Modal>
  </>;
}
