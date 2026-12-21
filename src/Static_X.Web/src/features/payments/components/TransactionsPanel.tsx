import { useEffect, useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Badge, Button, DataTable, EmptyState, FilterMenu, Person, SearchField, Segmented, type DataTableColumn } from '@/components/ui';
import { formatCount, formatDate, formatMoney, formatTime } from '@/lib/format';
import { businessToday, isIsoDate, monthName } from '@/lib/dates';
import { useCollections, useTransactions, type Collections, type PaymentTransaction, type TransactionSort } from '../api';
import { PaymentMethod } from '../fees';
import { MethodLabel } from './MethodLabel';
import styles from './Payments.module.css';
import dt from '@/components/ui/DataTable.module.css';

export type Period = 'today' | 'month' | 'voided' | 'range';
/** Inclusive paid-on range opened from the collections report (?desde=&hasta=). */
export interface PaidOnRange { from: string; to: string }
export type MethodFilter = 'all' | 'cash' | 'transfer';
const METHOD_VALUE: Record<Exclude<MethodFilter, 'all'>, PaymentMethod> = { cash: PaymentMethod.Cash, transfer: PaymentMethod.Transfer };
/** Column sort carried in the URL (?orden=&dir=); the default is newest registration first. */
export interface SortState { key: TransactionSort; descending: boolean }
const SORT_PARAM: Record<TransactionSort, string> = { registered: 'fecha', receipt: 'recibo', student: 'alumno', method: 'medio', amount: 'monto' };
export const DEFAULT_SORT: SortState = { key: 'registered', descending: true };
/** Rows per page: a full page plus the card chrome fits the height of the Caja de hoy + Cierres anteriores column at desktop widths. */
export const TRANSACTIONS_PAGE_SIZE = 6;
const PAGE_SIZE = TRANSACTIONS_PAGE_SIZE;
/** Table body height (header, rows and totals) that makes the card end level with «Cierres anteriores» at desktop widths. */
const BODY_MIN_HEIGHT = 593;

export interface TransactionsPanelProps {
  today: string;
  monthFrom: string;
  period: Period;
  method: MethodFilter;
  search: string;
  page: number;
  todayCollections?: Collections;
  monthCollections?: Collections;
  /** Report drill-down range; required when period is 'range'. */
  range?: PaidOnRange | null;
  sort?: SortState;
  /** Card heading rendered inside the table card (the Pagos/Cuotas tabs). */
  heading?: ReactNode;
  onChange: (changes: Record<string, string | null>) => void;
}

