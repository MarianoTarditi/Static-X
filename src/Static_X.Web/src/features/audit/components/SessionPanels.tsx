import type { ReactNode } from 'react';
import { Badge, Button, DataTable, EmptyState, Person, type DataTableColumn } from '@/components/ui';
import type { MenuAction } from '@/components/ui/Menu';
import { useAuditEvents, useAuditSessions, type AuditFilters, type AuditScope, type SessionEventItem, type SessionItem } from '../api';
import { FAILURE_REASON_LABEL, SESSION_EVENT_LABEL, SESSION_STATUS, duration } from '../labels';
import { AuditFilterBar } from './AuditFilters';
import { When } from './PaymentAuditPanel';
import styles from './Audit.module.css';

const PAGE_SIZE = 20;

function Origin({ ip, device }: { ip: string | null; device: string | null }) {
  return <span className={styles.stack}><span className="sx-num">{ip ?? '—'}</span><span className={styles.secondary}>{device ?? ''}</span></span>;
}

function LoadError({ onRetry }: { onRetry: () => void }) {
  return <EmptyState title="No pudimos cargar la auditoría" art="error" role="alert"
    action={<Button icon="refresh" onClick={onRetry}>Probar de nuevo</Button>}>Revisá el período y los filtros, y probá de nuevo.</EmptyState>;
}

const EVENT_TONE = (event: number) => (event === 2 ? 'danger' : event === 1 ? 'success' : event === 9 ? 'warning' : 'neutral');

/** "Sesiones" tab: one row per session started in the period, with its state, duration and origin. */
export function SessionsPanel({ scope, heading, filters, onChange, onShowEvents }: {
  scope: AuditScope; heading: ReactNode; filters: AuditFilters; onChange: (next: AuditFilters) => void; onShowEvents: (email: string) => void;
}) {
  const report = useAuditSessions(scope, filters, PAGE_SIZE);
  const columns: DataTableColumn<SessionItem>[] = [
    { key: 'user', header: 'Usuario', cell: (row) => <Person name={row.email} /> },
    { key: 'start', header: 'Inicio', width: '110px', cell: (row) => <When value={row.startedAt} /> },
    { key: 'state', header: 'Estado', width: '270px', cell: (row) => {
      const status = SESSION_STATUS[row.status] ?? { label: row.status, tone: 'neutral' as const };
      return <Badge tone={status.tone}>{status.label}</Badge>;
    } },
    { key: 'duration', header: 'Duración', width: '110px', cell: (row) => <span className="sx-num">{duration(row.durationMinutes)}</span> },
    { key: 'origin', header: 'IP y dispositivo', width: '170px', cell: (row) => <Origin ip={row.ipAddress} device={row.device} /> },
  ];
  const actions = (row: SessionItem): MenuAction[] => [{ label: 'Ver eventos del usuario', icon: 'clock', onSelect: () => onShowEvents(row.email) }];
  const data = report.data;
  return (
    <DataTable label="Sesiones" columns={columns} rows={data?.items} rowKey={(row) => row.sessionId} rowActions={actions} skeletonRows={6}
      actionsLabel={(row) => `Acciones de la sesión de ${row.email}`} heading={heading}
      toolbar={<AuditFilterBar filters={filters} onChange={onChange} period={data} />}
      error={report.isError ? <LoadError onRetry={() => void report.refetch()} /> : undefined}
      empty={<EmptyState title="Sin sesiones" art="search">No hay sesiones iniciadas con esos filtros.</EmptyState>}
      pagination={data ? { page: filters.page, pageSize: PAGE_SIZE, totalCount: data.totalCount, noun: data.totalCount === 1 ? 'sesión' : 'sesiones',
        onPageChange: (page) => onChange({ ...filters, page }) } : null} />
  );
}

/** "Eventos" tab: the full session log, including failed sign-ins with their stored reason. */
export function EventsPanel({ scope, heading, filters, onChange }: {
  scope: AuditScope; heading: ReactNode; filters: AuditFilters; onChange: (next: AuditFilters) => void;
}) {
  const report = useAuditEvents(scope, filters, PAGE_SIZE);
  const columns: DataTableColumn<SessionEventItem>[] = [
    { key: 'when', header: 'Fecha', width: '110px', cell: (row) => <When value={row.occurredAt} /> },
    { key: 'event', header: 'Evento', width: '220px', cell: (row) => <Badge tone={EVENT_TONE(row.event)}>{SESSION_EVENT_LABEL[row.event] ?? 'Evento'}</Badge> },
    { key: 'user', header: 'Usuario', cell: (row) => row.email ? <Person name={row.email} /> : <span className={styles.secondary}>—</span> },
    { key: 'detail', header: 'Detalle', width: '220px', cell: (row) => row.failureReason ? FAILURE_REASON_LABEL[row.failureReason] ?? 'Rechazado'
      : row.administratorEmail ? `Por ${row.administratorEmail}` : <span className={styles.secondary}>—</span> },
    { key: 'origin', header: 'IP y dispositivo', width: '170px', cell: (row) => <Origin ip={row.ipAddress} device={row.device} /> },
  ];
  const data = report.data;
  return (
    <DataTable label="Eventos de sesión" columns={columns} rows={data?.items} rowKey={(row) => row.id} heading={heading} skeletonRows={6}
      toolbar={<AuditFilterBar filters={filters} onChange={onChange} events={SESSION_EVENT_LABEL} period={data} />}
      error={report.isError ? <LoadError onRetry={() => void report.refetch()} /> : undefined}
      empty={<EmptyState title="Sin eventos" art="search">No hay eventos con esos filtros.</EmptyState>}
      pagination={data ? { page: filters.page, pageSize: PAGE_SIZE, totalCount: data.totalCount, noun: data.totalCount === 1 ? 'evento' : 'eventos',
        onPageChange: (page) => onChange({ ...filters, page }) } : null} />
  );
}
