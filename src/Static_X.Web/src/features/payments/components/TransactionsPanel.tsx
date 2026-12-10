import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ActionMenu, Badge, Button, EmptyState, FilterMenu, Pagination, Person, SearchField, Segmented, SkeletonRows } from '@/components/ui';
import { formatCount, formatDate, formatMoney, formatTime } from '@/lib/format';
import { isIsoDate, monthName, monthTitle } from '@/lib/dates';
import { useCollections, useTransactions, type Collections, type PaymentTransaction } from '../api';
import { methodLabel, PaymentMethod } from '../fees';
import { MethodLabel } from './MethodLabel';
import { VoidPaymentModal, type VoidTarget } from './VoidPaymentModal';
import styles from './Payments.module.css';

export type Period = 'today' | 'month' | 'voided' | 'range';
/** Inclusive paid-on range opened from the collections report (?desde=&hasta=). */
export interface PaidOnRange { from: string; to: string }
export type MethodFilter = 'all' | 'cash' | 'transfer' | 'card';
const METHOD_VALUE: Record<Exclude<MethodFilter, 'all'>, PaymentMethod> = { cash: PaymentMethod.Cash, transfer: PaymentMethod.Transfer, card: PaymentMethod.Card };
const PAGE_SIZE = 20;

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
  onChange: (changes: Record<string, string | null>) => void;
}

