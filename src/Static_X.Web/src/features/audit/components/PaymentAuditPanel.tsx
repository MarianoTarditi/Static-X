import { useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Badge, Button, DataTable, EmptyState, Modal, Person, type DataTableColumn } from '@/components/ui';
import type { MenuAction } from '@/components/ui/Menu';
import { formatDate, formatTime } from '@/lib/format';
import { usePaymentAudit, type AuditFilters, type PaymentAuditItem } from '../api';
import { PAYMENT_EVENT_LABEL, amount, fieldLabel, fieldValue, paidUntil } from '../labels';
import { AuditFilterBar, emptyFilters } from './AuditFilters';
import styles from './Audit.module.css';

const PAGE_SIZE = 20;
export const PAYMENT_EVENT_TONE: Record<number, 'success' | 'danger' | 'info' | 'neutral'> = { 1: 'success', 2: 'danger', 3: 'info', 4: 'neutral' };

/** Date on the first line and time below, as in the other tables. */
export function When({ value }: { value: string }) {
  return <span className={styles.stack}><span className="sx-num">{formatDate(value)}</span><span className={`sx-num ${styles.secondary}`}>{formatTime(value)}</span></span>;
}

/** What changed in one record: coverage for payments and voids, the amount for tariffs and cash closings. */
export function PaymentAuditSummary({ item }: { item: PaymentAuditItem }) {
  if (item.event === 1 || item.event === 2) {
    return (
      <span className={styles.stack}>
        <span><span className={styles.before}>{paidUntil(item.paidUntilBefore)}</span>{' → '}<span className={styles.strong}>{paidUntil(item.paidUntilAfter)}</span></span>
        <span className={styles.secondary}>{amount(item.amountCents)}{item.paymentId ? ` · Pago N° ${item.paymentId}` : ''}</span>
      </span>
    );
  }
  const before = item.changes.find((c) => c.field === 'amountCents')?.before ?? null;
  return (
    <span className={styles.stack}>
      <span>{before !== null ? <><span className={styles.before}>{fieldValue('amountCents', before)}</span>{' → '}</> : null}
        <span className={styles.strong}>{amount(item.amountCents)}</span></span>
      <span className={styles.secondary}>{item.event === 3 ? 'Tarifa general' : 'Efectivo contado'}</span>
    </span>
  );
}

/** Field-by-field changes of one audit record: struck-through previous value and new value. */
export function ChangesTable({ item }: { item: PaymentAuditItem }) {
  if (item.changes.length === 0) return <p className={styles.meta}>Este registro no tiene cambios de campos.</p>;
  return (
    <div className="sx-table-wrap">
      <table className="sx-table">
        <thead><tr><th scope="col">Campo</th><th scope="col">Antes</th><th scope="col">Después</th></tr></thead>
        <tbody>{item.changes.map((change) => (
          <tr key={change.field}><td>{fieldLabel(change.field)}</td>
            <td className={change.before !== null && change.after !== null ? styles.before : undefined}>{fieldValue(change.field, change.before)}</td>
            <td className={styles.strong}>{fieldValue(change.field, change.after)}</td></tr>
        ))}</tbody>
      </table>
    </div>
  );
}

/** Modal with the who, when, where and field changes of one record. */
export function ChangesModal({ item, onClose }: { item: PaymentAuditItem | null; onClose: () => void }) {
  return (
    <Modal open={item !== null} onClose={onClose} title={item ? PAYMENT_EVENT_LABEL[item.event] ?? 'Registro' : ''}>
      {item ? <>
        <p className={styles.meta}>{formatDate(item.occurredAt)} {formatTime(item.occurredAt)} · {item.actorName}
          {item.studentName ? ` · ${item.studentName}` : ''}{item.ipAddress ? ` · ${item.ipAddress}` : ''}{item.device ? ` (${item.device})` : ''}
          {item.detail ? <><br />{item.event === 2 ? 'Motivo' : 'Explicación'}: {item.detail}</> : null}</p>
        <ChangesTable item={item} />
      </> : null}
    </Modal>
  );
}

/** "Cobros" tab: every payment, void, tariff change and cash closing of the period, newest first. */
export function PaymentAuditPanel({ heading }: { heading: ReactNode }) {
  const [filters, setFilters] = useState<AuditFilters>(emptyFilters);
  const [detail, setDetail] = useState<PaymentAuditItem | null>(null);
  const navigate = useNavigate();
  const report = usePaymentAudit(filters, PAGE_SIZE);
  const columns: DataTableColumn<PaymentAuditItem>[] = [
    { key: 'when', header: 'Fecha', width: '110px', cell: (item) => <When value={item.occurredAt} /> },
    { key: 'event', header: 'Evento', width: '170px', cell: (item) => <span className={styles.stack}>
      <Badge tone={PAYMENT_EVENT_TONE[item.event] ?? 'neutral'}>{PAYMENT_EVENT_LABEL[item.event] ?? 'Evento'}</Badge>
      {item.event === 2 && item.detail ? <span className={`${styles.secondary} ${styles.clip}`} title={item.detail}>Motivo: {item.detail}</span> : null}</span> },
    { key: 'student', header: 'Alumno', cell: (item) => item.studentId
      ? <Link className={styles.link} to={`/auditoria/alumnos/${item.studentId}`}>{item.studentName || `Alumno ${item.studentId}`}</Link>
      : <span className={styles.secondary}>—</span> },
    { key: 'change', header: 'Pagado hasta / importe', width: '230px', cell: (item) => <PaymentAuditSummary item={item} /> },
    { key: 'user', header: 'Usuario', cell: (item) => <Person name={item.actorName} /> },
    { key: 'origin', header: 'Origen', width: '150px', cell: (item) => <span className={styles.stack}>
      <span className="sx-num">{item.ipAddress ?? '—'}</span><span className={styles.secondary}>{item.device ?? ''}</span></span> },
  ];
  const actions = (item: PaymentAuditItem): MenuAction[] => [
    { label: 'Ver detalle', icon: 'eye', onSelect: () => setDetail(item) },
    ...(item.studentId ? [{ label: 'Ver trazabilidad del alumno', icon: 'clock' as const, onSelect: () => navigate(`/auditoria/alumnos/${item.studentId}`) }] : []),
  ];
  const data = report.data;
  return <>
    <DataTable label="Auditoría de cobros" columns={columns} rows={data?.items} rowKey={(item) => item.id} rowActions={actions} skeletonRows={6}
      actionsLabel={(item) => `Acciones del registro ${item.id}`} heading={heading}
      toolbar={<AuditFilterBar filters={filters} onChange={setFilters} events={PAYMENT_EVENT_LABEL} student period={data} />}
      error={report.isError ? <EmptyState title="No pudimos cargar la auditoría" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void report.refetch()}>Probar de nuevo</Button>}>Revisá el período y los filtros, y probá de nuevo.</EmptyState> : undefined}
      empty={<EmptyState title="Sin movimientos" art="search">No hay cobros auditados con esos filtros.</EmptyState>}
      pagination={data ? { page: filters.page, pageSize: PAGE_SIZE, totalCount: data.totalCount, noun: data.totalCount === 1 ? 'registro' : 'registros',
        onPageChange: (page) => setFilters({ ...filters, page }) } : null} />
    <ChangesModal item={detail} onClose={() => setDetail(null)} />
  </>;
}
