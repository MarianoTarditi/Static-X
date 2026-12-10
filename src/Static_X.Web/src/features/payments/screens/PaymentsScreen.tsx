import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { Button, MetricCard, Skeleton, Tabs } from '@/components/ui';
import { businessToday, monthName, monthStart, monthTitle } from '@/lib/dates';
import { formatCount, formatMoney, formatTime } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useCollections, usePaymentSummary, useTransactions, type Collections } from '../api';
import { CoveragePanel, feeFilterFromParam } from '../components/CoveragePanel';
import { PriceCard } from '../components/PriceCard';
import { RegisterPaymentModal, type PaymentStudent } from '../components/RegisterPaymentModal';
import { TransactionsPanel, periodFromParam, type MethodFilter } from '../components/TransactionsPanel';
import { PAYMENT_METHODS, methodLabel } from '../fees';
import { changeText, previousStretch } from '../periods';
import styles from './PaymentsScreen.module.css';

const METHODS: MethodFilter[] = ['cash', 'transfer', 'card'];
const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;

/** Today's collections split by method (replaces the design's cash-desk card: the API has no cash closing). */
function TodayByMethod({ collections }: { collections?: Collections }) {
  return (
    <div className={`sx-card ${styles.cash}`}>
      <div className="sx-card-head"><div><h3>Cobrado hoy</h3><p>Por medio de pago, sin anulados</p></div></div>
      <div className="sx-card-body">
        {collections ? (
          <dl className="sx-summary">
            {PAYMENT_METHODS.map((method) => {
              const item = collections.methods.find((entry) => entry.method === method);
              const count = item?.validCount ?? 0;
              return (
                <span key={method} style={{ display: 'contents' }}>
                  <dt>{methodLabel(method)}<small>{plural(count, 'pago', 'pagos')}</small></dt>
                  <dd>{formatMoney(item?.validCents ?? 0)}</dd>
                </span>
              );
            })}
            <dt className={styles.tot}>Total</dt><dd className={styles.tot}>{formatMoney(collections.validCents)}</dd>
          </dl>
        ) : <div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={12} /><Skeleton width="100%" height={12} /><Skeleton width="100%" height={12} /></div>}
      </div>
    </div>
  );
}

