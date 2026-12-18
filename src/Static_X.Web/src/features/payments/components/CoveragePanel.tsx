import { useEffect, useState, type KeyboardEvent, type MouseEvent } from 'react';
import { Link } from 'react-router-dom';
import { ActionMenu, Button, EmptyState, FeeBadge, FeeStatus, FilterMenu, Pagination, Person, SearchField, SkeletonRows } from '@/components/ui';
import type { MenuPoint } from '@/components/ui/Menu';
import { formatDate, formatMoney } from '@/lib/format';
import { useCoverageList, type Coverage } from '../api';
import type { PaymentStudent } from './RegisterPaymentModal';
import styles from './Payments.module.css';
import dt from '@/components/ui/DataTable.module.css';

export type FeeFilter = 'all' | 'expired' | 'soon' | 'current' | 'none';
const STATUS: Record<Exclude<FeeFilter, 'all'>, FeeStatus> = {
  expired: FeeStatus.Expired, soon: FeeStatus.ExpiringSoon, current: FeeStatus.Current, none: FeeStatus.NoPayments,
};
const PARAM: Record<string, FeeFilter> = { vencidas: 'expired', 'por-vencer': 'soon', 'al-dia': 'current', 'sin-pagos': 'none' };
const TO_PARAM: Record<FeeFilter, string | null> = { all: null, expired: 'vencidas', soon: 'por-vencer', current: 'al-dia', none: 'sin-pagos' };
const PAGE_SIZE = 20;

export const feeFilterFromParam = (value: string | null): FeeFilter => PARAM[value ?? ''] ?? 'all';

