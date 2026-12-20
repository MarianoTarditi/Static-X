import { useState, type ReactNode } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Avatar, Badge, Button, EmptyState, FeeBadge, FeeStatus, Icon, Pagination, Select, Skeleton } from '@/components/ui';
import { usePageReserve } from '@/components/ui/usePageReserve';
import { useAccount } from '@/app/SessionProvider';
import { useCurrentGymName } from '@/features/memberships/api';
import type { Coverage } from '@/features/payments/api';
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
/** Approximate height of one payment row, in px, used to keep the pagination bar fixed. */
const PAYMENT_ROW_HEIGHT = 64;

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
    <div className={styles.panel} role="alert">
      <p className={styles.note}><strong>{title}.</strong> {errorMessage(error)}</p>
      <Button size="sm" icon="refresh" style={{ marginTop: 12 }} onClick={onRetry}>Probar de nuevo</Button>
    </div>
  );
}

function Header({ eyebrow, title, avatar }: { eyebrow: ReactNode; title: string; avatar?: string }) {
  return (
    <div className={styles.hd}>
      <div><span className="sx-meta">{eyebrow}</span><h1>{title}</h1></div>
      {avatar ? <Link to="/account" className={styles.avatarLink} aria-label="Mi cuenta"><Avatar name={avatar} /></Link> : null}
    </div>
  );
}

