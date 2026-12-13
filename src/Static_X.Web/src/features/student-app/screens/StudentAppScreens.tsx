import { useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { Avatar, Badge, Button, EmptyState, FeeBadge, FeeStatus, Icon, Skeleton } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { useCurrentGymName } from '@/features/memberships/api';
import type { Coverage } from '@/features/payments/api';
import { methodLabel } from '@/features/payments/fees';
import { countLabel, dayTitle, useMyRoutine, useRoutineProgress, type Routine } from '@/features/routines/api';
import { RoutineView } from '@/features/routines/components/RoutineView';
import { useVideos, type LibraryVideo } from '@/features/videos/api';
import { VideoPlayerModal } from '@/features/videos/components/VideoModals';
import { VideoLibraryScreen } from '@/features/videos/screens/VideoLibraryScreen';
import { daysBetween } from '@/lib/dates';
import { formatDate, formatMoney } from '@/lib/format';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useMyCoverage, useMyPayments, useMyProfile } from '../api';
import { FeeReminderConsentCard } from './FeeReminderConsentCard';
import styles from './StudentApp.module.css';

const PERIOD_DAYS = 30;
const TONES = [styles.t0, styles.t1, styles.t2];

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

/** Inicio: coverage, the routine entry point and the gym's videos. */
export function StudentHomeScreen() {
  usePageTitle('Inicio');
  const account = useAccount();
  const profile = useMyProfile();
  const coverage = useMyCoverage();
  const routine = useMyRoutine();
  const videos = useVideos();
  const [playing, setPlaying] = useState<LibraryVideo | null>(null);
  const firstName = profile.data?.nombre.trim() || '';
  const firstDay = routine.data?.days[0];

  return (
    <div className={styles.scr}>
      <Header eyebrow="Hola," title={firstName || (profile.isPending ? '…' : 'Hola')} avatar={profile.data ? `${profile.data.nombre} ${profile.data.apellido}` : account.email} />
      {coverage.data ? <CoverageHero coverage={coverage.data} />
        : coverage.isError ? <Retry title="No pudimos cargar tu cuota" error={coverage.error} onRetry={() => void coverage.refetch()} />
          : <Skeleton width="100%" height={164} />}
      <Link className={`sx-btn sx-btn--secondary ${styles.start}`} to="/app/pase"><Icon name="scan" />Mi pase de entrada</Link>

      <div className={styles.sec}><h2>Tu rutina</h2>{routine.data ? <Link className="sx-link" to="/app/rutina">Ver rutina</Link> : null}</div>
      {routine.isPending ? <Skeleton width="100%" height={132} />
        : routine.isError ? (blockedByFee(routine.error)
          ? <div className={styles.panel}><p className={styles.note}>Tu rutina vuelve a estar disponible cuando registren el pago de tu cuota.</p></div>
          : <Retry title="No pudimos cargar tu rutina" error={routine.error} onRetry={() => void routine.refetch()} />)
          : firstDay && routine.data ? (
            <div className={styles.today}>
              <span className={styles.dl}>{routine.data.title?.trim() || `Día 1 de ${routine.data.days.length}`}</span>
              <strong>{dayTitle(firstDay, 0)}</strong>
              <span className="sx-meta">{countLabel(routine.data.days.length, 'día', 'días')}, {countLabel(firstDay.exercises.length, 'ejercicio', 'ejercicios')} el primero</span>
              <Link className={`sx-btn sx-btn--primary ${styles.start}`} to="/app/rutina"><Icon name="play" />Empezar</Link>
            </div>
          ) : <div className={styles.panel}><p className={styles.note}>Tu entrenador todavía no te armó una rutina. Cuando la guarde, la vas a ver acá.</p></div>}

      {videos.data && videos.data.length > 0 ? (
        <>
          <div className={styles.sec}><h2>Videos del gimnasio</h2><Link className="sx-link" to="/app/videos">Ver todos</Link></div>
          <div className={styles.hs}>
            {videos.data.slice(0, 3).map((video, index) => (
              <button key={video.id} type="button" className={`${styles.vt} ${TONES[index % 3]}`} aria-label={`Reproducir ${video.title}`} onClick={() => setPlaying(video)}>
                <Icon name="play" />
              </button>
            ))}
          </div>
        </>
      ) : null}
      {playing ? <VideoPlayerModal video={playing} onClose={() => setPlaying(null)} /> : null}
    </div>
  );
}

