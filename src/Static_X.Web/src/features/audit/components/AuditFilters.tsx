import { useEffect, useState } from 'react';
import { Button, FilterMenu, SearchField } from '@/components/ui';
import type { AuditFilters } from '../api';
import styles from './Audit.module.css';

export const emptyFilters = (): AuditFilters => ({ from: '', to: '', user: '', event: '', student: '', page: 1 });

/** Waits until typing stops before a text filter reaches the query. */
function useDebounced(value: string, apply: (value: string) => void) {
  const [draft, setDraft] = useState(value);
  useEffect(() => { setDraft(value); }, [value]);
  useEffect(() => {
    if (draft === value) return undefined;
    const timer = window.setTimeout(() => apply(draft), 300);
    return () => window.clearTimeout(timer);
  }, [draft, value, apply]);
  return [draft, setDraft] as const;
}

/** Filter bar content shared by the audit tables: inclusive period (empty shows the effective last thirty days), person, and optionally student and event. */
export function AuditFilterBar({ filters, onChange, events, student, period }: {
  filters: AuditFilters; onChange: (next: AuditFilters) => void; events?: Record<number, string>; student?: boolean;
  period?: { from: string; to: string };
}) {
  const set = (patch: Partial<AuditFilters>) => onChange({ ...filters, ...patch, page: 1 });
  const [user, setUser] = useDebounced(filters.user, (value) => set({ user: value }));
  const [name, setName] = useDebounced(filters.student ?? '', (value) => set({ student: value }));
  const active = Boolean(filters.from || filters.to || filters.user || filters.event || filters.student);
  return <>
    <label className={styles.date}><span>Desde</span>
      <input className="sx-input" type="date" value={filters.from || period?.from || ''} max={filters.to || period?.to || undefined} onChange={(event) => set({ from: event.target.value })} /></label>
    <label className={styles.date}><span>Hasta</span>
      <input className="sx-input" type="date" value={filters.to || period?.to || ''} min={filters.from || period?.from || undefined} onChange={(event) => set({ to: event.target.value })} /></label>
    <SearchField className="grow" label="Buscar por usuario" placeholder="Usuario: mail o nombre" value={user} maxLength={100}
      onChange={(event) => setUser(event.target.value)} />
    {student ? <SearchField className={styles.student} label="Buscar por alumno" placeholder="Alumno" value={name} maxLength={100}
      onChange={(event) => setName(event.target.value)} /> : null}
    {events ? <FilterMenu label="Evento" value={filters.event || 'all'} onChange={(value) => set({ event: value === 'all' ? '' : value })}
      options={[{ value: 'all', label: 'Todos' }, ...Object.entries(events).map(([value, label]) => ({ value, label }))]} /> : null}
    {active ? <Button size="sm" variant="ghost" onClick={() => onChange(emptyFilters())}>Limpiar filtros</Button> : null}
  </>;
}
