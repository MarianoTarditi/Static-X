import { useState, type ReactNode } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Badge, Button, EmptyState, FeeBadge, FeeStatus, Icon, Select, Skeleton } from '@/components/ui';
import { DataTable, type DataTableColumn } from '@/components/ui/DataTable';
import { useCurrentGymName } from '@/features/memberships/api';
import type { Coverage, Payment } from '@/features/payments/api';
import { methodLabel } from '@/features/payments/fees';
import { countLabel, useMyRoutine, useMyRoutines, useRoutineProgress, type Routine } from '@/features/routines/api';
import { RoutineView } from '@/features/routines/components/RoutineView';
import { daysBetween } from '@/lib/dates';
import { formatDate, formatMoney } from '@/lib/format';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { MY_PAYMENTS_PAGE_SIZE, useMyCoverage, useMyPaymentCount, useMyPayments, useMyProfile } from '../api';
import styles from './StudentApp.module.css';

const PERIOD_DAYS = 30;

/** Gradient coverage card (sx-coverage): days left, covered-until date and the elapsed part of the period. */
export function CoverageHero({ coverage }: { coverage: Coverage }) {
  const remaining = coverage.coverageEndExclusive ? daysBetween(coverage.businessDate, coverage.coverageEndExclusive) : null;
  let key: string; let value: string; let detail: string; let elapsed: number;
  if (coverage.status === FeeStatus.NoPayments || remaining === null || !coverage.paidThrough) {
    key = 'Tu cuota'; value = 'Sin pagos'; detail = 'Registrá tu primer pago en recepción para empezar.'; elapsed = 0;
  } else if (coverage.status === FeeStatus.Expired || remaining <= 0) {
    key = 'Cuota vencida'; value = 'Vencida'; detail = `Venció el ${formatDate(coverage.coverageEndExclusive!)}. Pagá en recepción para seguir entrenando.`; elapsed = 1;
  } else {
    key = coverage.status === FeeStatus.ExpiringSoon ? 'Cuota por vencer' : 'Cuota al día';
    value = countLabel(remaining, 'día', 'días');
    detail = `Cubierta hasta el ${formatDate(coverage.paidThrough)}`;
    elapsed = Math.min(1, Math.max(0, (PERIOD_DAYS - remaining) / PERIOD_DAYS));
  }
  return (
    <section className={`sx-coverage ${styles.coverage}`} aria-label="Estado de la cuota">
      <span className="k">{key}</span>
      <div className="v">{value}</div>
      <span className="s">{detail}</span>
      <div className="sx-meter" aria-hidden="true"><span style={{ width: `${Math.round(elapsed * 100)}%` }} /></div>
    </section>
  );
}

const blockedByFee = (error: unknown) => error instanceof ApiError && (error.status === 402 || error.status === 403);

function Retry({ title, error, onRetry }: { title: string; error: unknown; onRetry: () => void }) {
  return (
    <div className="sx-card" role="alert">
      <div className="sx-card-body">
        <p className={styles.note}><strong>{title}.</strong> {errorMessage(error)}</p>
        <Button size="sm" icon="refresh" style={{ marginTop: 12 }} onClick={onRetry}>Probar de nuevo</Button>
      </div>
    </div>
  );
}

/** Staff page head (sx-page-head): title, subtitle and optional actions. */
function PageHead({ title, subtitle, actions }: { title: string; subtitle: string; actions?: ReactNode }) {
  return (
    <div className="sx-page-head">
      <div><h1>{title}</h1><p>{subtitle}</p></div>
      {actions ? <div className="sx-actions">{actions}</div> : null}
    </div>
  );
}


