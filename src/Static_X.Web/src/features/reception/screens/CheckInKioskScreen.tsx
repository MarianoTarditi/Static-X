import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { Avatar, Button, Icon } from '@/components/ui';
import type { IconName } from '@/components/ui/Icon';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { useCurrentGymName } from '@/features/memberships/api';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import { methodIcon, methodLabel } from '@/features/payments/fees';
import { formatCount, formatMoney, formatTime } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { isChargeableReason, useReceptionHistory, useReceptionSummary } from '../api';
import type { CoverageTone } from '../labels';
import { DeviceLinkControl } from '../components/DeviceLinkControl';
import { StudentSearch } from '../components/StudentSearch';
import { useDeviceHeartbeat } from '../deviceLink';
import { useAttemptFlow } from '../components/useAttemptFlow';
import { useOutcomeView } from '../components/useOutcomeView';
import styles from './CheckInKiosk.module.css';

/** Seconds before an admitted result returns to the idle screen (CheckInScreen: 4 s al día, 6 s por vencer). */
const AUTO_RETURN: Record<CoverageTone, number | null> = { ok: 4, warn: 6, bad: null };
const BURST: Record<CoverageTone, IconName> = { ok: 'check', warn: 'alert', bad: 'lock' };
const INVALID_PASS_RETURN = 6;

function useClock() {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 15_000);
    return () => window.clearInterval(timer);
  }, []);
  return now;
}

/** Counts down and calls `onDone`; restarts whenever `key` changes and stops while `paused`. */
function useCountdown(seconds: number | null, key: unknown, paused: boolean, onDone: () => void) {
  const [tick, setTick] = useState<{ key: unknown; elapsed: number }>({ key, elapsed: 0 });
  const done = useRef(onDone);
  useEffect(() => { done.current = onDone; });
  useEffect(() => {
    if (seconds === null || paused) return;
    let elapsed = 0;
    const timer = window.setInterval(() => {
      elapsed += 1;
      if (elapsed >= seconds) { window.clearInterval(timer); done.current(); return; }
      setTick({ key, elapsed });
    }, 1000);
    return () => window.clearInterval(timer);
  }, [seconds, key, paused]);
  if (seconds === null) return null;
  return seconds - (tick.key === key ? tick.elapsed : 0);
}

/** Recent admitted names and today's admissions (the history and summary are GymAdmin-only reads). */
function Recent() {
  const history = useReceptionHistory(1);
  const summary = useReceptionSummary();
  const admitted = history.data?.items.filter((item) => item.admitted).slice(0, 4) ?? [];
  if (!summary.data) return null;
  return (
    <div className={styles.recent}>
      {admitted.length > 0 ? (
        <span className="sx-avatar-group" aria-hidden="true">
          {admitted.map((item) => <Avatar key={item.id} name={item.studentName} size="sm" />)}
        </span>
      ) : null}
      <span className="sx-meta">{formatCount(summary.data.admittedAttempts)} {summary.data.admittedAttempts === 1 ? 'ingreso hoy' : 'ingresos hoy'}</span>
    </div>
  );
}

/**
 * Reception mode (CheckInScreen): landscape tablet surface. A QR reader that types the pass (keyboard wedge) or a
 * name search records the attempt; the server decides and the panel shows the cuota word and the verdict.
 */