/** Selected-GymAdmin payment table (GET /api/payments/transactions) with period, search, method and void. */
export function TransactionsPanel({ today, monthFrom, period, method, search, page, todayCollections, monthCollections, range = null, onChange }: TransactionsPanelProps) {
  const navigate = useNavigate();
  const [draft, setDraft] = useState(search);
  const [lastSearch, setLastSearch] = useState(search);
  const [voiding, setVoiding] = useState<VoidTarget | null>(null);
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
  });

  const source = inRange ? rangeCollections.data : period === 'today' ? todayCollections : monthCollections;
  const totals = source ? (methodValue ? source.methods.find((item) => item.method === methodValue) : source) : undefined;
  const filtered = Boolean(term);
  const footerCount = period === 'voided' ? totals?.voidCount : totals?.validCount;
  const footerCents = period === 'voided' ? totals?.voidCents : totals?.validCents;
  const rangeLabel = range ? `del ${formatDate(range.from, { short: true })} al ${formatDate(range.to, { short: true })}` : '';
  const label = inRange ? rangeLabel : period === 'today' ? 'hoy' : period === 'voided' ? `anulados en ${monthName(today)}` : `en ${monthName(today)}`;

  const data = list.data;
  const row = (item: PaymentTransaction) => (
    <tr key={item.id} className={item.isVoid ? styles.isVoid : undefined}>
      <td className={`sx-num ${styles.muted}`}>N° {item.id}</td>
      <td>
        <Link to={`/students/${item.studentId}?tab=pagos`} className={styles.personLink} aria-label={`Ver los pagos de ${item.studentName}`}>
          <Person name={item.studentName} detail={`Pagó el ${formatDate(item.paidOn, { short: true })}`} />
        </Link>
      </td>
      <td className="sx-num">{period === 'today' ? formatTime(item.registeredAt) : `${formatDate(item.registeredAt, { short: true })}, ${formatTime(item.registeredAt)}`}</td>
      <td><MethodLabel method={item.method} /></td>
      <td className={styles.num}>
        <span className={styles.cellstack} style={{ alignItems: 'flex-end' }}>
          <span className={`sx-amount ${styles.amt}`}>{formatMoney(item.amountCents)}</span>
          {item.isVoid ? <Badge tone="danger">Anulado</Badge> : null}
        </span>
      </td>
      <td className={styles.act}>
        <ActionMenu label={`Acciones del recibo N° ${item.id}`} actions={[
          { label: 'Ver recibo', icon: 'receipt', onSelect: () => navigate(`/payments/${item.id}/recibo`) },
          { label: 'Imprimir', icon: 'file', onSelect: () => navigate(`/payments/${item.id}/recibo?imprimir=1`) },
          { label: 'Ver ficha y pagos', icon: 'user', onSelect: () => navigate(`/students/${item.studentId}?tab=pagos`) },
          ...(item.isVoid ? [] : [{ label: 'Anular pago', icon: 'ban' as const, danger: true,
            onSelect: () => setVoiding({ studentId: item.studentId, paymentId: item.id, studentName: item.studentName, amountCents: item.amountCents }) }]),
        ]} />
      </td>
    </tr>
  );

  let body;
  if (list.isError && !data) {
    body = (
      <div className={styles.tableError}>
        <EmptyState title="No pudimos cargar los pagos" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Los pagos registrados están bien.
        </EmptyState>
      </div>
    );
  } else if (data && data.totalCount === 0) {
    body = term || method !== 'all' ? (
      <EmptyState title="Sin resultados" art="search"
        action={<Button onClick={() => { setDraft(''); onChange({ buscar: null, medio: null, page: null }); }}>Limpiar filtros</Button>}>
        No encontramos pagos {label} con esos filtros. Probá con otro nombre o el número de recibo.
      </EmptyState>
    ) : (
      <EmptyState title={inRange ? `No hay pagos cobrados ${rangeLabel}` : period === 'voided' ? 'No hay pagos anulados' : period === 'today' ? 'Todavía no hay pagos hoy' : `Todavía no hay pagos en ${monthName(today)}`}>
        {period === 'voided' ? 'Cuando anules un pago de este mes, lo vas a ver acá con su monto original.' : 'Cuando registres un pago, aparece acá con su recibo.'}
      </EmptyState>
    );
  } else {
    body = (
      <>
        <div className="sx-table-scroll">
          <table className={`sx-table ${styles.table}`}>
            <thead>
              <tr>
                <th scope="col">Recibo</th><th scope="col">Alumno</th><th scope="col">{period === 'today' ? 'Hora' : 'Registrado'}</th>
                <th scope="col">Medio</th><th scope="col" className={styles.num}>Monto</th>
                <th scope="col"><span className="visually-hidden">Acciones</span></th>
              </tr>
            </thead>
            <tbody aria-busy={!data || undefined}>
              {data ? data.items.map(row) : <SkeletonRows rows={6} columns={6} />}
            </tbody>
            {data && !filtered && footerCount !== undefined && footerCents !== undefined ? (
              <tfoot>
                <tr>
                  <td colSpan={4}>{formatCount(footerCount)} {footerCount === 1 ? 'pago' : 'pagos'} {label}{methodValue ? `, ${methodLabel(methodValue).toLocaleLowerCase('es-AR')}` : ''}</td>
                  <td className={styles.num}><span className="sx-amount">{formatMoney(footerCents)}</span></td>
                  <td />
                </tr>
              </tfoot>
            ) : null}
          </table>
        </div>
        {data && data.totalCount > PAGE_SIZE ? (
          <Pagination className={styles.pagination} page={data.page} pageSize={PAGE_SIZE} totalCount={data.totalCount}
            noun={data.totalCount === 1 ? 'pago' : 'pagos'} onPageChange={(next) => onChange({ page: next > 1 ? String(next) : null })} />
        ) : null}
      </>
    );
  }

  return (
    <div className="sx-table-wrap">
      <div className="sx-filterbar">
        <Segmented label="Período" value={period} onChange={(value) => onChange({ periodo: value === 'today' || value === 'range' ? null : value === 'month' ? 'mes' : 'anulados', desde: null, hasta: null, page: null })}
          options={[
            { value: 'today', label: 'Hoy', count: todayCollections?.validCount },
            { value: 'month', label: monthTitle(today), count: monthCollections?.validCount },
            { value: 'voided', label: 'Anulados', count: monthCollections?.voidCount },
            ...(inRange ? [{ value: 'range' as const, label: capitalize(rangeLabel), count: rangeCollections.data?.validCount }] : []),
          ]} />
        <SearchField className="grow" label="Buscar pagos" placeholder="Alumno o N° de recibo" value={draft} maxLength={320}
          onChange={(event) => setDraft(event.target.value)} />
        <FilterMenu label="Medio" value={method} onChange={(value) => onChange({ medio: value === 'all' ? null : value, page: null })}
          options={[
            { value: 'all', label: 'Todos' }, { value: 'cash', label: 'Efectivo' },
            { value: 'transfer', label: 'Transferencia' }, { value: 'card', label: 'Tarjeta' },
          ]} />
      </div>
      {body}
      <VoidPaymentModal target={voiding} onClose={() => setVoiding(null)} />
    </div>
  );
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
