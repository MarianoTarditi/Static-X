import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ActionMenu, Badge, Button, EmptyState, FeeStatus, Icon, Pagination, Skeleton, SkeletonRows, useRowContextMenu } from '@/components/ui';
import type { MenuAction } from '@/components/ui/Menu';
import { useAccount } from '@/app/SessionProvider';
import { access } from '@/app/access';
import { businessToday, daysBetween } from '@/lib/dates';
import { formatDate, formatMoney, formatTime } from '@/lib/format';
import { latestValid, tariffOn, usePrices, useStudentHistory, type Payment } from '../api';
import { deriveFeeStatus, methodLabel, paidThroughFrom } from '../fees';
import { MethodLabel } from './MethodLabel';
import { VoidPaymentModal, type VoidTarget } from './VoidPaymentModal';
import styles from './Payments.module.css';
import dt from '@/components/ui/DataTable.module.css';
import { usePageReserve } from '@/components/ui/usePageReserve';

const CYCLE_DAYS = 30;
/** Rows per page of the ficha's payment history; the card never grows past it. */
export const STUDENT_HISTORY_PAGE_SIZE = 6;
/** Tallest history row (px): a voided payment with its reason under the badge. */
const HISTORY_ROW_HEIGHT = 62;
const MONTHS = ['Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic'];

/** "Hoy 10:15" / "19/12 10:15": the payment date with the time it was registered (when known). */
export function paymentDateTime(paidOn: string, registeredAt: string | null, today: string): string {
  const day = paidOn === today ? 'Hoy' : formatDate(paidOn, { short: true, now: new Date(`${today}T12:00:00-03:00`) });
  return registeredAt ? `${day} ${formatTime(registeredAt)}` : day;
}

/** "Dic 2026" when the coverage is exactly one calendar month, otherwise "01/12 – 31/12/2026" (inclusive dates). */
export function coveragePeriodLabel(start: string, paidThrough: string): string {
  const [sy = 0, sm = 1, sd = 1] = start.split('-').map(Number);
  const [ey = 0, em = 1, ed = 1] = paidThrough.split('-').map(Number);
  const lastDay = new Date(Date.UTC(ey, em, 0)).getUTCDate();
  if (sy === ey && sm === em && sd === 1 && ed === lastDay) return `${MONTHS[sm - 1]} ${sy}`;
  const pad = (n: number) => String(n).padStart(2, '0');
  const from = sy === ey ? `${pad(sd)}/${pad(sm)}` : `${pad(sd)}/${pad(sm)}/${sy}`;
  return `${from} – ${pad(ed)}/${pad(em)}/${ey}`;
}

/** Coverage derived from the student's newest-first ledger (latest valid payment); reading it needs Payments:View. */
export function useStudentCoverage(studentId: number, enabled = true) {
  const history = useStudentHistory(studentId, enabled);
  const today = businessToday();
  const payments = history.data?.pages.flat() ?? [];
  const firstPage = history.data?.pages[0];
  const latest = firstPage ? latestValid(firstPage) : undefined;
  const status = firstPage ? deriveFeeStatus(latest?.coverageEndExclusive ?? null, today) : null;
  return { history, payments, latest: latest ?? null, status, today, loaded: Boolean(firstPage) };
}

/** Brand coverage card: "Cubierta hasta", remaining days and the 30-day cycle meter. */
export function CoverageCard({ latest, status, today, loaded, compact = false, onViewHistory }: { latest: Payment | null; status: FeeStatus | null; today: string; loaded: boolean; compact?: boolean; onViewHistory?: () => void }) {
  if (!compact) return <CoverageBand latest={latest} status={status} today={today} loaded={loaded} compact={false} />;
  return (
    <section className="sx-card sx-coverage-card" aria-labelledby="coverage-card-title">
      <div className="sx-card-head"><div><h2 id="coverage-card-title">Cuota</h2><p>Estado del ciclo de 30 días.</p></div></div>
      <div className="sx-card-body sx-coverage-card__body">
        <CoverageBand latest={latest} status={status} today={today} loaded={loaded} compact />
        {onViewHistory && loaded ? <Button className="sx-coverage-card__cta" variant="secondary" size="sm" icon="receipt" onClick={onViewHistory}>Ver el historial de pagos</Button> : null}
      </div>
    </section>
  );
}