export function CheckInKioskScreen() {
  usePageTitle('Modo recepción');
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const gymName = useCurrentGymName();
  const now = useClock();
  const device = useDeviceHeartbeat();
  const flow = useAttemptFlow();
  const view = useOutcomeView(flow.outcome);
  const [pass, setPass] = useState('');
  const passRef = useRef<HTMLInputElement>(null);

  const tone: CoverageTone | null = view ? view.headline.tone : flow.failure === 'invalidPass' ? 'bad' : null;
  const autoSeconds = view ? AUTO_RETURN[view.headline.tone] : flow.failure === 'invalidPass' ? INVALID_PASS_RETURN : null;
  const reset = () => { flow.reset(); window.setTimeout(() => passRef.current?.focus(), 0); };
  const left = useCountdown(autoSeconds, flow.outcome ?? flow.failure, flow.charging !== null || flow.busy, reset);

  const submitPass = (event: FormEvent) => {
    event.preventDefault();
    const value = pass.trim();
    setPass('');
    if (value) void flow.redeem(value);
  };

  const chargeable = flow.outcome !== null && !flow.outcome.receipt.admitted && isChargeableReason(flow.outcome.receipt.reason);
  const name = view?.name ?? 'Alumno';
  const payment = flow.outcome?.payment ?? null;
  const showResult = tone !== null && (view !== null || flow.failure === 'invalidPass');

  return (
    <div className={`sx ${styles.kiosk}`}>
      <header className={styles.tb}>
        <span className={styles.brand}><img src="/brand/static-x-mark.svg" alt="" />{gymName ?? 'Static-X'}</span>
        <span className={styles.tbr}>
          <span className={styles.live} aria-hidden="true" />Recepción, {formatTime(now)}
          <DeviceLinkControl link={device.link} state={device.state} onChange={device.setLink} />
          <Link className="sx-btn sx-btn--ghost sx-btn--sm" to="/recepcion"><Icon name="logout" />Salir del modo recepción</Link>
        </span>
      </header>

      {showResult && tone ? (
        <main className={`${styles.res} ${styles[tone]}`} aria-live="polite">
          <div className={styles.rl} role="status">
            <span className={styles.burst}><Icon name={BURST[tone]} /></span>
            <span className={styles.state}><i className={styles[`dot-${tone}`]} />{view ? view.headline.title : 'Pase inválido'}</span>
            <span className={styles.lbl}>{view ? view.verdict : 'No pasa'}</span>
            <span className={styles.auto}>{left !== null ? `Vuelve al inicio en ${left} s` : 'Esperando a recepción'}</span>
          </div>
          <div className={styles.rr}>
            {view ? (
              <>
                <Avatar name={name} size="xl" className={styles.av} />
                <h2>{view.name ?? '…'}</h2>
                {view.headline.detail ? <p>{view.headline.detail}</p> : null}
                {payment ? (
                  <div className={styles.rcpt}>
                    <span><Icon name={methodIcon(payment.method)} />{methodLabel(payment.method)}</span>
                    <strong>{formatMoney(payment.amountCents)}</strong>
                    <small>Pago registrado en recepción</small>
                  </div>
                ) : view.headline.days !== null && view.admitted ? (
                  <div className={styles.pill}>
                    <strong>{view.headline.days}</strong> {view.headline.tone === 'warn' ? (view.headline.days === 1 ? 'día para pagar' : 'días para pagar') : (view.headline.days === 1 ? 'día restante' : 'días restantes')}
                  </div>
                ) : null}
                {view.headline.tone === 'warn' && !payment ? <p className={styles.small}>También puede pagar ahora en recepción: efectivo, transferencia o tarjeta.</p> : null}
                {chargeable ? (
                  <Button className={styles.cobrar} icon="cash" loading={flow.busy} onClick={() => flow.startCharge(name)}>Cobrar cuota</Button>
                ) : null}
                <Button className={styles.ghostw} disabled={flow.busy} onClick={reset}>Volver al inicio</Button>
              </>
            ) : (
              <>
                <h2>No pudimos validar el pase</h2>
                <p>El pase no es válido, venció o ya fue utilizado. Pedile que lo genere de nuevo desde Mi pase en la app.</p>
                <Button className={styles.ghostw} onClick={reset}>Volver al inicio</Button>
              </>
            )}
          </div>
        </main>
      ) : (
        <main className={styles.idle}>
          <div className={styles.scanCol}>
            <div className={styles.cam} aria-hidden="true">
              <span className={`${styles.c} ${styles.tl}`} /><span className={`${styles.c} ${styles.tr}`} />
              <span className={`${styles.c} ${styles.bl}`} /><span className={`${styles.c} ${styles.br}`} />
              <span className={styles.beam} />
              <Icon name="scan" className={styles.ghost} />
            </div>
            <form className={styles.passForm} onSubmit={submitPass}>
              <label className="sx-label" htmlFor="kiosk-pass">Lector de QR</label>
              <input ref={passRef} id="kiosk-pass" className="sx-input" value={pass} autoFocus autoComplete="off" spellCheck={false}
                placeholder="Escaneá el pase con el lector" maxLength={4096} disabled={flow.busy}
                onChange={(event) => setPass(event.target.value)} />
            </form>
          </div>
          <div className={styles.idletxt}>
            <h1>Mostrá tu QR</h1>
            <p>Abrí la app de Static-X, entrá a Mi pase y acercá el celular al lector.</p>
            <StudentSearch large busy={flow.busy} label="Buscar alumno por nombre" placeholder="¿Sin celular? Buscá tu nombre"
              onPick={(student) => void flow.recordManual(student.id, student.name)} />
            {flow.failure === 'notFound' ? <p className={styles.err} role="alert">No encontramos esa ficha en este gimnasio.</p> : null}
            {isAdmin ? <Recent /> : null}
          </div>
        </main>
      )}

      {flow.charging ? <RegisterPaymentModal open student={flow.charging} onRegistered={flow.noteRegistered} onClose={() => void flow.finishCharge()} /> : null}
    </div>
  );
}