/** Selected-GymAdmin payment table (GET /api/payments/transactions) with period, search, method and void. */
export function TransactionsPanel({ today, monthFrom, period, method, search, page, todayCollections, monthCollections, range = null, sort = DEFAULT_SORT, heading, onChange }: TransactionsPanelProps) {
  const navigate = useNavigate();
  const [draft, setDraft] = useState(search);
  const [lastSearch, setLastSearch] = useState(search);
  if (search !== lastSearch) { setLastSearch(search); setDraft(search); }

  useEffect(() => {
    if (draft.trim() === search.trim()) return;
    const timer = window.setTimeout(() => onChange({ buscar: draft.trim() || null, page: null }), 300);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [draft]);

  const term = search.trim();
  const receipt = /^(?:n°\s*|#)?(\d{1,18})$/i.exec(term);
  const methodValue = method === 'all' ? null : METHOD_VALUE[method];
  const inRange = period === 'range' && range !== null;
  const rangeCollections = useCollections(range?.from ?? today, range?.to ?? today, inRange);
  const list = useTransactions({
    from: inRange ? range.from : period === 'today' ? today : monthFrom, to: inRange ? range.to : today,
    voidState: period === 'voided' ? 'voided' : inRange ? 'valid' : 'all',
    method: methodValue, studentName: receipt ? undefined : term, paymentId: receipt ? Number(receipt[1]) : null, page, pageSize: PAGE_SIZE,
    sort: sort.key, direction: sort.descending ? 'desc' : 'asc',
  });

  const rangeLabel = range ? `del ${formatDate(range.from, { short: true })} al ${formatDate(range.to, { short: true })}` : '';
  const label = inRange ? rangeLabel : period === 'today' ? 'hoy' : period === 'voided' ? `anulados en ${monthName(today)}` : `en ${monthName(today)}`;

  const data = list.data;
  const sortBy = (key: TransactionSort) => ({
    active: sort.key === key, descending: sort.descending,
    onSort: () => {
      const descending = sort.key === key ? !sort.descending : false;
      const isDefault = key === DEFAULT_SORT.key && descending === DEFAULT_SORT.descending;
      onChange({ orden: isDefault ? null : SORT_PARAM[key], dir: isDefault ? null : descending ? 'desc' : 'asc', page: null });
    },
  });
  const columns: DataTableColumn<PaymentTransaction>[] = [
    { key: 'receipt', header: 'Recibo', width: '104px', numeric: true, className: dt.muted, sort: sortBy('receipt'), cell: (item) => `N° ${item.id}` },
    { key: 'student', header: 'Alumno', className: dt.account, sort: sortBy('student'), cell: (item) => (
      <Link to={`/students/${item.studentId}?tab=pagos`} className={dt.personLink} aria-label={`Ver los pagos de ${item.studentName}`}>
        <Person name={item.studentName} />
      </Link>
    ) },
    { key: 'registered', header: 'Fecha y hora', width: '148px', numeric: true, sort: sortBy('registered'),
      title: (item) => `Registrado el ${formatDate(item.registeredAt)} a las ${formatTime(item.registeredAt)}`,
      cell: (item) => registeredText(item.registeredAt, today) },
    { key: 'method', header: 'Medio', width: '148px', sort: sortBy('method'), cell: (item) => <MethodLabel method={item.method} /> },
    { key: 'amount', header: 'Monto', width: '128px', className: styles.num, sort: sortBy('amount'), cell: (item) => (
      <span className={styles.cellstack} style={{ alignItems: 'flex-end' }}>
        <span className={`sx-amount ${styles.amt}`}>{formatMoney(item.amountCents)}</span>
        {item.isVoid ? <Badge tone="danger">Anulado</Badge> : null}
      </span>
    ) },
  ];

  return (
    <DataTable label="Pagos" columns={columns} rows={data?.items} rowKey={(item) => item.id} skeletonRows={6} heading={heading} bodyMinHeight={BODY_MIN_HEIGHT}
      rowHref={(item) => `/students/${item.studentId}?tab=pagos`}
      rowClassName={(item) => (item.isVoid ? styles.isVoid : undefined)}
      rowActions={(item) => [
        { label: 'Ver recibo', icon: 'receipt', onSelect: () => navigate(`/payments/${item.id}/recibo`) },
        { label: 'Imprimir', icon: 'print', onSelect: () => navigate(`/payments/${item.id}/recibo?imprimir=1`) },
        { label: 'Ver ficha y pagos', icon: 'user', onSelect: () => navigate(`/students/${item.studentId}?tab=pagos`) },
      ]}
      actionsLabel={(item) => `Acciones del recibo N° ${item.id}`}
      toolbar={<>
        <Segmented label="Período" value={period} onChange={(value) => onChange({ periodo: value === 'today' || value === 'range' ? null : value === 'month' ? 'mes' : 'anulados', desde: null, hasta: null, page: null })}
          options={[
            { value: 'today', label: 'Hoy', count: todayCollections?.validCount },
            { value: 'month', label: 'Este mes', count: monthCollections?.validCount },
            { value: 'voided', label: 'Anulados', count: monthCollections?.voidCount },
            ...(inRange ? [{ value: 'range' as const, label: capitalize(rangeLabel), count: rangeCollections.data?.validCount }] : []),
          ]} />
        <SearchField className="grow" label="Buscar pagos" placeholder="Alumno o N° de recibo" value={draft} maxLength={320}
          onChange={(event) => setDraft(event.target.value)} />
        <FilterMenu label="Medio" value={method} onChange={(value) => onChange({ medio: value === 'all' ? null : value, page: null })}
          options={[
            { value: 'all', label: 'Todos' }, { value: 'cash', label: 'Efectivo' },
            { value: 'transfer', label: 'Transferencia' },
          ]} />
      </>}
      error={list.isError && !data ? (
        <EmptyState title="No pudimos cargar los pagos" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Los pagos registrados están bien.
        </EmptyState>
      ) : undefined}
      empty={term || method !== 'all' ? (
        <EmptyState title="Sin resultados" art="search"
          action={<Button onClick={() => { setDraft(''); onChange({ buscar: null, medio: null, page: null }); }}>Limpiar filtros</Button>}>
          No encontramos pagos {label} con esos filtros. Probá con otro nombre o el número de recibo.
        </EmptyState>
      ) : (
        <EmptyState title={inRange ? `No hay pagos cobrados ${rangeLabel}` : period === 'voided' ? 'No hay pagos anulados' : period === 'today' ? 'Todavía no hay pagos hoy' : `Todavía no hay pagos en ${monthName(today)}`}>
          {period === 'voided' ? 'Cuando anules un pago de este mes, lo vas a ver acá con su monto original.' : 'Cuando registres un pago, aparece acá con su recibo.'}
        </EmptyState>
      )}
      footer={data?.totals ? (
        <tr>
          {/* One cell spanning the table: the summary never splits across columns or clips on narrow screens. */}
          <td colSpan={columns.length + 1} data-testid="payments-summary">{summaryText(data.totals, period === 'voided')}</td>
        </tr>
      ) : null}
      pagination={data ? { page: data.page, pageSize: PAGE_SIZE, totalCount: data.totalCount,
        noun: data.totalCount === 1 ? 'pago' : 'pagos', onPageChange: (next) => onChange({ page: next > 1 ? String(next) : null }) } : null} />
  );
}

/** Footer summary of the filtered set: «3 pagos · Total $ 126.000 · 1 anulado no suma». */
export function summaryText(totals: { validCount: number; validCents: number; voidCount: number; voidCents: number }, voidedOnly: boolean): string {
  if (voidedOnly) return `${formatCount(totals.voidCount)} ${totals.voidCount === 1 ? 'pago anulado' : 'pagos anulados'} · ${formatMoney(totals.voidCents)} sin sumar`;
  const base = `${formatCount(totals.validCount)} ${totals.validCount === 1 ? 'pago' : 'pagos'} · Total ${formatMoney(totals.validCents)}`;
  if (totals.voidCount === 0) return base;
  return `${base} · ${formatCount(totals.voidCount)} ${totals.voidCount === 1 ? 'anulado no suma' : 'anulados no suman'}`;
}

/** Registration instant in Buenos Aires: «Hoy 10:15», «19/12 10:15» this year, «19/12/2025 10:15» otherwise. */
export function registeredText(registeredAt: string, today: string): string {
  const day = businessToday(new Date(registeredAt)) === today ? 'Hoy' : formatDate(registeredAt, { short: true });
  return `${day} ${formatTime(registeredAt)}`;
}

/** Reads ?orden=&dir= into a whitelisted sort; anything else falls back to newest registration first. */
export function sortFromParams(orden: string | null, dir: string | null): SortState {
  const key = (Object.keys(SORT_PARAM) as TransactionSort[]).find((candidate) => SORT_PARAM[candidate] === orden);
  if (!key) return DEFAULT_SORT;
  return { key, descending: dir !== 'asc' };
}

const capitalize = (text: string) => text.charAt(0).toLocaleUpperCase('es-AR') + text.slice(1);

/** Reads a valid ?desde=&hasta= report drill-down range (inclusive, from <= to). */
export function rangeFromParams(from: string | null, to: string | null): PaidOnRange | null {
  return isIsoDate(from) && isIsoDate(to) && from <= to ? { from, to } : null;
}

/** Maps the ?periodo= URL value to a period. */
export function periodFromParam(value: string | null): Period {
  return value === 'mes' ? 'month' : value === 'anulados' ? 'voided' : 'today';
}
