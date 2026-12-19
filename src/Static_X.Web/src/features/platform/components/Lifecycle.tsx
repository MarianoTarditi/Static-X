import type { ReactNode } from 'react';
import { Button, Icon, Modal } from '@/components/ui';
import { formatDate, formatMoney } from '@/lib/format';
import type { Subscription, SubscriptionOperation } from '../api';
import { ACTION_LABEL } from '../labels';
import styles from '../screens/Platform.module.css';

const billingTime = new Intl.DateTimeFormat('es-AR', { dateStyle: 'short', timeStyle: 'short', hourCycle: 'h23', timeZone: 'America/Argentina/Buenos_Aires' });

/** Warning banner while an operation's outcome is unknown; only the exact same request can be retried. */
export function RetryBanner({ operation, busy, onRetry }: { operation: SubscriptionOperation; busy: boolean; onRetry: () => void }) {
  const amount = operation.action === 'Price' || operation.action === 'Payment' ? ` de ${formatMoney(operation.amountCents)}` : '';
  const received = operation.receivedAt ? `, recibido el ${formatDate(operation.receivedAt)}` : '';
  return (
    <div className={`${styles.banner} ${styles.retry}`} role="alert">
      <Icon name="warning" />
      <div>
        <strong>No sabemos si se registró: {ACTION_LABEL[operation.action].toLocaleLowerCase('es-AR')}{amount}{received}.</strong>
        <span>Se cortó la conexión o el servidor respondió algo inesperado. «Probar de nuevo» reenvía exactamente la misma operación y no la duplica.
          Mientras tanto no se pueden registrar otras operaciones. Si recargás la página o cambiás de sesión se pierde este intento: revisá el historial antes de cargar otra.</span>
        <div className={styles.retryActions}>
          <Button size="sm" variant="primary" icon="refresh" loading={busy} onClick={onRetry}>{busy ? 'Enviando de nuevo…' : 'Probar de nuevo'}</Button>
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
export function EnableChecklist({ subscription, onEnable, disabled }: {
  subscription: Subscription; onEnable: () => void; disabled: boolean;
}) {
  const ready = subscription.hasAdmittedAdministrator;
  const steps = [
    { ok: true, title: 'Alta del gimnasio', detail: 'Creado, todavía sin acceso y sin cobros' },
    {
      ok: ready,
      title: ready ? 'Administrador admitido' : 'Falta un administrador admitido',
      detail: ready ? 'Hay un administrador habilitado con correo confirmado' : 'Se requiere una membresía aceptada y habilitada, con correo confirmado',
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

function ConfirmModal({ open, title, busy, onCancel, onConfirm, verb, icon, danger, disabled, children }: {
  open: boolean; title: string; busy: boolean; onCancel: () => void; onConfirm: () => void; verb: string; icon: 'checkBold' | 'play' | 'close'; danger?: boolean; disabled?: boolean; children: ReactNode;
}) {
  return (
    <Modal open={open} onClose={onCancel} busy={busy} title={title}
      footer={<>
        <Button variant="ghost" onClick={onCancel} disabled={busy}>Cancelar</Button>
        <Button variant={danger ? 'danger' : 'primary'} icon={icon} loading={busy} disabled={disabled} onClick={onConfirm}>{verb}</Button>
      </>}>
      {children}
    </Modal>
  );
}

export function EnableModal({ open, gymName, subscription, previewPending, previewFailed, onRetry, busy, onCancel, onConfirm }: {
  open: boolean; gymName: string; subscription: Subscription; previewPending: boolean; previewFailed: boolean;
  onRetry: () => void; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  const { estimatedInitialPeriodStart: start, estimatedInitialPeriodEnd: end } = subscription;
  const canConfirm = !previewPending && !previewFailed && subscription.status === 'Pending' && start !== null && end !== null;
  return (
    <ConfirmModal open={open} title={`¿Habilitar ${gymName}?`} busy={busy} disabled={!canConfirm} onCancel={onCancel} onConfirm={onConfirm} verb="Habilitar e iniciar cobro" icon="checkBold">
      {previewPending ? <p role="status">Consultando el cargo y las fechas…</p> : previewFailed ? (
        <p role="alert">No pudimos consultar la habilitación. <Button size="sm" onClick={onRetry}>Probar de nuevo</Button></p>
      ) : canConfirm ? (
        <>
          <dl className={`sx-summary ${styles.sumbox}`}>
            <dt>Primer cargo</dt><dd>{formatMoney(subscription.monthlyPriceCents)}</dd>
            <dt>Inicio estimado del período</dt><dd>{billingTime.format(new Date(start))}</dd>
            <dt>Fin estimado y próximo cargo</dt><dd>{billingTime.format(new Date(end))}</dd>
          </dl>
          <p className={styles.note}><Icon name="infoCircle" />Horario de Buenos Aires. El servidor verifica los requisitos y calcula las fechas definitivas al confirmar.</p>
        </>
      ) : <p>El gimnasio no está disponible para la habilitación en este momento.</p>}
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

export function ResumeModal({ open, gymName, debtCents, pausedDays, estimatedEnd, busy, onCancel, onConfirm }: {
  open: boolean; gymName: string; debtCents: number; pausedDays: number | null; estimatedEnd: string | null; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <ConfirmModal open={open} title={`¿Reanudar ${gymName}?`} busy={busy} onCancel={onCancel} onConfirm={onConfirm} verb="Reanudar gimnasio" icon="play">
      <ul className={styles.checks}>
        <li><Icon name="checkBold" /><span>El gimnasio vuelve a estar operativo y su equipo puede elegirlo al iniciar sesión.</span></li>
        <li><Icon name="checkBold" /><span>{pausedDays !== null
          ? `El período se extiende por el tiempo de pausa (${pausedDays} ${pausedDays === 1 ? 'día completo' : 'días completos'} hasta la última consulta).`
          : 'El período se extiende por el tiempo que estuvo en pausa.'}{estimatedEnd ? ` Próximo cargo estimado: ${formatDate(estimatedEnd)}.` : ''}</span></li>
        <li className={styles.warn}><Icon name="warning" /><span>{debtCents > 0 ? <>La deuda de <strong>{formatMoney(debtCents)}</strong> se mantiene. Reanudar no la perdona.</> : 'No tiene deuda pendiente.'}</span></li>
        <li className={styles.info}><Icon name="infoCircle" /><span>Las sesiones que se cerraron al suspender no vuelven: cada persona tiene que iniciar sesión de nuevo.</span></li>
      </ul>
    </ConfirmModal>
  );
}
