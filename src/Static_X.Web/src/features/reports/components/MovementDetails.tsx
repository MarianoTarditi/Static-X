import { useState } from 'react';
import { Button } from '@/components/ui';
import { formatDate } from '@/lib/format';
import { useMovementDetails } from '../api';
import styles from './Reports.module.css';

const LABELS = { 1: 'Alta', 2: 'Baja', 3: 'Reactivación' } as const;

export function MovementDetailsToggle({ from, to }: { from: string; to: string }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="sm" aria-expanded={open} onClick={() => setOpen(!open)}>
        {open ? 'Ocultar movimientos del mes' : 'Ver movimientos del mes'}
      </Button>
      {open ? <MovementDetails from={from} to={to} /> : null}
    </>
  );
}

function MovementDetails({ from, to }: { from: string; to: string }) {
  const [page, setPage] = useState(1);
  const query = useMovementDetails(from, to, page);
  const data = query.data;
  return (
    <section aria-label="Movimientos del mes" aria-busy={query.isPending}>
      {query.isPending ? <p className={styles.muted}>Cargando movimientos…</p> : null}
      {query.isError ? (
        <>
          <p role="alert">No pudimos cargar los movimientos del mes.</p>
          <Button size="sm" onClick={() => void query.refetch()}>Probar de nuevo</Button>
        </>
      ) : null}
      {data ? (
        <>
          {data.items.length ? (
            <ul>
              {data.items.map((item, index) => (
                <li key={`${item.studentId}:${item.date}:${item.kind}:${index}`}>
                  <strong>{item.studentName}</strong> · {LABELS[item.kind]} · {formatDate(item.date)}
                </li>
              ))}
            </ul>
          ) : <p className={styles.muted}>No hay movimientos registrados en esta página.</p>}
          {page > 1 || data.totalCount > data.pageSize ? (
            <div className="sx-actions" role="group" aria-label="Páginas de movimientos">
              <Button size="sm" disabled={page === 1} onClick={() => setPage(page - 1)}>Anterior</Button>
              <span>Página {data.page}</span>
              <Button size="sm" disabled={data.page * data.pageSize >= data.totalCount} onClick={() => setPage(page + 1)}>Siguiente</Button>
            </div>
          ) : null}
        </>
      ) : null}
      {!data && page > 1 ? <Button size="sm" onClick={() => setPage(page - 1)}>Anterior</Button> : null}
    </section>
  );
}
