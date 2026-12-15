import { useState, type ReactNode } from 'react';
import { useIsMutating } from '@tanstack/react-query';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Button, EmptyState, Icon, Skeleton, useToast } from '@/components/ui';
import type { IconName } from '@/components/ui/Icon';
import { PriceCard } from '@/features/payments/components/PriceCard';
import { formatCount, formatDate, formatMoney, formatTime } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import {
  PROFILE_MUTATION, SETUP_STEPS, STUDENT_PAYMENTS_MUTATION, settingsError, useGymProfile, useGymSetup, usePlans, useSettingsMutations,
  useStudentPaymentSettings, type GymSetup,
} from '../api';
import { formatBasisPoints } from '../labels';
import { LogoEditor } from '../components/LogoEditor';
import { PlansPanel } from '../components/PlansPanel';
import { ProfileForm } from '../components/ProfileForm';
import { StudentImport } from '../components/StudentImport';
import { StudentPaymentsForm } from '../components/StudentPaymentsForm';
import shared from '../components/GymSettings.module.css';
import styles from './Setup.module.css';

/** Wizard views, in cursor order: Profile, Plans, Payments, Review (optional Excel import) and Completed. */
const STEPS: Array<{ title: string; rail: string; detail: string; lead: string }> = [
  { title: 'Tu gimnasio', rail: 'Tu gimnasio', detail: 'Nombre, logo y contacto', lead: 'Así te reconocen tus alumnos y tu equipo. Todo se puede cambiar después en Configuración.' },
  { title: 'Planes y precios', rail: 'Planes y precios', detail: 'Lo que pagan tus alumnos', lead: 'Cargá la tarifa general y, si querés, planes con su propio precio por cuota.' },
  { title: 'Cobros', rail: 'Cobros', detail: 'Inscripción y descuentos', lead: 'Elegí si cobrás inscripción y si hacés descuento por pago en efectivo.' },
  { title: 'Tus alumnos', rail: 'Alumnos', detail: 'Importalos desde Excel, opcional', lead: 'Subí un Excel con tus alumnos. Antes de importar te mostramos cómo queda cada fila.' },
  { title: 'Listo', rail: 'Listo', detail: 'Próximos pasos', lead: '' },
];
const LAST = STEPS.length - 1;
const REVIEW = SETUP_STEPS.indexOf('Review');

