import { useCallback, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { Avatar, Button, Icon, Skeleton } from '@/components/ui';
import type { IconName } from '@/components/ui/Icon';
import { useCurrentGymName } from '@/features/memberships/api';
import { useMyCoverage, useMyProfile } from '@/features/student-app/api';
import { formatDate } from '@/lib/format';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useIssuePass } from '../api';
import { coverageHeadline, type CoverageTone } from '../labels';
import { QrCode } from '../components/QrCode';
import styles from './StudentPass.module.css';

/** The API issues passes valid for 30 seconds; a skewed device clock falls back to this window. */
const PASS_SECONDS = 30;
const RING = 100;
const TONE_ICON: Record<CoverageTone, IconName> = { ok: 'success', warn: 'alert', bad: 'lock' };
/** Decorative, non-redeemable content drawn blurred behind the paused state. */
const PAUSED_PLACEHOLDER = 'static-x';

interface Slot { pass: string; expires: number }

/**
 * Keeps a fresh single-use pass while the page is visible: requests one on entry and another when it expires.
 * Rotation stops on any failure (a 403 means no active, covered ficha) until the student retries.
 */
function useRotatingPass() {
  const { mutate, isPending, isError, error } = useIssuePass();
  const [slot, setSlot] = useState<Slot | null>(null);
  const [now, setNow] = useState(() => Date.now());
  const live = useRef({ slot, pending: isPending, stopped: isError });
  useEffect(() => { live.current = { slot, pending: isPending, stopped: isError }; });

  const request = useCallback(() => {
    live.current.pending = true;
    mutate(undefined, {
      onSuccess: (pass) => {
        const issuedAt = Date.now();
        const serverLeft = Date.parse(pass.expiresAt) - issuedAt;
        const ttl = serverLeft > 0 && serverLeft <= PASS_SECONDS * 2000 ? serverLeft : PASS_SECONDS * 1000;
        setSlot({ pass: pass.pass, expires: issuedAt + ttl });
        setNow(issuedAt);
      },
      onError: () => setSlot(null),
    });
  }, [mutate]);

  useEffect(() => {
    const tick = () => {
      const current = live.current;
      const time = Date.now();
      setNow(time);
      if (document.visibilityState !== 'visible' || current.pending || current.stopped) return;
      if (!current.slot || time >= current.slot.expires) request();
    };
    const first = window.setTimeout(tick, 0);
    const timer = window.setInterval(tick, 1000);
    const onVisibility = () => { if (document.visibilityState === 'visible') tick(); };
    document.addEventListener('visibilitychange', onVisibility);
    return () => { window.clearTimeout(first); window.clearInterval(timer); document.removeEventListener('visibilitychange', onVisibility); };
  }, [request]);

  const secondsLeft = slot ? Math.max(0, Math.ceil((slot.expires - now) / 1000)) : 0;
  return { pass: slot && secondsLeft > 0 ? slot.pass : null, secondsLeft, pending: isPending, error: isError ? error : null, retry: request };
}

/** "Mi pase" (StudentQRScreen): the rotating single-use QR scanned at reception, with the cuota state. */
export function StudentPassScreen() {
  usePageTitle('Mi pase');
  const gymName = useCurrentGymName();
  const profile = useMyProfile();
  const coverage = useMyCoverage();
  const pass = useRotatingPass();
  const paused = pass.error instanceof ApiError && (pass.error.status === 403 || pass.error.status === 402);
  const name = profile.data ? `${profile.data.nombre} ${profile.data.apellido}`.trim() : '';
  const headline = coverage.data ? coverageHeadline(coverage.data.status, coverage.data.coverageEndExclusive, coverage.data.businessDate) : null;
  const tone: CoverageTone | null = paused ? 'bad' : headline?.tone ?? null;

  let detail = '';
  if (headline?.tone === 'ok' && headline.paidThrough) detail = `Tu cuota cubre hasta el ${formatDate(headline.paidThrough)}.`;
  else if (headline?.tone === 'warn') detail = `${headline.detail} Pagá antes para seguir entrando sin frenar en recepción.`;
  else if (headline) detail = `${headline.detail} Hasta que registren tu pago, el QR no abre el ingreso.`;

  return (
    <div className={styles.scr}>
      <div className={styles.hdr}>
        <Link className={styles.back} to="/app"><Icon name="chevronLeft" />Inicio</Link>
        {gymName ? <span className="sx-meta">{gymName}</span> : null}
      </div>
      <h1 className={styles.ttl}>Mi pase</h1>

      <section className={styles.pass} aria-label="Pase de ingreso">
        <div className={styles.pt}>
          <Avatar name={name || 'Alumno'} />
          <span><strong>{name || (profile.isPending ? '…' : 'Tu pase')}</strong><small>Pase de un solo uso</small></span>
          {!paused && pass.pass ? (
            <div className={styles.ring} role="timer" aria-label={`El código cambia en ${pass.secondsLeft} segundos`}>
              <svg viewBox="0 0 36 36" aria-hidden="true">
                <circle cx="18" cy="18" r="15.5" className={styles.rt} pathLength={RING} />
                <circle cx="18" cy="18" r="15.5" className={styles.rv} pathLength={RING} strokeDasharray={`${Math.round((pass.secondsLeft / PASS_SECONDS) * RING)} ${RING}`} />
              </svg>
              <span aria-hidden="true">{pass.secondsLeft} s</span>
            </div>
          ) : null}
        </div>

        <div className={styles.qrbox}>
          {paused ? (
            <>
              <QrCode value={PAUSED_PLACEHOLDER} className={styles.blur} />
              <div className={styles.lockov}><Icon name="lock" /><strong>Pase pausado</strong></div>
            </>
          ) : pass.pass ? (
            <QrCode value={pass.pass} label="Código QR de tu pase de ingreso" />
          ) : pass.error ? (
            <div className={styles.qrError} role="alert">
              <p>No pudimos generar tu pase. {errorMessage(pass.error)}</p>
              <Button size="sm" icon="refresh" onClick={pass.retry}>Probar de nuevo</Button>
            </div>
          ) : (
            <Skeleton width="100%" height={216} />
          )}
        </div>

        {tone && headline ? (
          <div className={`${styles.st} ${styles[tone]}`} role="status">
            <Icon name={TONE_ICON[tone]} />
            <span><strong>{paused && headline.tone !== 'bad' ? 'Pase pausado' : headline.title}</strong><small>{paused && headline.tone !== 'bad' ? 'Tu ficha no está habilitada para ingresar. Consultá en recepción.' : detail}</small></span>
          </div>
        ) : coverage.isPending ? <Skeleton width="100%" height={56} /> : null}
      </section>

      {paused ? (
        <>
          <Button variant="primary" icon="refresh" className={styles.full} loading={pass.pending} onClick={pass.retry}>Ya pagué, probar de nuevo</Button>
          <p className={`sx-hint ${styles.c}`}>Pagá en recepción: efectivo, transferencia o tarjeta. Apenas lo registran, tu pase se activa.</p>
        </>
      ) : headline?.tone === 'warn' ? (
        <p className={`sx-hint ${styles.c}`}>También podés pagar en recepción: efectivo, transferencia o tarjeta.</p>
      ) : null}

      <p className={styles.tip}><Icon name="infoCircle" />Subí el brillo y acercá el celular al lector de recepción. El código cambia cada 30 segundos y sirve una sola vez, así que una captura no sirve.</p>
    </div>
  );
}