/** Inicio: coverage and the routine entry point, in the staff two-column grid. */
export function StudentHomeScreen() {
  usePageTitle('Inicio');
  const gymName = useCurrentGymName();
  const profile = useMyProfile();
  const coverage = useMyCoverage();
  const routines = useMyRoutines();
  const firstName = profile.data?.nombre.trim() || '';
  const first = routines.data?.[0];
  const others = (routines.data?.length ?? 0) - 1;

  return (
    <>
      <PageHead title={firstName ? `Hola, ${firstName}` : 'Inicio'} subtitle={gymName ? `Tu entrenamiento en ${gymName}` : 'Tu cuota y tu rutina de un vistazo'} />
      <section className={styles.grid2}>
        {coverage.data ? <CoverageHero coverage={coverage.data} />
          : coverage.isError ? <Retry title="No pudimos cargar tu cuota" error={coverage.error} onRetry={() => void coverage.refetch()} />
            : <Skeleton width="100%" height={164} />}

        <div className="sx-card">
          <div className="sx-card-head">
            <div><h3>{others > 0 ? 'Tus rutinas' : 'Tu rutina'}</h3><p>{first && others > 0 ? `1 de ${routines.data!.length} rutinas` : 'Tu plan de entrenamiento'}</p></div>
            {first ? <Link className="sx-link" to="/app/rutina">{others > 0 ? 'Ver rutinas' : 'Ver rutina'}<Icon name="chevronRight" /></Link> : null}
          </div>
          <div className="sx-card-body">
            {routines.isPending ? <Skeleton width="100%" height={96} />
              : routines.isError ? (blockedByFee(routines.error)
                ? <p className={styles.note}>Tu rutina vuelve a estar disponible cuando registren el pago de tu cuota.</p>
                : <><p className={styles.note}><strong>No pudimos cargar tu rutina.</strong> {errorMessage(routines.error)}</p>
                  <Button size="sm" icon="refresh" style={{ marginTop: 12 }} onClick={() => void routines.refetch()}>Probar de nuevo</Button></>)
                : first ? (
                  <div className={styles.today}>
                    <strong>{first.name}</strong>
                    <span className="sx-meta">{countLabel(first.dayCount, 'día', 'días')}, {countLabel(first.exerciseCount, 'ejercicio', 'ejercicios')}</span>
                    <Link className={`sx-btn sx-btn--primary ${styles.start}`} to={`/app/rutina?rutina=${first.id}`}><Icon name="play" />Empezar</Link>
                  </div>
                ) : <p className={styles.note}>Tu entrenador todavía no te armó una rutina. Cuando la guarde, la vas a ver acá.</p>}
          </div>
        </div>
      </section>
    </>
  );
}


/** Mi rutina: day selector, progress and exercises. */
function StudentRoutineWithProgress({ routine, reload }: { routine: Routine; reload: () => void }) {
  const { progress, setCompletion } = useRoutineProgress(routine.id, routine.revision);
  const stale = progress.error instanceof ApiError && progress.error.status === 409;
  return (
    <>
      {progress.isPending ? <p role="status">Cargando el progreso de hoy…</p> : null}
      {progress.isError ? <div role="alert">
        <p>{stale ? 'La rutina cambió. Actualizala para ver tu progreso.' : 'No pudimos cargar el progreso de hoy.'}</p>
        <button type="button" className="sx-btn sx-btn--secondary" onClick={() => { reload(); void progress.refetch(); }}>Actualizar</button>
      </div> : null}
      {setCompletion.isError ? <p role="alert">No pudimos confirmar el cambio. Revisá el estado e intentá de nuevo.</p> : null}
      <RoutineView routine={routine} progress={{
        marks: progress.data?.marks,
        disabled: !progress.data || progress.isError || setCompletion.isPending,
        onSet: (day, exercise, completed) => {
          if (progress.data) setCompletion.mutate({ day, exercise, completed, businessDate: progress.data.businessDate });
        },
        // One PUT per exercise, in order; stops at the first failure and the error callout above reports it.
        onSetDay: async (day, exercises, completed) => {
          const businessDate = progress.data?.businessDate;
          if (!businessDate) return;
          for (const exercise of exercises) await setCompletion.mutateAsync({ day, exercise, completed, businessDate });
        },
      }} />
    </>
  );
}

export function StudentRoutineScreen() {
  usePageTitle('Mi rutina');
  const [params, setParams] = useSearchParams();
  const routines = useMyRoutines();
  const list = routines.data ?? [];
  const requested = Number(params.get('rutina'));
  const selectedId = list.some((item) => item.id === requested) ? requested : list[0]?.id ?? null;
  const routine = useMyRoutine(selectedId);
  const failure = routines.isError ? routines : routine.isError ? routine : null;
  const selected = list.find((item) => item.id === selectedId);
  const subtitle = list.length > 1 ? `${countLabel(list.length, 'rutina', 'rutinas')} asignadas` : selected?.name ?? 'Tu plan de entrenamiento';
  return (
    <>
      <PageHead title="Mi rutina" subtitle={subtitle} actions={list.length > 1 ? (
        <Select label="Rutina" value={String(selectedId)} options={list.map((item) => ({ value: String(item.id), label: item.name }))}
          onChange={(event) => setParams({ rutina: event.target.value }, { replace: true })} />
      ) : undefined} />
      {routines.isPending || (selectedId !== null && routine.isPending && !failure)
        ? <div className={styles.skel} aria-busy="true"><Skeleton width="100%" height={40} /><Skeleton width="100%" height={56} /><Skeleton width="100%" height={56} /><Skeleton width="100%" height={56} /></div>
        : failure ? (blockedByFee(failure.error)
          ? (
            <div className="sx-card">
              <EmptyState title="Tu rutina está en pausa" action={<Link className="sx-btn sx-btn--primary" to="/app/pagos"><Icon name="card" />Ver mis pagos</Link>}>
                Vuelve a estar disponible cuando registren el pago de tu cuota en recepción.
              </EmptyState>
            </div>
          ) : <Retry title="No pudimos cargar tu rutina" error={failure.error} onRetry={() => void failure.refetch()} />)
          : routine.data ? <StudentRoutineWithProgress key={`${routine.data.id}-${routine.data.revision}`} routine={routine.data} reload={() => void routine.refetch()} />
            : (
              <div className="sx-card">
                <EmptyState title="Todavía no tenés rutina">Tu entrenador te la arma desde su panel. Cuando la publique, la vas a ver acá.</EmptyState>
              </div>
            )}
    </>
  );
}

