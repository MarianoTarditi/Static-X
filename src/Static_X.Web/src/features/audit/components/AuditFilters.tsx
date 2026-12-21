import { useId } from 'react';
import { SearchField, Select } from '@/components/ui';
import type { AuditFilters } from '../api';
import styles from './Audit.module.css';

/** Period, person and (optionally) event and student filters shared by the audit reports. Empty dates mean the last thirty days. */
export function AuditFilterBar({ filters, onChange, events, eventLabel, student }: {
  filters: AuditFilters; onChange: (next: AuditFilters) => void; events?: Record<number, string>; eventLabel?: string; student?: boolean;
}) {
  const id = useId();
  const set = (patch: Partial<AuditFilters>) => onChange({ ...filters, ...patch, page: 1 });
  const invalid = Boolean(filters.from && filters.to && filters.from > filters.to);
  return (
    <div className={styles.filters}>
      <div><label className="sx-label" htmlFor={`${id}-from`}>Desde</label>
        <input id={`${id}-from`} className="sx-input" type="date" value={filters.from} max={filters.to || undefined}
          onChange={(event) => set({ from: event.target.value })} /></div>
      <div><label className="sx-label" htmlFor={`${id}-to`}>Hasta</label>
        <input id={`${id}-to`} className="sx-input" type="date" value={filters.to} min={filters.from || undefined}
          onChange={(event) => set({ to: event.target.value })} /></div>
      <div className={styles.grow}>
        <span className="sx-label" aria-hidden="true">Usuario</span>
        <SearchField label="Buscar por usuario" placeholder="Mail, nombre o apellido" value={filters.user} maxLength={100}
          onChange={(event) => set({ user: event.target.value })} />
      </div>
      {student ? (
        <div className={styles.grow}>
          <span className="sx-label" aria-hidden="true">Alumno</span>
          <SearchField label="Buscar por alumno" placeholder="Nombre o apellido" value={filters.student ?? ''} maxLength={100}
            onChange={(event) => set({ student: event.target.value })} />
        </div>
      ) : null}
      {events ? (
        <Select label={eventLabel ?? 'Evento'} value={filters.event} onChange={(event) => set({ event: event.target.value })}
          options={[{ value: '', label: 'Todos' }, ...Object.entries(events).map(([value, label]) => ({ value, label }))]} />
      ) : null}
      {invalid ? <p className="sx-error-text" role="alert">Elegí una fecha “Desde” igual o anterior a “Hasta”.</p> : null}
    </div>
  );
}

export const emptyFilters = (): AuditFilters => ({ from: '', to: '', user: '', event: '', student: '', page: 1 });
