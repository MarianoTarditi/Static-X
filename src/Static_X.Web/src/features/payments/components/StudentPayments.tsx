import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ActionMenu, Badge, Button, EmptyState, FeeStatus, Skeleton, SkeletonRows } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { access } from '@/app/access';
import { businessToday, daysBetween } from '@/lib/dates';
import { formatDate, formatMoney } from '@/lib/format';
import { latestValid, tariffOn, usePrices, useStudentHistory, type Payment } from '../api';
import { deriveFeeStatus, methodLabel, paidThroughFrom } from '../fees';
import { MethodLabel } from './MethodLabel';
import { VoidPaymentModal, type VoidTarget } from './VoidPaymentModal';
import styles from './Payments.module.css';
import dt from '@/components/ui/DataTable.module.css';

const CYCLE_DAYS = 30;

/** Coverage derived from the student's newest-first ledger (latest valid payment). */
export function useStudentCoverage(studentId: number) {
  const history = useStudentHistory(studentId);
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
export function PaymentFactsCard({ latest, payments, complete, today, planName, showHint = true }: { latest: Payment | null; payments: Payment[]; complete: boolean; today: string; planName: string | null; showHint?: boolean }) {
  const prices = usePrices();
  const { current } = tariffOn(prices.data ?? [], today);
  const year = today.slice(0, 4);
  const yearTotal = payments.filter((payment) => !payment.isVoid && payment.paidOn.startsWith(year)).reduce((sum, payment) => sum + payment.amountCents, 0);
  return (
    <section className="sx-card sx-facts-card" aria-labelledby="payment-facts-title">
      <div className="sx-card-head"><div><h2 id="payment-facts-title">Tarifa y pagos</h2><p>Valor vigente y último cobro.</p></div></div>
      <div className="sx-card-body">
        <dl className="sx-summary">
          <dt>{planName ? `Tarifa del plan ${planName}` : 'Tarifa general vigente'}</dt>
          <dd>{planName ? 'Se calcula al registrar el pago' : prices.isError
            ? <Button size="sm" icon="refresh" onClick={() => void prices.refetch()}>Reintentar tarifa</Button>
            : prices.data ? (current ? formatMoney(current.amountCents) : 'Sin tarifa') : 'Cargando tarifa…'}</dd>
          {!planName && current ? <><dt>Desde</dt><dd>{formatDate(current.effectiveFrom)}</dd></> : null}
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
  const navigate = useNavigate();
  const [voiding, setVoiding] = useState<VoidTarget | null>(null);
  const { history, payments, latest } = coverage;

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
        <table className={`sx-table ${dt.table} ${dt.fixed}`} style={{ minWidth: 760 }}>
          <colgroup><col style={{ width: 88 }} /><col style={{ width: 150 }} /><col /><col style={{ width: 150 }} /><col style={{ width: 128 }} /><col style={{ width: 150 }} /><col className={dt.colActions} /></colgroup>
          <thead>
            <tr>
              <th scope="col">N°</th><th scope="col">Fecha de pago</th><th scope="col">Período cubierto</th><th scope="col">Medio</th>
              <th scope="col" className={styles.num}>Monto</th><th scope="col">Estado</th><th scope="col"><span className="visually-hidden">Acciones</span></th>
            </tr>
          </thead>
          <tbody aria-busy={!history.data || undefined}>
            {history.data ? payments.map((payment) => (
              <tr key={payment.id} className={payment.isVoid ? styles.isVoid : undefined}>
                <td className={`sx-num ${styles.muted}`}>N° {payment.id}</td>
                <td>
                  <span className={styles.cellstack}>
                    <span className="sx-num">{formatDate(payment.paidOn)}</span>
                    {payment.audit && payment.audit.actorId === account.id ? <small className={styles.voidr}>Lo registraste vos</small> : null}
                  </span>
                </td>
                <td className="sx-num">{formatDate(payment.extensionStart)} – {formatDate(paidThroughFrom(payment.coverageEndExclusive))}</td>
                <td><MethodLabel method={payment.method} /></td>
                <td className={styles.num}><span className={`sx-amount ${styles.amt}`}>{formatMoney(payment.amountCents)}</span></td>
                <td>
                  <span className={styles.cellstack}>
                    {payment.isVoid ? <Badge tone="danger">Anulado</Badge> : <Badge tone="success">Válido</Badge>}
                    {payment.isVoid && payment.audit?.voidReason ? <small className={styles.voidr}>{payment.audit.voidReason}</small> : null}
                  </span>
                </td>
                <td className={dt.act}>
                  <ActionMenu portal label={`Acciones del pago N° ${payment.id}`} actions={[
                    { label: 'Ver recibo', icon: 'receipt', onSelect: () => navigate(`/payments/${payment.id}/recibo`) },
                    { label: 'Imprimir', icon: 'print', onSelect: () => navigate(`/payments/${payment.id}/recibo?imprimir=1`) },
                    ...(isAdmin && latest && payment.id === latest.id ? [{
                      label: 'Anular pago', icon: 'ban' as const, danger: true,
                      onSelect: () => setVoiding({ studentId, paymentId: payment.id, studentName, amountCents: payment.amountCents }),
                    }] : []),
                  ]} />
                </td>
              </tr>
            )) : <SkeletonRows rows={4} columns={7} />}
          </tbody>
        </table>
      </div>
    );
  }

  return (
    <div className="sx-table-wrap">
      <div className="sx-card-head" style={{ background: 'var(--surface)' }}>
        <div><h2>Historial de pagos</h2><p>Del más reciente al más antiguo, incluye anulados</p></div>
      </div>
      {body}
      {history.hasNextPage ? (
        <div className={`sx-pagination ${styles.pagination}`}>
          <p>{payments.length} pagos cargados</p>
          <Button size="sm" onClick={() => void history.fetchNextPage()} loading={history.isFetchingNextPage}>Ver más pagos</Button>
        </div>
      ) : null}
      <VoidPaymentModal target={voiding} onClose={() => setVoiding(null)} />
    </div>
  );
}