const PAYMENT_COLUMNS: DataTableColumn<Payment>[] = [
  { key: 'date', header: 'Fecha', cell: (payment) => <span className="sx-num">{formatDate(payment.paidOn)}</span> },
  { key: 'method', header: 'Medio de pago', cell: (payment) => methodLabel(payment.method) },
  { key: 'state', header: 'Estado', cell: (payment) => (payment.isVoid ? <Badge>Anulado</Badge> : <span className="sx-meta">Acreditado</span>) },
  { key: 'amount', header: 'Monto', numeric: true,
    cell: (payment) => <span className={`sx-amount${payment.isVoid ? ` ${styles.voided}` : ''}`}>{formatMoney(payment.amountCents)}</span> },
  { key: 'receipt', header: 'Recibo', hiddenHeader: true, width: '64px',
    cell: (payment) => (
      <Link to={`/app/pagos/${payment.id}/recibo`} className="sx-btn sx-btn--ghost sx-btn--icon"
        aria-label={`Ver el recibo N° ${payment.id} del ${formatDate(payment.paidOn)}`}><Icon name="chevronRight" /></Link>
    ) },
];

/** Mis pagos: current tariff, state, how to pay and the history without internal audit data. */
export function StudentPaymentsScreen() {
  usePageTitle('Mis pagos');
  const gymName = useCurrentGymName();
  const coverage = useMyCoverage();
  const [page, setPage] = useState(1);
  const payments = useMyPayments(page);
  const paymentCount = useMyPaymentCount();
  const totalPayments = paymentCount.data ?? 0;
  const data = coverage.data;
  return (
    <>
      <PageHead title="Mis pagos" subtitle={gymName ? `Tu cuota en ${gymName}` : 'Tu cuota y tu historial de pagos'} />
      <section className={styles.grid2}>
        {data ? (
          <div className="sx-card">
            <div className="sx-card-head"><div><h3>Tarifa vigente</h3><p>{data.pricePer30DaysCents !== null ? 'Cada 30 días' : 'Consultala en recepción'}</p></div><FeeBadge status={data.status} /></div>
            <div className="sx-card-body">
              <strong className={styles.price}>{data.pricePer30DaysCents !== null ? formatMoney(data.pricePer30DaysCents) : '—'}</strong>
              {data.paidThrough && data.status !== FeeStatus.Expired ? <p className={styles.note}>Tu cuota está cubierta hasta el {formatDate(data.paidThrough)}.</p> : null}
            </div>
          </div>
        ) : coverage.isError ? <Retry title="No pudimos cargar tu cuota" error={coverage.error} onRetry={() => void coverage.refetch()} />
          : <Skeleton width="100%" height={140} />}
        <div className="sx-card">
          <div className="sx-card-head"><div><h3>Cómo pagar</h3><p>Medios aceptados en recepción</p></div></div>
          <div className="sx-card-body">
            <p className={`sx-callout ${styles.callout}`}><Icon name="infoCircle" /><span>Pagás en recepción: efectivo, transferencia o tarjeta. El pago se acredita apenas lo registran.</span></p>
          </div>
        </div>
      </section>

      <DataTable<Payment>
        label="Historial de pagos" regionLabel="Historial de pagos"
        heading={<div><h3>Historial</h3><p>{paymentCount.data !== undefined ? countLabel(totalPayments, 'pago registrado', 'pagos registrados') : 'Cargando…'}</p></div>}
        columns={PAYMENT_COLUMNS} rows={payments.data} rowKey={(payment) => payment.id} skeletonRows={3}
        error={payments.isError ? <Retry title="No pudimos cargar tus pagos" error={payments.error} onRetry={() => void payments.refetch()} /> : undefined}
        empty={<EmptyState title="Sin pagos">Todavía no hay pagos registrados.</EmptyState>}
        pagination={totalPayments > MY_PAYMENTS_PAGE_SIZE ? { page, pageSize: MY_PAYMENTS_PAGE_SIZE, totalCount: totalPayments, noun: 'pagos', onPageChange: setPage } : null} />
    </>
  );
}