/** Inicio: coverage and the routine entry point. */
export function StudentHomeScreen() {
  usePageTitle('Inicio');
  const account = useAccount();
  const profile = useMyProfile();
  const coverage = useMyCoverage();
  const routines = useMyRoutines();
  const firstName = profile.data?.nombre.trim() || '';
  const first = routines.data?.[0];
  const others = (routines.data?.length ?? 0) - 1;

  return (
    <div className={styles.scr}>
      <Header eyebrow="Hola," title={firstName || (profile.isPending ? '…' : 'Hola')} avatar={profile.data ? `${profile.data.nombre} ${profile.data.apellido}` : account.email} />
      {coverage.data ? <CoverageHero coverage={coverage.data} />
        : coverage.isError ? <Retry title="No pudimos cargar tu cuota" error={coverage.error} onRetry={() => void coverage.refetch()} />
          : <Skeleton width="100%" height={164} />}

      <div className={styles.sec}><h2>{others > 0 ? 'Tus rutinas' : 'Tu rutina'}</h2>{first ? <Link className="sx-link" to="/app/rutina">{others > 0 ? 'Ver rutinas' : 'Ver rutina'}</Link> : null}</div>
      {routines.isPending ? <Skeleton width="100%" height={132} />
        : routines.isError ? (blockedByFee(routines.error)
          ? <div className={styles.panel}><p className={styles.note}>Tu rutina vuelve a estar disponible cuando registren el pago de tu cuota.</p></div>
          : <Retry title="No pudimos cargar tu rutina" error={routines.error} onRetry={() => void routines.refetch()} />)
          : first ? (
            <div className={styles.today}>
              <span className={styles.dl}>{others > 0 ? `1 de ${routines.data.length} rutinas` : 'Tu plan de entrenamiento'}</span>
              <strong>{first.name}</strong>
              <span className="sx-meta">{countLabel(first.dayCount, 'día', 'días')}, {countLabel(first.exerciseCount, 'ejercicio', 'ejercicios')}</span>
              <Link className={`sx-btn sx-btn--primary ${styles.start}`} to={`/app/rutina?rutina=${first.id}`}><Icon name="play" />Empezar</Link>
            </div>
          ) : <div className={styles.panel}><p className={styles.note}>Tu entrenador todavía no te armó una rutina. Cuando la guarde, la vas a ver acá.</p></div>}

    </div>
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
  return (
    <div className={styles.scr}>
      <Header eyebrow={list.length > 1 ? countLabel(list.length, 'rutina', 'rutinas') : selected?.name ?? 'Tu plan de entrenamiento'} title="Mi rutina" />
      {list.length > 1 ? (
        <Select label="Rutina" value={String(selectedId)} options={list.map((item) => ({ value: String(item.id), label: item.name }))}
          onChange={(event) => setParams({ rutina: event.target.value }, { replace: true })} />
      ) : null}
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
    </div>
  );
}

/** Mis pagos: current tariff, state, how to pay and the history without internal audit data. */
export function StudentPaymentsScreen() {
  usePageTitle('Mis pagos');
  const gymName = useCurrentGymName();
  const coverage = useMyCoverage();
  const [page, setPage] = useState(1);
  const payments = useMyPayments(page);
  const paymentCount = useMyPaymentCount();
  const totalPayments = paymentCount.data ?? 0;
  // Several pages keep the list at a full page's height so the pagination bar never moves on the last page.
  const { attach: attachReserve, style: reserveStyle } = usePageReserve({ enabled: totalPayments > MY_PAYMENTS_PAGE_SIZE,
    pageSize: MY_PAYMENTS_PAGE_SIZE, rowCount: payments.data?.length, rowHeight: PAYMENT_ROW_HEIGHT });
  const data = coverage.data;
  return (
    <div className={styles.scr}>
      <Header eyebrow={gymName ?? 'Tu gimnasio'} title="Mis pagos" />
      {data ? (
        <div className={styles.sumcard}>
          <div>
            <span className="sx-meta">Tarifa vigente</span>
            <strong>{data.pricePer30DaysCents !== null ? formatMoney(data.pricePer30DaysCents) : '—'}</strong>
            <span className="sx-meta">{data.pricePer30DaysCents !== null ? 'cada 30 días' : 'Consultala en recepción'}</span>
          </div>
          <FeeBadge status={data.status} />
        </div>
      ) : coverage.isError ? <Retry title="No pudimos cargar tu cuota" error={coverage.error} onRetry={() => void coverage.refetch()} />
        : <Skeleton width="100%" height={108} />}
      {data && data.paidThrough && data.status !== FeeStatus.Expired ? <p className={styles.note}>Tu cuota está cubierta hasta el {formatDate(data.paidThrough)}.</p> : null}
      <p className={`sx-callout ${styles.callout}`}><Icon name="infoCircle" /><span>Pagás en recepción: efectivo, transferencia o tarjeta. El pago se acredita apenas lo registran.</span></p>

      <div className={styles.sec}><h2>Historial</h2></div>
      {payments.isPending ? <div className={styles.skel} aria-busy="true"><Skeleton width="100%" height={60} /><Skeleton width="100%" height={60} /><Skeleton width="100%" height={60} /></div>
        : payments.isError ? <Retry title="No pudimos cargar tus pagos" error={payments.error} onRetry={() => void payments.refetch()} />
          : payments.data.length === 0 ? <div className={styles.panel}><p className={styles.note}>Todavía no hay pagos registrados.</p></div>
            : (<>
              <div ref={attachReserve} style={reserveStyle}>
              <ul className={styles.pl}>
                {payments.data.map((payment) => (
                  <li key={payment.id}>
                    <span className={styles.pi}><Icon name="receipt" /></span>
                    <span className={styles.et}><strong>{formatDate(payment.paidOn)}</strong><small>{methodLabel(payment.method)}{payment.isVoid ? ', anulado' : ''}</small></span>
                    {payment.isVoid ? <Badge>Anulado</Badge> : null}
                    <span className={`sx-amount${payment.isVoid ? ` ${styles.voided}` : ''}`}>{formatMoney(payment.amountCents)}</span>
                    <Link to={`/app/pagos/${payment.id}/recibo`} className="sx-btn sx-btn--ghost sx-btn--icon"
                      aria-label={`Ver el recibo N° ${payment.id} del ${formatDate(payment.paidOn)}`}><Icon name="chevronRight" /></Link>
                  </li>
                ))}
              </ul>
              </div>
              {totalPayments > MY_PAYMENTS_PAGE_SIZE ? (
                <Pagination page={page} pageSize={MY_PAYMENTS_PAGE_SIZE} totalCount={totalPayments} noun="pagos" onPageChange={setPage} />
              ) : null}
            </>)}
    </div>
  );
}