/** Gradient coverage band shared by the full and compact coverage cards. */
function CoverageBand({ latest, status, today, loaded, compact }: { latest: Payment | null; status: FeeStatus | null; today: string; loaded: boolean; compact: boolean }) {
  const cls = compact ? 'sx-coverage sx-coverage--compact' : 'sx-coverage';
  if (!loaded) return <Skeleton width="100%" height={compact ? 96 : 136} />;
  if (!latest || status === null || status === FeeStatus.NoPayments) {
    return (
      <div className={cls}>
        <span className="k">Cubierta hasta</span>
        <div className="v">Sin pagos</div>
        <span className="s">{compact ? 'Registrá el primer pago' : 'Registrá el primer pago para empezar el ciclo de 30 días'}</span>
        <div className="sx-meter"><span style={{ width: '0%' }} /></div>
      </div>
    );
  }
  const paidThrough = paidThroughFrom(latest.coverageEndExclusive);
  const remaining = daysBetween(today, latest.coverageEndExclusive);
  const left = Math.max(0, remaining);
  const elapsed = Math.min(100, Math.max(0, ((CYCLE_DAYS - Math.min(left, CYCLE_DAYS)) / CYCLE_DAYS) * 100));
  return (
    <div className={cls}>
      <span className="k">{status === FeeStatus.Expired ? 'Venció el' : 'Cubierta hasta'}</span>
      <div className="v">{formatDate(paidThrough)}</div>
      <span className="s">
        {status === FeeStatus.Expired
          ? `Hace ${-daysBetween(today, paidThrough)} ${-daysBetween(today, paidThrough) === 1 ? 'día' : 'días'}, ciclo de 30 días`
          : `${left === 1 ? 'Queda 1 día' : `Quedan ${left} días`}, ciclo de 30 días`}
      </span>
      <div className="sx-meter" role="img" aria-label={`${Math.round(elapsed)} % del ciclo transcurrido`}><span style={{ width: `${elapsed}%` }} /></div>
    </div>
  );
}

/** Tariff, last payment, method and the year's total (only when the whole ledger is loaded). */
export function PaymentFactsCard({ latest, payments, complete, today, showHint = true }: { latest: Payment | null; payments: Payment[]; complete: boolean; today: string; showHint?: boolean }) {
  const prices = usePrices();
  const { current } = tariffOn(prices.data ?? [], today);
  const year = today.slice(0, 4);
  const yearTotal = payments.filter((payment) => !payment.isVoid && payment.paidOn.startsWith(year)).reduce((sum, payment) => sum + payment.amountCents, 0);
  return (
    <section className="sx-card sx-facts-card" aria-labelledby="payment-facts-title">
      <div className="sx-card-head"><div><h2 id="payment-facts-title">Tarifa y pagos</h2></div></div>
      <div className={`sx-card-body ${styles.facts}`}>
        <div className={styles.tariff}>
          <span className={styles.tariffLabel}>Tarifa general vigente</span>
          <div className={styles.tariffRow}>
            {prices.isError
              ? <Button size="sm" icon="refresh" onClick={() => void prices.refetch()}>Probar de nuevo</Button>
              : <span className={`sx-amount ${styles.tariffAmount}`}>{prices.data ? (current ? formatMoney(current.amountCents) : 'Sin tarifa') : 'Cargando tarifa…'}</span>}
            {current ? <span className={styles.tariffSince}>Desde {formatDate(current.effectiveFrom)}</span> : null}
          </div>
        </div>
        <dl className={`sx-summary ${styles.factsList}`}>
          <dt>Último pago</dt><dd>{latest ? formatDate(latest.paidOn) : '—'}</dd>
          <dt>Medio</dt><dd>{latest ? methodLabel(latest.method) : '—'}</dd>
          {complete ? <><dt>Pagado en {year}</dt><dd>{formatMoney(yearTotal)}</dd></> : null}
        </dl>
      </div>
      {showHint ? <div className="sx-card-foot"><p className="sx-hint" style={{ margin: 0 }}>El monto se calcula con la tarifa aplicable al período; no se edita a mano.</p></div> : null}
    </section>
  );
}