/** Cobros: collections, payment table and tariff for GymAdmin; cuota table and registration for both staff roles. */
export function PaymentsScreen() {
  usePageTitle('Cobros');
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const [params, setParams] = useSearchParams();
  const view = isAdmin && params.get('vista') !== 'cuotas' ? 'payments' : 'coverage';
  const today = businessToday();
  const monthFrom = monthStart(today);
  const previous = previousStretch(today);
  const [registering, setRegistering] = useState<{ student: PaymentStudent | null } | null>(null);

  const summary = usePaymentSummary();
  const todayCollections = useCollections(today, today, isAdmin);
  const monthCollections = useCollections(monthFrom, today, isAdmin);
  const previousCollections = useCollections(previous.from, previous.to, isAdmin);
  const lastToday = useTransactions({ from: today, to: today, voidState: 'valid', pageSize: 1 }, isAdmin);

  const update = (changes: Record<string, string | null>) => {
    setParams((current) => {
      const next = new URLSearchParams(current);
      Object.entries(changes).forEach(([key, value]) => { if (value === null || value === '') next.delete(key); else next.set(key, value); });
      return next;
    }, { replace: true });
  };

  const month = monthCollections.data;
  const todays = todayCollections.data;
  const s = summary.data;
  const lastAt = lastToday.data?.items[0]?.registeredAt;
  const change = month && previousCollections.data ? changeText(month.validCents, previousCollections.data.validCents) : null;

  const headline = isAdmin
    ? month && todays
      ? `${monthTitle(today)} lleva ${formatMoney(month.validCents)} en ${plural(month.validCount, 'pago', 'pagos')}. Hoy ${todays.validCount === 1 ? 'va 1' : `van ${formatCount(todays.validCount)}`}.`
      : 'Cargando cobros…'
    : s ? `${plural(s.activeStudents, 'alumno activo', 'alumnos activos')}: ${formatCount(s.expired)} con la cuota vencida y ${formatCount(s.dueSoon)} por vencer.` : 'Cargando cuotas…';

  const showExpired = () => update({ vista: isAdmin ? 'cuotas' : null, cuota: 'vencidas', buscar: null, page: null });
  const metric = (value: number | undefined, format: (value: number) => string = formatCount) => (value === undefined ? <Skeleton width={120} height={28} /> : format(value));

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Cobros</h1><p>{headline}</p></div>
        <div className="sx-actions">
          <Button variant="primary" icon="card" onClick={() => setRegistering({ student: null })}>Registrar pago</Button>
        </div>
      </div>

      <section className={styles.g4} aria-label="Resumen de cobros">
        {isAdmin ? (
          <>
            <MetricCard label="Cobrado hoy" value={metric(todays?.validCents, formatMoney)}
              context={todays ? <small>{plural(todays.validCount, 'pago', 'pagos')}{lastAt ? `, el último a las ${formatTime(lastAt)}` : ''}</small> : undefined} />
            <MetricCard brand label={`Cobrado en ${monthName(today)}`} value={metric(month?.validCents, formatMoney)}
              context={<small>{change ? `${change.text} mismo tramo de ${monthName(previous.from)}` : month ? plural(month.validCount, 'pago', 'pagos') : ''}</small>} />
          </>
        ) : (
          <>
            <MetricCard label="Al día" value={metric(s?.current)} context={<small>alumnos con la cuota cubierta</small>} />
            <MetricCard label="Sin pagos" value={metric(s?.noValidPayment)} context={<small>fichas activas sin pagos válidos</small>} />
          </>
        )}
        <MetricCard label="Cuotas vencidas" value={metric(s?.expired)}
          context={<small>{s ? (s.expired === 1 ? 'alumno activo, ' : 'alumnos activos, ') : ''}<button type="button" className={styles.linkButton} onClick={showExpired}>ver la lista</button></small>} />
        <MetricCard label="Por vencer" value={metric(s?.dueSoon)}
          context={<small>{s?.estimatedRenewalCount ? <>{plural(s.estimatedRenewalCount, 'renovación', 'renovaciones')} antes de fin de mes{s.estimatedRenewalCents !== null ? <>, <span className={styles.nowrap}>{formatMoney(s.estimatedRenewalCents)}</span></> : null}</> : 'vencen en los próximos días'}</small>} />
      </section>

      <div className={styles.cols}>
        <div className={styles.main}>
          {isAdmin ? (
            <div className={styles.tabs}>
              <Tabs label="Vista de cobros" active={view} onChange={(next) => update({ vista: next === 'coverage' ? 'cuotas' : null, buscar: null, page: null })}
                items={[{ id: 'payments', label: 'Pagos' }, { id: 'coverage', label: 'Cuotas', count: s?.expired }]} />
            </div>
          ) : null}
          <div role="tabpanel" aria-label={view === 'payments' ? 'Pagos' : 'Cuotas'} style={{ minWidth: 0 }}>
            {view === 'payments' ? (
              <TransactionsPanel today={today} monthFrom={monthFrom} period={periodFromParam(params.get('periodo'))}
                method={(METHODS as string[]).includes(params.get('medio') ?? '') ? params.get('medio') as MethodFilter : 'all'}
                search={params.get('buscar') ?? ''} page={Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1)}
                todayCollections={todays} monthCollections={month} onChange={update} />
            ) : (
              <CoveragePanel fee={feeFilterFromParam(params.get('cuota'))} search={params.get('buscar') ?? ''}
                page={Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1)} onChange={update}
                onRegister={(student) => setRegistering({ student })} />
            )}
          </div>
        </div>
        <aside className={styles.side} aria-label="Caja y tarifa">
          {isAdmin ? <TodayByMethod collections={todays} /> : null}
          <PriceCard canEdit={isAdmin} />
        </aside>
      </div>

      {registering ? <RegisterPaymentModal open student={registering.student} onClose={() => setRegistering(null)} /> : null}
    </>
  );
}
