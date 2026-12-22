import { useEffect, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { Button, DataTable, EmptyState, FeeBadge, FeeStatus, FilterMenu, Person, SearchField, type DataTableColumn } from '@/components/ui';
import { formatDate, formatMoney } from '@/lib/format';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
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
/** Rows per page: a full page plus the card chrome fits the height of the Caja de hoy + Cierres anteriores column at desktop widths. */
export const COVERAGE_PAGE_SIZE = 7;
const PAGE_SIZE = COVERAGE_PAGE_SIZE;
/** Table body height (header and rows) that makes the card end level with «Cierres anteriores» at desktop widths. */
const BODY_MIN_HEIGHT = 593;

export const feeFilterFromParam = (value: string | null): FeeFilter => PARAM[value ?? ''] ?? 'all';

/** Staff coverage table (GET /api/payments): cuota state, covered-until date, last payment and tariff per ficha. Without `onRegister` it is read-only. */
export function CoveragePanel({ fee, search, page, heading, onChange, onRegister }: {
  fee: FeeFilter; search: string; page: number; heading?: ReactNode; onChange: (changes: Record<string, string | null>) => void; onRegister?: (student: PaymentStudent) => void;
}) {
  const canOpenProfile = useCan().can(Module.Students, Action.View);
  const [draft, setDraft] = useState(search);
  const [lastSearch, setLastSearch] = useState(search);
  if (search !== lastSearch) { setLastSearch(search); setDraft(search); }
  useEffect(() => {
    if (draft.trim() === search.trim()) return;
    const timer = window.setTimeout(() => onChange({ buscar: draft.trim() || null, page: null }), 300);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [draft]);

  const list = useCoverageList({ page, pageSize: PAGE_SIZE, search, status: fee === 'all' ? null : STATUS[fee] });
  const data = list.data;
  const columns: DataTableColumn<Coverage>[] = [
    { key: 'student', header: 'Alumno', className: dt.account, cell: (item) => {
      const person = <Person name={item.fullName} detail={item.active ? undefined : 'Ficha inactiva'} />;
      return canOpenProfile
        ? <Link to={`/students/${item.studentId}?tab=pagos`} className={dt.personLink} aria-label={`Ver la ficha de ${item.fullName}`}>{person}</Link>
        : person;
    } },
    { key: 'fee', header: 'Cuota', width: '120px', cell: (item) => <FeeBadge status={item.status} /> },
    { key: 'coverage', header: 'Cubierto hasta', width: '120px', numeric: true,
      cell: (item) => item.paidThrough ? formatDate(item.paidThrough) : <span className={dt.muted}>—</span> },
    { key: 'last', header: 'Último pago', width: '120px', cell: (item) => item.lastPayment ? (
      <span className={styles.cellstack}><span className="sx-num">{formatDate(item.lastPayment.paidOn)}</span>
        <small className={styles.voidr}>{formatMoney(item.lastPayment.amountCents)}</small></span>
    ) : <span className={dt.muted}>Sin pagos</span> },
    { key: 'price', header: 'Tarifa', width: '108px', className: styles.num, cell: (item) => item.pricePer30DaysCents !== null
      ? <span className="sx-amount">{formatMoney(item.pricePer30DaysCents)}</span> : <span className={dt.muted}>—</span> },
  ];

  return (
    <DataTable label="Cuotas" columns={columns} rows={data?.items} rowKey={(item) => item.studentId} skeletonRows={6} heading={heading} bodyMinHeight={BODY_MIN_HEIGHT}
      {...(onRegister ? {
        rowActions: (item: Coverage) => item.active
          ? [{ label: 'Registrar pago', icon: 'card' as const, onSelect: () => onRegister({ id: item.studentId, name: item.fullName }) }] : [],
        actionsLabel: (item: Coverage) => `Más acciones para ${item.fullName}`,
        actionsWidth: '96px',
        quickAction: (item: Coverage) => item.active ? (
          <Button variant="ghost" iconOnly icon="card" title="Registrar pago" onClick={() => onRegister({ id: item.studentId, name: item.fullName })}
            aria-label={`Registrar pago de ${item.fullName}`} />
        ) : null,
      } : {})}
      toolbar={<>
        <SearchField className="grow" label="Buscar alumnos" placeholder="Nombre o apellido" value={draft} maxLength={320}
          onChange={(event) => setDraft(event.target.value)} />
        <FilterMenu label="Cuota" value={fee} onChange={(value) => onChange({ cuota: TO_PARAM[value], page: null })}
          options={[
            { value: 'all', label: 'Todas' }, { value: 'expired', label: 'Vencida' }, { value: 'soon', label: 'Por vencer' },
            { value: 'current', label: 'Al día' }, { value: 'none', label: 'Sin pagos' },
          ]} />
      </>}
      error={list.isError && !data ? (
        <EmptyState title="No pudimos cargar las cuotas" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Los pagos registrados están bien.
        </EmptyState>
      ) : undefined}
      empty={search || fee !== 'all' ? (
        <EmptyState title="Sin resultados" art="search"
          action={<Button onClick={() => { setDraft(''); onChange({ buscar: null, cuota: null, page: null }); }}>Limpiar filtros</Button>}>
          No encontramos alumnos con esos filtros.
        </EmptyState>
      ) : (
        <EmptyState title="Todavía no hay alumnos">Cuando cargues fichas, vas a ver acá el estado de cada cuota.</EmptyState>
      )}
      pagination={data ? { page: data.page, pageSize: PAGE_SIZE, totalCount: data.totalCount,
        noun: data.totalCount === 1 ? 'alumno' : 'alumnos', onPageChange: (next) => onChange({ page: next > 1 ? String(next) : null }) } : null} />
  );
}