/** Staff coverage table (GET /api/payments): cuota state, covered-until date, last payment and tariff per ficha. */
export function CoveragePanel({ fee, search, page, onChange, onRegister }: {
  fee: FeeFilter; search: string; page: number; onChange: (changes: Record<string, string | null>) => void; onRegister: (student: PaymentStudent) => void;
}) {
  const [draft, setDraft] = useState(search);
  const [lastSearch, setLastSearch] = useState(search);
  if (search !== lastSearch) { setLastSearch(search); setDraft(search); }
  useEffect(() => {
    if (draft.trim() === search.trim()) return;
    const timer = window.setTimeout(() => onChange({ buscar: draft.trim() || null, page: null }), 300);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [draft]);

  const [contextMenu, setContextMenu] = useState<{ id: number; point: MenuPoint } | null>(null);
  /** Right click (or the keyboard context-menu key) opens the row menu; keyboard opens anchor to the row. */
  const openMenu = (event: MouseEvent<HTMLTableRowElement>, item: Coverage) => {
    if (!item.active || (event.target as Element).closest('a, button, input, [role="menu"]')) return;
    event.preventDefault();
    const keyboard = event.clientX === 0 && event.clientY === 0;
    const rect = event.currentTarget.getBoundingClientRect();
    setContextMenu({ id: item.studentId, point: keyboard ? { x: rect.left + 24, y: rect.bottom } : { x: event.clientX, y: event.clientY } });
  };
  const onRowKey = (event: KeyboardEvent<HTMLTableRowElement>, item: Coverage) => {
    if (event.target !== event.currentTarget || !item.active) return;
    if (event.key !== 'ContextMenu' && !(event.key === 'F10' && event.shiftKey)) return;
    event.preventDefault();
    const rect = event.currentTarget.getBoundingClientRect();
    setContextMenu({ id: item.studentId, point: { x: rect.left + 24, y: rect.bottom } });
  };

  const list = useCoverageList({ page, pageSize: PAGE_SIZE, search, status: fee === 'all' ? null : STATUS[fee] });
  const data = list.data;

  const row = (item: Coverage) => (
    <tr key={item.studentId} className={item.active ? styles.menuRow : undefined} tabIndex={item.active ? 0 : undefined}
      aria-keyshortcuts={item.active ? 'Shift+F10 ContextMenu' : undefined}
      onContextMenu={(event) => openMenu(event, item)} onKeyDown={(event) => onRowKey(event, item)}>
      <td className={dt.account}>
        <Link to={`/students/${item.studentId}?tab=pagos`} className={styles.personLink} aria-label={`Ver la ficha de ${item.fullName}`}>
          <Person name={item.fullName} detail={item.active ? undefined : 'Ficha inactiva'} />
        </Link>
      </td>
      <td><FeeBadge status={item.status} /></td>
      <td className="sx-num">{item.paidThrough ? formatDate(item.paidThrough) : <span className={styles.muted}>—</span>}</td>
      <td>
        {item.lastPayment ? (
          <span className={styles.cellstack}><span className="sx-num">{formatDate(item.lastPayment.paidOn)}</span>
            <small className={styles.voidr}>{formatMoney(item.lastPayment.amountCents)}</small></span>
        ) : <span className={styles.muted}>Sin pagos</span>}
      </td>
      <td className={styles.num}>{item.pricePer30DaysCents !== null ? <span className="sx-amount">{formatMoney(item.pricePer30DaysCents)}</span> : <span className={styles.muted}>—</span>}</td>
      <td className={dt.act}>
        {item.active ? (
          <Button variant="ghost" iconOnly icon="card" title="Registrar pago" onClick={() => onRegister({ id: item.studentId, name: item.fullName })}
            aria-label={`Registrar pago de ${item.fullName}`} />
        ) : null}
        {item.active ? (
          <ActionMenu portal hideTrigger openAt={contextMenu?.id === item.studentId ? contextMenu.point : null} label={`Más acciones para ${item.fullName}`}
            actions={[{ label: 'Registrar pago', icon: 'card', onSelect: () => onRegister({ id: item.studentId, name: item.fullName }) }]} />
        ) : null}
      </td>
    </tr>
  );

  let body;
  if (list.isError && !data) {
    body = (
      <div className={styles.tableError}>
        <EmptyState title="No pudimos cargar las cuotas" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Los pagos registrados están bien.
        </EmptyState>
      </div>
    );
  } else if (data && data.totalCount === 0) {
    body = search || fee !== 'all' ? (
      <EmptyState title="Sin resultados" art="search"
        action={<Button onClick={() => { setDraft(''); onChange({ buscar: null, cuota: null, page: null }); }}>Limpiar filtros</Button>}>
        No encontramos alumnos con esos filtros.
      </EmptyState>
    ) : (
      <EmptyState title="Todavía no hay alumnos">Cuando cargues fichas, vas a ver acá el estado de cada cuota.</EmptyState>
    );
  } else {
    body = (
      <>
        <div className="sx-table-scroll">
          <table className={`sx-table ${dt.table} ${dt.fixed}`} style={{ minWidth: 680 }}>
            <colgroup><col /><col style={{ width: 136 }} /><col style={{ width: 132 }} /><col style={{ width: 132 }} /><col style={{ width: 120 }} /><col className={dt.colActions} /></colgroup>
            <thead>
              <tr>
                <th scope="col">Alumno</th><th scope="col">Cuota</th><th scope="col">Cubierto hasta</th><th scope="col">Último pago</th>
                <th scope="col" className={styles.num}>Tarifa</th><th scope="col"><span className="visually-hidden">Acciones</span></th>
              </tr>
            </thead>
            <tbody aria-busy={!data || undefined}>{data ? data.items.map(row) : <SkeletonRows rows={6} columns={6} />}</tbody>
          </table>
        </div>
        {data && data.totalCount > PAGE_SIZE ? (
          <Pagination className={styles.pagination} page={data.page} pageSize={PAGE_SIZE} totalCount={data.totalCount}
            noun={data.totalCount === 1 ? 'alumno' : 'alumnos'} onPageChange={(next) => onChange({ page: next > 1 ? String(next) : null })} />
        ) : null}
      </>
    );
  }

  return (
    <div className="sx-table-wrap">
      <div className="sx-filterbar">
        <SearchField className="grow" label="Buscar alumnos" placeholder="Nombre o apellido" value={draft} maxLength={320}
          onChange={(event) => setDraft(event.target.value)} />
        <FilterMenu label="Cuota" value={fee} onChange={(value) => onChange({ cuota: TO_PARAM[value], page: null })}
          options={[
            { value: 'all', label: 'Todas' }, { value: 'expired', label: 'Vencida' }, { value: 'soon', label: 'Por vencer' },
            { value: 'current', label: 'Al día' }, { value: 'none', label: 'Sin pagos' },
          ]} />
      </div>
      {body}
    </div>
  );
}
