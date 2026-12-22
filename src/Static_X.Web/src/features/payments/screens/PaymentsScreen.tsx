import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { Button, MetricCard, Skeleton, Tabs } from '@/components/ui';
import { businessToday, monthName, monthStart, monthTitle } from '@/lib/dates';
import { formatCount, formatMoney, formatTime } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useCollections, usePaymentSummary, useTransactions } from '../api';
import { CashDesk } from '../components/CashDesk';
import { CoveragePanel, feeFilterFromParam } from '../components/CoveragePanel';
import { PriceCard } from '../components/PriceCard';
import { RegisterPaymentModal, type PaymentStudent } from '../components/RegisterPaymentModal';
import { TransactionsPanel, periodFromParam, rangeFromParams, sortFromParams, type MethodFilter } from '../components/TransactionsPanel';
import { changeText, previousStretch } from '../periods';
import styles from './PaymentsScreen.module.css';

const METHODS: MethodFilter[] = ['cash', 'transfer'];
const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;

/** Cobros: collections, payment table and tariff for GymAdmin; cuota table for staff who can see payments, registration with Payments:Create. */
export function PaymentsScreen() {
  usePageTitle('Cobros');
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const canRegister = useCan().can(Module.Payments, Action.Create);
  const [params, setParams] = useSearchParams();
  const view = isAdmin && params.get('vista') !== 'cuotas' ? 'payments' : 'coverage';
  const today = businessToday();
  const monthFrom = monthStart(today);
  const previous = previousStretch(today);
  const range = rangeFromParams(params.get('desde'), params.get('hasta'));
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
  const tabs = isAdmin ? (
    <Tabs label="Vista de cobros" active={view} onChange={(next) => update({ vista: next === 'coverage' ? 'cuotas' : null, buscar: null, desde: null, hasta: null, page: null, orden: null, dir: null })}
      items={[{ id: 'payments', label: 'Pagos' }, { id: 'coverage', label: 'Cuotas', count: s?.expired }]} />
  ) : undefined;
  const metric = (value: number | undefined, format: (value: number) => string = formatCount) => (value === undefined ? <Skeleton width={120} height={28} /> : format(value));

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Cobros</h1><p>{headline}</p></div>
        {canRegister ? (
          <div className="sx-actions">
            <Button variant="primary" icon="card" onClick={() => setRegistering({ student: null })}>Registrar pago</Button>
          </div>
        ) : null}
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
          {/* The tabs live inside the table card so its top edge lines up with the aside (Caja de hoy / Tarifa). */}
          <div role={isAdmin ? 'tabpanel' : undefined} aria-label={isAdmin ? (view === 'payments' ? 'Pagos' : 'Cuotas') : undefined} className={styles.panel}>
            {view === 'payments' ? (
              <TransactionsPanel heading={tabs} today={today} monthFrom={monthFrom} period={range ? 'range' : periodFromParam(params.get('periodo'))} range={range}
                method={(METHODS as string[]).includes(params.get('medio') ?? '') ? params.get('medio') as MethodFilter : 'all'}
                search={params.get('buscar') ?? ''} page={Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1)}
                sort={sortFromParams(params.get('orden'), params.get('dir'))}
                todayCollections={todays} monthCollections={month} onChange={update} />
            ) : (
              <CoveragePanel heading={tabs} fee={feeFilterFromParam(params.get('cuota'))} search={params.get('buscar') ?? ''}
                page={Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1)} onChange={update}
                onRegister={canRegister ? (student) => setRegistering({ student }) : undefined} />
            )}
          </div>
        </div>
        <aside className={styles.side} aria-label="Caja y tarifa">
          {isAdmin ? <CashDesk /> : null}
          <PriceCard canEdit={isAdmin} />
        </aside>
      </div>

      {registering ? <RegisterPaymentModal open student={registering.student} onClose={() => setRegistering(null)} /> : null}
    </>
  );
}
