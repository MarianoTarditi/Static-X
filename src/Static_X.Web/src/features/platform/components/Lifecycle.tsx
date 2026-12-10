import type { ReactNode } from 'react';
import { Button, Icon, Modal } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { formatDate, formatMoney, formatTime } from '@/lib/format';
import type { Administrator, Subscription, SubscriptionOperation } from '../api';
import { ACTION_LABEL, isReadyAdmin } from '../labels';
import styles from '../screens/Platform.module.css';

/** Same calendar day `months` later, clamped to the destination month's last day (Jan 31 → Feb 28/29). */
export function addMonthsClamped(date: Date, months: number): Date {
  const target = new Date(date.getFullYear(), date.getMonth() + months, 1, date.getHours(), date.getMinutes());
  const last = new Date(target.getFullYear(), target.getMonth() + 1, 0).getDate();
  target.setDate(Math.min(date.getDate(), last));
  return target;
}

const dayBefore = (value: Date) => new Date(value.getTime() - 86_400_000);

/** Warning banner while an operation's outcome is unknown; only the exact same request can be retried. */
export function RetryBanner({ operation, busy, onRetry }: { operation: SubscriptionOperation; busy: boolean; onRetry: () => void }) {
  const amount = operation.action === 'Price' || operation.action === 'Payment' ? ` de ${formatMoney(operation.amountCents)}` : '';
  const received = operation.receivedAt ? `, recibido el ${formatDate(operation.receivedAt)}` : '';
  return (
    <div className={`${styles.banner} ${styles.retry}`} role="alert">
      <Icon name="warning" />
      <div>
        <strong>No sabemos si se registró: {ACTION_LABEL[operation.action].toLocaleLowerCase('es-AR')}{amount}{received}.</strong>
        <span>Se cortó la conexión o el servidor respondió algo inesperado. Reintentar reenvía exactamente la misma operación y no la duplica.
          Mientras tanto no se pueden registrar otras operaciones. Si recargás la página o cambiás de sesión se pierde este intento: revisá el historial antes de cargar otra.</span>
        <div className={styles.retryActions}>
          <Button size="sm" variant="primary" icon="refresh" loading={busy} onClick={onRetry}>{busy ? 'Reintentando…' : 'Reintentar la operación'}</Button>
        </div>
      </div>
    </div>
  );
}

/** Suspended gym banner: since when and what it implies. */
export function SuspendedBanner({ since, byYou }: { since: string | null; byYou: boolean | null }) {
  return (
    <div className={styles.banner} role="status">
      <Icon name="triangle" />
      <div>
        <strong>{since ? `Suspendido desde el ${formatDate(since)}${byYou === null ? '' : byYou ? ' por vos' : ' por otro administrador de la plataforma'}.` : 'Gimnasio suspendido.'}</strong>
        <span>Nadie del gimnasio puede entrar: ni administradores, ni entrenadores, ni alumnos. El tiempo del período está en pausa y no se generan cargos.</span>
      </div>
    </div>
  );
}

/** "Antes de habilitar" checklist: the server rechecks every requirement on confirmation. */
export function EnableChecklist({ subscription, admins, onEnable, disabled }: {
  subscription: Subscription; admins: Administrator[] | undefined; onEnable: () => void; disabled: boolean;
}) {
  const ready = admins?.find(isReadyAdmin) ?? null;
  const waiting = admins?.find((admin) => !isReadyAdmin(admin)) ?? null;
  const steps = [
    { ok: true, title: 'Alta del gimnasio', detail: 'Creado, todavía sin acceso y sin cobros' },
    {
      ok: ready !== null,
      title: ready ? 'Administrador aceptado' : 'Administrador sin aceptar',
      detail: ready ? `${displayEmail(ready.email)}, correo confirmado`
        : waiting ? `${displayEmail(waiting.email)} todavía no aceptó la invitación o no confirmó su correo` : admins ? 'No hay administradores' : 'Cargando…',
    },
    {
      ok: subscription.monthlyPriceCents > 0,
      title: subscription.monthlyPriceCents > 0 ? 'Precio mensual configurado' : 'Falta el precio mensual',
      detail: subscription.monthlyPriceCents > 0 ? `${formatMoney(subscription.monthlyPriceCents)} por período` : 'Guardalo en "Precio mensual"',
    },
  ];
  const doneCount = steps.filter((step) => step.ok).length;
  const missing = steps.find((step) => !step.ok);
  return (
    <div className="sx-card">
      <div className="sx-card-head"><div><h3>Antes de habilitar</h3><p>El servidor vuelve a verificar todo al confirmar</p></div><span className="sx-chip">{doneCount} de {steps.length} listos</span></div>
      <ol className={styles.steps}>
        {steps.map((step, index) => (
          <li key={step.title} className={step.ok ? styles.done : styles.todo}>
            <span className={styles.dot} aria-hidden="true">{step.ok ? <Icon name="checkBold" /> : index + 1}</span>
            <div><strong>{step.title}</strong><small>{step.detail}</small></div>
          </li>
        ))}
      </ol>
      <div className={`sx-card-foot ${styles.blockedFoot}`}>
        <Button variant="primary" icon={missing ? 'lock' : 'checkBold'} disabled={Boolean(missing) || disabled} onClick={onEnable}>Habilitar gimnasio</Button>
        {missing ? <span className="sx-meta">{missing.title === 'Falta el precio mensual' ? 'Falta configurar el precio mensual' : 'Falta que el administrador acepte'}</span> : null}
      </div>
    </div>
  );
}