/** Mi rutina: day selector, progress and exercises. */
function StudentRoutineWithProgress({ routine, reload }: { routine: Routine; reload: () => void }) {
  const { progress, setCompletion } = useRoutineProgress(routine.revision);
  const stale = progress.error instanceof ApiError && progress.error.status === 409;
  return (
    <>
      {progress.isPending ? <p role="status">Cargando el progreso de hoy…</p> : null}
      {progress.isError ? <div role="alert">
        <p>{stale ? 'La rutina cambió. Actualízala para ver tu progreso.' : 'No se pudo cargar el progreso de hoy.'}</p>
        <button type="button" className="sx-btn sx-btn--secondary" onClick={() => { reload(); void progress.refetch(); }}>Actualizar</button>
      </div> : null}
      {setCompletion.isError ? <p role="alert">No se pudo confirmar el cambio. Revisa el estado e inténtalo de nuevo.</p> : null}
      <RoutineView routine={routine} progress={{
        marks: progress.data?.marks,
        disabled: !progress.data || progress.isError || setCompletion.isPending,
        onSet: (day, exercise, completed) => {
          if (progress.data) setCompletion.mutate({ day, exercise, completed, businessDate: progress.data.businessDate });
        },
      }} />
    </>
  );
}

export function StudentRoutineScreen() {
  usePageTitle('Mi rutina');
  const routine = useMyRoutine();
  return (
    <div className={styles.scr}>
      <Header eyebrow={routine.data?.title?.trim() || 'Tu plan de entrenamiento'} title="Mi rutina" />
      {routine.isPending ? <div className={styles.skel} aria-busy="true"><Skeleton width="100%" height={40} /><Skeleton width="100%" height={56} /><Skeleton width="100%" height={56} /><Skeleton width="100%" height={56} /></div>
        : routine.isError ? (blockedByFee(routine.error)
          ? (
            <div className="sx-card">
              <EmptyState title="Tu rutina está en pausa" action={<Link className="sx-btn sx-btn--primary" to="/app/pagos"><Icon name="card" />Ver mis pagos</Link>}>
                Vuelve a estar disponible cuando registren el pago de tu cuota en recepción.
              </EmptyState>
            </div>
          ) : <Retry title="No pudimos cargar tu rutina" error={routine.error} onRetry={() => void routine.refetch()} />)
          : routine.data ? <StudentRoutineWithProgress key={routine.data.revision} routine={routine.data} reload={() => void routine.refetch()} />
            : (
              <div className="sx-card">
                <EmptyState title="Todavía no tenés rutina">Tu entrenador te la arma desde su panel. Cuando la guarde, la vas a ver acá.</EmptyState>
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
  const payments = useMyPayments();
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

      <FeeReminderConsentCard />
      <div className={styles.sec}><h2>Historial</h2></div>
      {payments.isPending ? <div className={styles.skel} aria-busy="true"><Skeleton width="100%" height={60} /><Skeleton width="100%" height={60} /><Skeleton width="100%" height={60} /></div>
        : payments.isError ? <Retry title="No pudimos cargar tus pagos" error={payments.error} onRetry={() => void payments.refetch()} />
          : payments.data.length === 0 ? <div className={styles.panel}><p className={styles.note}>Todavía no hay pagos registrados.</p></div>
            : (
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
            )}
    </div>
  );
}

/** Videos inside the student frame. */
export function StudentVideosScreen() {
  return <div className={styles.videos}><VideoLibraryScreen /></div>;
}
