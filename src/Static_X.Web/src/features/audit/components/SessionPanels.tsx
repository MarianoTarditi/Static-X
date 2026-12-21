import { Badge, Button, DataTable, EmptyState, type DataTableColumn } from '@/components/ui';
import type { MenuAction } from '@/components/ui/Menu';
import { formatDate, formatTime } from '@/lib/format';
import { useAuditEvents, useAuditSessions, type AuditFilters, type AuditScope, type SessionEventItem, type SessionItem } from '../api';
import { FAILURE_REASON_LABEL, SESSION_EVENT_LABEL, SESSION_STATUS, duration } from '../labels';
import { AuditFilterBar } from './AuditFilters';
import styles from './Audit.module.css';

const PAGE_SIZE = 20;
const when = (value: string) => `${formatDate(value)} ${formatTime(value)}`;

function Origin({ ip, device }: { ip: string | null; device: string | null }) {
  return <span className={styles.stack}><span className="sx-num">{ip ?? '—'}</span><span className={`${styles.small} ${styles.muted}`}>{device ?? ''}</span></span>;
}

function LoadError({ onRetry }: { onRetry: () => void }) {
  return <EmptyState title="No pudimos cargar la auditoría" art="error" role="alert"
    action={<Button icon="refresh" onClick={onRetry}>Probar de nuevo</Button>}>Revisá el período y los filtros, y probá de nuevo.</EmptyState>;
}

/** "Sesiones" tab: one row per session started in the period, with its state, duration and origin. */
export function SessionsPanel({ scope, filters, onChange, onShowEvents }: {
  scope: AuditScope; filters: AuditFilters; onChange: (next: AuditFilters) => void; onShowEvents: (email: string) => void;
}) {
  const report = useAuditSessions(scope, filters, PAGE_SIZE);
  const columns: DataTableColumn<SessionItem>[] = [
    { key: 'user', header: 'Usuario', cell: (row) => row.email },
    { key: 'start', header: 'Inicio', width: '150px', cell: (row) => <span className="sx-num">{when(row.startedAt)}</span> },
    { key: 'state', header: 'Estado', width: '250px', cell: (row) => {
      const status = SESSION_STATUS[row.status] ?? { label: row.status, tone: 'neutral' as const };
      return <span className={styles.stack}><Badge tone={status.tone}>{status.label}</Badge>
        {row.endedAt ? <span className={`${styles.small} ${styles.muted}`}>{when(row.endedAt)}</span> : null}</span>;
    } },
    { key: 'duration', header: 'Duración', width: '110px', cell: (row) => <span className="sx-num">{duration(row.durationMinutes)}</span> },
    { key: 'origin', header: 'IP y dispositivo', width: '190px', cell: (row) => <Origin ip={row.ipAddress} device={row.device} /> },
  ];
  const actions = (row: SessionItem): MenuAction[] => [{ label: 'Ver eventos del usuario', icon: 'clock', onSelect: () => onShowEvents(row.email) }];
  const data = report.data;
  return (
    <DataTable label="Sesiones" columns={columns} rows={data?.items} rowKey={(row) => row.sessionId} rowActions={actions}
      actionsLabel={(row) => `Acciones de la sesión de ${row.email}`}
      heading={<div><h2>Sesiones</h2><p>{data ? `Iniciadas del ${formatDate(data.from)} al ${formatDate(data.to)}.` : 'Últimos 30 días.'}</p></div>}
      toolbar={<AuditFilterBar filters={filters} onChange={onChange} />}
      error={report.isError ? <LoadError onRetry={() => void report.refetch()} /> : undefined}
      empty={<EmptyState title="Sin sesiones" art="search">No hay sesiones iniciadas con esos filtros.</EmptyState>}
      pagination={data ? { page: filters.page, pageSize: PAGE_SIZE, totalCount: data.totalCount, noun: data.totalCount === 1 ? 'sesión' : 'sesiones',
        onPageChange: (page) => onChange({ ...filters, page }) } : null} />
  );
}

/** "Eventos" tab: the full session log, including failed sign-ins with their stored reason. */
export function EventsPanel({ scope, filters, onChange }: { scope: AuditScope; filters: AuditFilters; onChange: (next: AuditFilters) => void }) {
  const report = useAuditEvents(scope, filters, PAGE_SIZE);
  const columns: DataTableColumn<SessionEventItem>[] = [
    { key: 'when', header: 'Fecha y hora', width: '150px', cell: (row) => <span className="sx-num">{when(row.occurredAt)}</span> },
    { key: 'event', header: 'Evento', width: '210px', cell: (row) => <Badge tone={row.event === 2 ? 'danger' : row.event === 1 ? 'success' : row.event === 9 ? 'warning' : 'neutral'}>
      {SESSION_EVENT_LABEL[row.event] ?? 'Evento'}</Badge> },
    { key: 'user', header: 'Usuario', cell: (row) => row.email || <span className={styles.muted}>—</span> },
    { key: 'detail', header: 'Detalle', cell: (row) => row.failureReason ? FAILURE_REASON_LABEL[row.failureReason] ?? 'Rechazado'
      : row.administratorEmail ? `Por ${row.administratorEmail}` : <span className={styles.muted}>—</span> },
    { key: 'origin', header: 'IP y dispositivo', width: '190px', cell: (row) => <Origin ip={row.ipAddress} device={row.device} /> },
  ];
  const data = report.data;
  return (
    <DataTable label="Eventos de sesión" columns={columns} rows={data?.items} rowKey={(row) => row.id}
      heading={<div><h2>Eventos</h2><p>{data ? `Del ${formatDate(data.from)} al ${formatDate(data.to)}.` : 'Últimos 30 días.'}</p></div>}
      toolbar={<AuditFilterBar filters={filters} onChange={onChange} events={SESSION_EVENT_LABEL} />}
      error={report.isError ? <LoadError onRetry={() => void report.refetch()} /> : undefined}
      empty={<EmptyState title="Sin eventos" art="search">No hay eventos con esos filtros.</EmptyState>}
      pagination={data ? { page: filters.page, pageSize: PAGE_SIZE, totalCount: data.totalCount, noun: data.totalCount === 1 ? 'evento' : 'eventos',
        onPageChange: (page) => onChange({ ...filters, page }) } : null} />
  );
}