function ConfirmModal({ open, title, busy, onCancel, onConfirm, verb, icon, danger, children }: {
  open: boolean; title: string; busy: boolean; onCancel: () => void; onConfirm: () => void; verb: string; icon: 'checkBold' | 'play' | 'close'; danger?: boolean; children: ReactNode;
}) {
  return (
    <Modal open={open} onClose={onCancel} busy={busy} title={title}
      footer={<>
        <Button variant="ghost" onClick={onCancel} disabled={busy}>Cancelar</Button>
        <Button variant={danger ? 'danger' : 'primary'} icon={icon} loading={busy} onClick={onConfirm}>{verb}</Button>
      </>}>
      {children}
    </Modal>
  );
}

export function EnableModal({ open, gymName, priceCents, busy, onCancel, onConfirm }: {
  open: boolean; gymName: string; priceCents: number; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  const now = new Date();
  const next = addMonthsClamped(now, 1);
  return (
    <ConfirmModal open={open} title={`¿Habilitar ${gymName}?`} busy={busy} onCancel={onCancel} onConfirm={onConfirm} verb="Habilitar e iniciar cobro" icon="checkBold">
      <p className={styles.lead}>Se habilita el gimnasio e inicia ahora su primer cargo mensual.</p>
      <dl className={`sx-summary ${styles.sumbox}`}>
        <dt>Primer cargo</dt><dd>{formatMoney(priceCents)}</dd>
        <dt>Período</dt><dd>{formatDate(now)} al {formatDate(dayBefore(next))}</dd>
        <dt>Próximo cargo</dt><dd>{formatDate(next)}</dd>
      </dl>
      <p className={styles.note}><Icon name="infoCircle" />Los períodos se cuentan desde hoy a las {formatTime(now)}, no por mes calendario.</p>
    </ConfirmModal>
  );
}

export function SuspendModal({ open, gymName, debtCents, busy, onCancel, onConfirm }: {
  open: boolean; gymName: string; debtCents: number; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <ConfirmModal open={open} title={`¿Suspender ${gymName}?`} busy={busy} onCancel={onCancel} onConfirm={onConfirm} verb="Suspender gimnasio" icon="close" danger>
      <ul className={styles.checks}>
        <li className={styles.bad}><Icon name="ban" /><span>Nadie del gimnasio puede entrar: se cierran las sesiones de administradores, entrenadores y alumnos.</span></li>
        <li className={styles.info}><Icon name="clock" /><span>El período queda en pausa y no se generan cargos mientras esté suspendido.</span></li>
        <li className={styles.warn}><Icon name="warning" /><span>{debtCents > 0 ? <>La deuda de <strong>{formatMoney(debtCents)}</strong> se mantiene.</> : 'No tiene deuda.'} Podés reanudarlo cuando quieras.</span></li>
      </ul>
    </ConfirmModal>
  );
}

export function ResumeModal({ open, gymName, debtCents, pausedDays, currentEnd, busy, onCancel, onConfirm }: {
  open: boolean; gymName: string; debtCents: number; pausedDays: number | null; currentEnd: string | null; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  const shifted = pausedDays !== null && currentEnd ? new Date(Date.parse(currentEnd) + (pausedDays - 1) * 86_400_000) : null;
  return (
    <ConfirmModal open={open} title={`¿Reanudar ${gymName}?`} busy={busy} onCancel={onCancel} onConfirm={onConfirm} verb="Reanudar gimnasio" icon="play">
      <ul className={styles.checks}>
        <li><Icon name="checkBold" /><span>El gimnasio vuelve a estar operativo y su equipo puede elegirlo al iniciar sesión.</span></li>
        <li><Icon name="checkBold" /><span>{pausedDays !== null
          ? `El período sigue donde quedó: el fin se corre ${pausedDays === 1 ? '1 día' : `${pausedDays} días`}${shifted ? `, al ${formatDate(shifted)}` : ''}.`
          : 'El período sigue donde quedó: el fin se corre los días que estuvo en pausa.'}</span></li>
        <li className={styles.warn}><Icon name="warning" /><span>{debtCents > 0 ? <>La deuda de <strong>{formatMoney(debtCents)}</strong> se mantiene. Reanudar no la perdona.</> : 'No tiene deuda pendiente.'}</span></li>
        <li className={styles.info}><Icon name="infoCircle" /><span>Las sesiones que se cerraron al suspender no vuelven: cada persona tiene que iniciar sesión de nuevo.</span></li>
      </ul>
    </ConfirmModal>
  );
}