function Wizard({ setup }: { setup: GymSetup }) {
  const navigate = useNavigate();
  const toast = useToast();
  const [params] = useSearchParams();
  const { saveSetup } = useSettingsMutations();
  const profile = useGymProfile();
  const plans = usePlans(false);
  const payments = useStudentPaymentSettings();
  const savingProfile = useIsMutating({ mutationKey: PROFILE_MUTATION }) > 0;
  const savingPayments = useIsMutating({ mutationKey: STUDENT_PAYMENTS_MUTATION }) > 0;
  const saved = SETUP_STEPS.indexOf(setup.step);
  const [view, setView] = useState(() => (params.get('paso') === 'alumnos' && saved >= REVIEW ? REVIEW : saved));
  const [imported, setImported] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const name = profile.data?.effectiveDisplayName ?? 'tu gimnasio';
  const step = STEPS[view]!;

  /** Moves forward, persisting the cursor only when it advances past the saved step. */
  const go = async (target: number) => {
    setError(null);
    if (target <= saved) { setView(target); return; }
    try {
      await saveSetup.mutateAsync(SETUP_STEPS[target]!);
      setView(target);
      if (target === LAST) toast({ tone: 'success', title: 'Configuración inicial terminada' });
    } catch (failure) {
      if (!isAbort(failure)) setError(settingsError(failure, 'No pudimos guardar tu avance. Probá de nuevo.'));
    }
  };

  const activePlans = plans.data?.length ?? null;
  const footer = (primary: ReactNode, meta?: ReactNode) => (
    <footer className={styles.foot}>
      {view > 0 ? <Button icon="chevronLeft" onClick={() => { setError(null); setView(view - 1); }}>Atrás</Button> : null}
      {meta ? <span className="sx-meta">{meta}</span> : null}
      {primary}
    </footer>
  );

  return (
    <div className={styles.page}>
      <header className={styles.top}>
        <span className={`sx-sidebar-brand ${styles.brand}`}><img src="/brand/static-x-mark.svg" alt="" />Static-X</span>
        {setup.updatedAt ? <span className={styles.saved}><Icon name="check" />Avance guardado el {formatDate(setup.updatedAt, { short: true })} a las {formatTime(setup.updatedAt)}</span> : null}
        <Button size="sm" variant="ghost" className={styles.later} onClick={() => navigate(saved === LAST ? '/configuracion' : '/dashboard')}>{saved === LAST ? 'Ir a Configuración' : 'Seguir después'}</Button>
      </header>
      <div className={styles.grid}>
        <aside className={styles.rail} aria-label="Pasos de la configuración">
          <h2>Configurá {name}</h2>
          <p>Lo básico para empezar a cobrar. Todo se puede cambiar después.</p>
          <div className={styles.progress}>
            <div className="sx-meter" role="progressbar" aria-label="Avance de la configuración" aria-valuemin={0} aria-valuemax={LAST} aria-valuenow={saved}>
              <span style={{ width: `${(saved / LAST) * 100}%` }} />
            </div>
          </div>
          <ol className={styles.steps}>
            {STEPS.map((item, index) => {
              const done = index < saved || saved === LAST;
              const current = index === view;
              const reachable = index <= saved;
              const className = [styles.step, done ? styles.done : '', current ? styles.current : ''].filter(Boolean).join(' ');
              const content = (
                <>
                  <span className={styles.dot} aria-hidden="true">{done && !current ? <Icon name="checkBold" /> : index + 1}</span>
                  <span><strong>{item.rail}</strong><small>{item.detail}</small></span>
                  <em>{done ? 'Hecho' : current ? 'Ahora' : ''}</em>
                </>
              );
              return (
                <li key={item.rail} className={className} aria-current={current ? 'step' : undefined}>
                  {reachable && !current
                    ? <button type="button" className={styles.stepButton} onClick={() => { setError(null); setView(index); }}>{content}</button>
                    : <span className={styles.stepButton}>{content}</span>}
                </li>
              );
            })}
          </ol>
        </aside>

        <main className={styles.main}>
          {view < LAST ? (
            <>
              <span className="sx-eyebrow">Paso {view + 1} de {STEPS.length}{view === REVIEW ? ', opcional' : ''}</span>
              <h1>{step.title}</h1>
              <p className={styles.lead}>{step.lead}</p>
            </>
          ) : null}

          {view === 0 ? (
            <>
              <div className={shared.logoRow}>
                <LogoEditor name={name} />
                <ProfileForm id="setup-profile" showSubmit={false} onSaved={() => void go(1)} />
              </div>
              {footer(<Button type="submit" form="setup-profile" variant="primary" loading={savingProfile || saveSetup.isPending}>Siguiente: planes<Icon name="chevronRight" /></Button>)}
            </>
          ) : null}

          {view === 1 ? (
            <>
              <PriceCard canEdit />
              <PlansPanel />
              {footer(
                <Button variant="primary" onClick={() => void go(2)} loading={saveSetup.isPending}>Siguiente: cobros<Icon name="chevronRight" /></Button>,
                activePlans === null ? null : activePlans === 0 ? 'Sin planes: todos pagan la tarifa general' : `${formatCount(activePlans)} ${activePlans === 1 ? 'plan activo' : 'planes activos'}`,
              )}
            </>
          ) : null}

          {view === 2 ? (
            <>
              <StudentPaymentsForm id="setup-payments" showSubmit={false} onSaved={() => void go(3)} />
              <div className="sx-callout">
                <Icon name="scan" />
                <span>Cobrás en efectivo, transferencia o tarjeta. El aviso de vencimiento del check-in se configura en{' '}
                  <Link to="/recepcion">Recepción</Link>.</span>
              </div>
              {footer(<Button type="submit" form="setup-payments" variant="primary" loading={savingPayments || saveSetup.isPending}>Siguiente: alumnos<Icon name="chevronRight" /></Button>)}
            </>
          ) : null}

          {view === REVIEW ? (
            <>
              <StudentImport onImported={(count) => setImported((total) => total + count)} />
              {footer(saved === LAST
                ? <Button variant="primary" onClick={() => setView(LAST)}>Volver al resumen</Button>
                : <Button variant="primary" onClick={() => void go(LAST)} loading={saveSetup.isPending}>Terminar configuración</Button>,
              saved === LAST ? null : 'Podés importar alumnos ahora o más adelante')}
            </>
          ) : null}

          {view === LAST ? (
            <div className={styles.done}>
              <div className={styles.hero}>
                <span className={styles.burst}><Icon name="checkBold" /></span>
                <div><span className="sx-eyebrow">Configuración inicial terminada</span><h1>{name} ya puede cobrar</h1></div>
              </div>
              <ul className={styles.summary}>
                <li><Icon name="success" /><span>{activePlans === null ? 'Planes' : activePlans === 0 ? 'Sin planes: todos los alumnos pagan la tarifa general' : <><b>{formatCount(activePlans)}</b> {activePlans === 1 ? 'plan activo' : 'planes activos'}</>}</span></li>
                <li><Icon name="success" /><span>{!payments.data ? 'Cobros' : <>
                  {payments.data.enrollmentFeeCents > 0 ? <>Inscripción de <b>{formatMoney(payments.data.enrollmentFeeCents)}</b></> : 'Sin inscripción'}
                  {payments.data.cashDiscountBasisPoints > 0 ? <>, <b>{formatBasisPoints(payments.data.cashDiscountBasisPoints)}</b> de descuento en efectivo</> : ', sin descuento en efectivo'}
                </>}</span></li>
                {imported > 0 ? <li><Icon name="success" /><span><b>{formatCount(imported)}</b> {imported === 1 ? 'alumno importado' : 'alumnos importados'}</span></li> : null}
              </ul>
              <span className="sx-label">Sigamos</span>
              <div className={styles.next}>
                <NextLink to="/recepcion/modo" icon="scan" title="Abrir recepción" detail="En la computadora, para registrar ingresos por DNI" />
                <NextLink to="/trainers" icon="userPlus" title="Invitá a tu equipo" detail="Entrenadores, con su propio usuario" />
                <button type="button" className={styles.nx} onClick={() => setView(REVIEW)}>
                  <Icon name="sheet" /><span><strong>Importá alumnos desde Excel</strong><small>Cuando quieras, también después de terminar</small></span><Icon name="chevronRight" />
                </button>
              </div>
              <Button variant="primary" className={styles.cta} onClick={() => navigate('/dashboard')}>Ir al panel</Button>
            </div>
          ) : null}
          {error ? <p className={shared.err} role="alert">{error}</p> : null}
        </main>
      </div>
    </div>
  );
}

function NextLink({ to, icon, title, detail }: { to: string; icon: IconName; title: string; detail: string }) {
  return <Link to={to} className={styles.nx}><Icon name={icon} /><span><strong>{title}</strong><small>{detail}</small></span><Icon name="chevronRight" /></Link>;
}

/** Resumable gym setup (GET/PUT /api/gym/settings/setup): the cursor is shared by the gym's administrators. */
export function SetupScreen() {
  usePageTitle('Configuración inicial');
  const setup = useGymSetup();
  if (setup.isError) {
    return (
      <div className={styles.page}>
        <div className={styles.state}>
          <EmptyState title="No pudimos abrir la configuración inicial" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => void setup.refetch()}>Reintentar</Button>}>
            {settingsError(setup.error)}
          </EmptyState>
        </div>
      </div>
    );
  }
  if (!setup.data) {
    return (
      <div className={styles.page} aria-busy="true">
        <div className={styles.state}><Skeleton width="40%" height={28} /><Skeleton width="100%" height={160} /></div>
      </div>
    );
  }
  return <Wizard setup={setup.data} />;
}
