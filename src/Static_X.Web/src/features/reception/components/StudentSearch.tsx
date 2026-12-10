import { useEffect, useState } from 'react';
import { Button, FeeBadge, Person, SearchField, Skeleton } from '@/components/ui';
import { useCoverageList } from '@/features/payments/api';
import { feeContext } from '@/features/payments/fees';
import { businessToday } from '@/lib/dates';
import styles from './Reception.module.css';

export interface PickedStudent { id: number; name: string }

/**
 * Name search over the selected gym's fichas (GET /api/payments, read-only). Results only help staff pick a
 * ficha; the reception decision always comes from the server when the attempt is recorded.
 */
export function StudentSearch({ onPick, busy, placeholder = 'Nombre o apellido', label = 'Buscar alumno', large, autoFocus }: {
  onPick: (student: PickedStudent) => void; busy?: boolean; placeholder?: string; label?: string; large?: boolean; autoFocus?: boolean;
}) {
  const [draft, setDraft] = useState('');
  const [search, setSearch] = useState('');
  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(draft.trim()), 300);
    return () => window.clearTimeout(timer);
  }, [draft]);
  const list = useCoverageList({ search, pageSize: 6 }, search.length > 0);
  const today = businessToday();
  const rows = list.data?.items ?? [];
  return (
    <div className={styles.search}>
      <SearchField label={label} placeholder={placeholder} value={draft} maxLength={320} autoFocus={autoFocus}
        className={large ? styles.bigSearch : undefined} onChange={(event) => setDraft(event.target.value)} />
      {!search ? null
        : list.isError ? <p className={styles.err} role="alert">No pudimos buscar alumnos. Probá de nuevo en un momento.</p>
          : !list.data ? <div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /></div>
            : rows.length === 0 ? <p className="sx-hint">No encontramos fichas con “{search}”.</p>
              : (
                <ul className={`sx-rows ${styles.results}`} aria-label="Resultados de la búsqueda">
                  {rows.map((row) => (
                    <li key={row.studentId}>
                      <Person name={row.fullName} detail={row.active ? feeContext(row.status, row.paidThrough, today) : 'Ficha inactiva'} />
                      <span className={styles.resultEnd}>
                        {row.active ? <FeeBadge status={row.status} /> : null}
                        <Button size="sm" variant="primary" disabled={busy} aria-label={`Registrar el ingreso de ${row.fullName}`}
                          onClick={() => onPick({ id: row.studentId, name: row.fullName })}>Registrar ingreso</Button>
                      </span>
                    </li>
                  ))}
                </ul>
              )}
    </div>
  );
}