/** Ledger table: newest first, voided entries struck through with their reason. GymAdmin may void the latest valid one. */
export function PaymentHistory({ studentId, studentName, coverage }: { studentId: number; studentName: string; coverage: ReturnType<typeof useStudentCoverage> }) {
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  // The trace is shown only with the Auditoría permission, which administrators always hold.
  const canAudit = useCan().can(Module.Audit, Action.View);
  const navigate = useNavigate();
  const [voiding, setVoiding] = useState<VoidTarget | null>(null);
  const { history, payments, latest, today } = coverage;
  const [page, setPage] = useState(1);
  const contextMenu = useRowContextMenu();
  // The ledger endpoint has no total count: load every page in the background and paginate on the client.
  const { hasNextPage, isFetchingNextPage, isError, fetchNextPage } = history;
  useEffect(() => {
    if (hasNextPage && !isFetchingNextPage && !isError) void fetchNextPage();
  }, [hasNextPage, isFetchingNextPage, isError, fetchNextPage]);
  const totalPages = Math.max(1, Math.ceil(payments.length / STUDENT_HISTORY_PAGE_SIZE));
  const current = Math.min(page, totalPages);
  const visible = payments.slice((current - 1) * STUDENT_HISTORY_PAGE_SIZE, current * STUDENT_HISTORY_PAGE_SIZE);
  // The card sits beside equal-height cards: keep a full page's height in every state so the pagination bar never moves.
  const { attach: attachReserve, style: reserveStyle } = usePageReserve({ enabled: true, pageSize: STUDENT_HISTORY_PAGE_SIZE, rowCount: history.data ? visible.length : undefined, rowHeight: HISTORY_ROW_HEIGHT, headerHeight: 41 });
  const actionsFor = (payment: Payment): MenuAction[] => [
    { label: 'Ver recibo', icon: 'receipt', onSelect: () => navigate(`/payments/${payment.id}/recibo`) },
    { label: 'Imprimir', icon: 'print', onSelect: () => navigate(`/payments/${payment.id}/recibo?imprimir=1`) },
    ...(isAdmin && latest && payment.id === latest.id ? [{
      label: 'Anular pago', icon: 'ban' as const, danger: true,
      onSelect: () => setVoiding({ studentId, paymentId: payment.id, studentName, amountCents: payment.amountCents }),
    }] : []),
  ];

  let body;
  if (history.isError && !history.data) {
    body = (
      <EmptyState title="No pudimos cargar los pagos" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void history.refetch()}>Probar de nuevo</Button>}>
        Revisá tu conexión y probá de nuevo. Los pagos registrados están bien.
      </EmptyState>
    );
  } else if (history.data && payments.length === 0) {
    body = <EmptyState title="Todavía no hay pagos">Cuando registres el primer pago, lo vas a ver acá con su período y su recibo.</EmptyState>;
  } else {
    body = (
      <div className="sx-table-scroll">
        <table className={`sx-table ${dt.table} ${dt.fixed}`} style={{ minWidth: 1010 }}>
          <colgroup><col style={{ width: 84 }} /><col style={{ width: 120 }} /><col style={{ width: 226 }} /><col style={{ width: 136 }} /><col style={{ width: 112 }} /><col /><col style={{ width: 132 }} /><col className={dt.colActions} /></colgroup>
          <thead>
            <tr>
              <th scope="col">N°</th><th scope="col">Fecha de pago</th><th scope="col">Período cubierto</th><th scope="col">Medio</th>
              <th scope="col" className={styles.num}>Monto</th><th scope="col" className={styles.registrarHead}>Registrado por</th><th scope="col">Estado</th><th scope="col"><span className="visually-hidden">Acciones</span></th>
            </tr>
          </thead>
          <tbody aria-busy={!history.data || undefined}>
            {history.data ? visible.map((payment) => (
              <tr key={payment.id} className={payment.isVoid ? styles.isVoid : undefined} {...contextMenu.rowProps(payment.id)}>
                <td className={`sx-num ${styles.muted}`}>N° {payment.id}</td>
                <td className="sx-num" title={formatDate(payment.paidOn)}>{paymentDateTime(payment.paidOn, payment.registeredAt ?? payment.audit?.createdAt ?? null, today)}</td>
                <td>
                  <span className={styles.period}>
                    <Icon name="calendar" style={{ width: 14, height: 14 }} />
                    <span className="sx-num">{coveragePeriodLabel(payment.extensionStart, paidThroughFrom(payment.coverageEndExclusive))}</span>
                  </span>
                </td>
                <td><MethodLabel method={payment.method} /></td>
                <td className={styles.num}><span className={`sx-amount ${styles.amt}`}>{formatMoney(payment.amountCents)}</span></td>
                <td className={styles.registrar} title={payment.audit?.registeredBy ?? undefined}>{payment.audit?.registeredBy ?? <span className={styles.muted}>—</span>}</td>
                <td>
                  <span className={styles.cellstack}>
                    {payment.isVoid ? <Badge tone="danger">Anulado</Badge> : <Badge tone="success">Válido</Badge>}
                    {payment.isVoid && payment.audit?.voidReason ? <small className={styles.voidr}>{payment.audit.voidReason}</small> : null}
                  </span>
                </td>
                <td className={dt.act}>
                  <ActionMenu portal openAt={contextMenu.openAt(payment.id)} label={`Acciones del pago N° ${payment.id}`} actions={actionsFor(payment)} />
                </td>
              </tr>
            )) : <SkeletonRows rows={4} columns={8} />}
          </tbody>
        </table>
      </div>
    );
  }

  return (
    <div className={`sx-table-wrap ${styles.historyCard}`}>
      <div className="sx-card-head" style={{ background: 'var(--surface)' }}>
        <div><h2>Historial de pagos</h2></div>
        {canAudit ? <div className="sx-actions"><Button size="sm" variant="secondary" icon="clock" onClick={() => navigate(`/auditoria/alumnos/${studentId}`)}>Trazabilidad</Button></div> : null}
      </div>
      <div ref={attachReserve} style={reserveStyle}>{body}</div>
      {history.data && payments.length > 0 ? (
        <Pagination className={styles.pagination} page={current} pageSize={STUDENT_HISTORY_PAGE_SIZE}
          totalCount={payments.length} noun="pagos" onPageChange={setPage} />
      ) : null}
      <VoidPaymentModal target={voiding} onClose={() => setVoiding(null)} />
    </div>
  );
}
