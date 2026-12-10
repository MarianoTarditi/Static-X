import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Badge, Breadcrumbs, Button, EmptyState, Icon, Skeleton, useToast } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { displayEmail } from '@/features/students/api';
import type { Invitation } from '@/features/trainers/api';
import { CancelInvitationModal } from '@/features/trainers/components/TrainerModals';
import { businessToday } from '@/lib/dates';
import { centsToPesosInput, formatCount, formatDate, formatMoney, formatTime, pesosToCents } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import { usePageTitle } from '@/lib/usePageTitle';
import {
  LEDGER_PAGE_SIZE, MAX_CENTS, useAdministratorInvitations, useAdministrators, useGymAdminMutations, useGyms, useSubscription, useSubscriptionOperations,
  type OperationOutcome, type Subscription, type SubscriptionEntry, type SubscriptionOperation,
} from '../api';
import { EnableChecklist, EnableModal, ResumeModal, RetryBanner, SuspendModal, SuspendedBanner } from '../components/Lifecycle';
import { ACTION_LABEL, ENTRY, STATUS, adminState, gymInitials } from '../labels';
import styles from './Platform.module.css';

type Confirm = 'enable' | 'suspend' | 'resume' | null;
const DAY_MS = 86_400_000;
// Calendar day before the next-charge boundary, as the design shows periods ("09/11 al 08/12").
const lastDay = (exclusiveEnd: string) => new Date(Date.parse(exclusiveEnd) - DAY_MS);
const when = (value: string) => `${formatDate(value, { short: true })} ${formatTime(value)}`;

/** Local midnight of a yyyy-MM-dd date as an ISO instant: never later than the operation instant for today or earlier. */
function receivedInstant(date: string) {
  const [y, m, d] = date.split('-').map(Number);
  return new Date(y!, m! - 1, d!).toISOString();
}

/**
 * Platform gym panel (/gyms/:id): subscription status, debt, price, manual payments, lifecycle (enable, suspend, resume),
 * administrators and their invitations. Includes the PlatformGymLifecycleScreen variants for pending and suspended gyms.
 */
export function PlatformGymDetailScreen() {
  const { id } = useParams();
  const gymId = /^\d{1,10}$/.test(id ?? '') ? Number(id) : 0;
  const account = useAccount();
  const toast = useToast();
  const [page, setPage] = useState(1);
  const gyms = useGyms(1);
  const subscription = useSubscription(gymId, page);
  const admins = useAdministrators(gymId);
  const invitations = useAdministratorInvitations(gymId);
  const ops = useSubscriptionOperations(gymId);
  const { reissue, cancel } = useGymAdminMutations();
  const [pending, setPending] = useState<SubscriptionOperation | null>(() => ops.pending());
  const [confirm, setConfirm] = useState<Confirm>(null);
  const [cancelling, setCancelling] = useState<Invitation | null>(null);
  const [now] = useState(() => Date.now());

  const gym = gyms.data?.items.find((item) => item.id === gymId);
  const gymName = gym?.nombre ?? (gymId ? `Gimnasio ${gymId}` : 'Gimnasio');
  usePageTitle(gym ? gym.nombre : 'Gimnasio');

  if (!gymId || (subscription.error instanceof ApiError && subscription.error.status === 404)) {
    return (
      <>
        <Breadcrumbs items={[{ label: 'Gimnasios', to: '/gyms' }, { label: 'Gimnasio no encontrado' }]} />
        <div className="sx-card">
          <EmptyState title="No encontramos este gimnasio" art="search" action={<Link className="sx-btn sx-btn--primary" to="/gyms">Volver a Gimnasios</Link>}>
            Puede que el enlace esté mal o que el gimnasio ya no exista.
          </EmptyState>
        </div>
      </>
    );
  }
  if (subscription.isError && !subscription.data) {
    return (
      <>
        <Breadcrumbs items={[{ label: 'Gimnasios', to: '/gyms' }, { label: gymName }]} />
        <div className="sx-card">
          <EmptyState title="No pudimos cargar la suscripción" art="error" role="alert" action={<Button icon="refresh" onClick={() => void subscription.refetch()}>Probar de nuevo</Button>}>
            {errorMessage(subscription.error)}
          </EmptyState>
        </div>
      </>
    );
  }

  const data = subscription.data;
  const disabled = ops.busy || pending !== null;

  /** Applies an operation outcome to the retry memory mirror and tells the operator what happened. */
  const handle = (outcome: OperationOutcome, success: { title: string; description?: string }) => {
    setPending(ops.pending());
    if (outcome.status === 'done') { setConfirm(null); toast({ tone: 'success', ...success }); return true; }
    if (outcome.status === 'cancelled') return false;
    setConfirm(null);
    if (outcome.status === 'uncertain') {
      toast({ tone: 'warning', title: 'No sabemos si se registró', description: 'Usá "Reintentar la operación" para reenviar exactamente la misma.' });
    } else {
      const error = outcome.error;
      toast({ tone: 'danger', title: 'No se registró la operación',
        description: error instanceof ApiError && error.status === 409
          ? 'El estado del gimnasio cambió, falta un requisito o el monto supera la deuda. Revisá los datos actualizados antes de volver a intentar.'
          : error instanceof ApiError && error.status === 400 ? 'Revisá el monto y la fecha: el monto tiene que ser positivo y la fecha no puede ser futura.' : errorMessage(error) });
    }
    return false;
  };

  const run = async (operation: SubscriptionOperation, success: { title: string; description?: string }) => handle(await ops.submit(operation), success);
  const lifecycle = (action: 'Enable' | 'Suspend' | 'Resume') => {
    const copy = action === 'Enable' ? { title: 'Gimnasio habilitado', description: `${gymName} ya está operativo y empezó su primer período.` }
      : action === 'Suspend' ? { title: 'Gimnasio suspendido', description: `Nadie de ${gymName} puede entrar hasta que lo reanudes.` }
        : { title: 'Gimnasio reanudado', description: `${gymName} vuelve a estar operativo. La deuda se mantiene.` };
    void run({ action, key: newRequestKey(), amountCents: 0 }, copy);
  };
  const retry = async () => {
    const operation = ops.pending();
    if (!operation) return;
    handle(await ops.retry(), { title: 'Operación confirmada', description: `${ACTION_LABEL[operation.action]} registrada. El historial ya está actualizado.` });
  };

  const doReissue = async (invitation: Invitation) => {
    try {
      await reissue.mutateAsync({ gymId, accountId: invitation.accountId });
      toast({ tone: 'success', title: 'Invitación reenviada', description: `Le enviamos un link nuevo a ${displayEmail(invitation.email)}. El anterior deja de funcionar.` });
    } catch (error) {
      if (isAbort(error)) return;
      toast({ tone: 'danger', title: 'No pudimos reenviar la invitación',
        description: error instanceof ApiError && error.status === 409 ? `Se puede reenviar una hora después del último envío, desde el ${when(invitation.nextResendAt)}.`
          : error instanceof ApiError && error.status === 503 ? 'El envío de invitaciones no está disponible en este momento.' : errorMessage(error) });
    }
  };
  const confirmCancel = async () => {
    if (!cancelling) return;
    const invitation = cancelling;
    try {
      await cancel.mutateAsync({ gymId, accountId: invitation.accountId });
      setCancelling(null);
      toast({ tone: 'info', title: 'Invitación cancelada', description: `El link de ${displayEmail(invitation.email)} ya no funciona.` });
    } catch (error) {
      if (isAbort(error)) return;
      setCancelling(null);
      toast({ tone: 'danger', title: 'No pudimos cancelar la invitación', description: errorMessage(error) });
    }
  };

  const entries = data ? [...data.items].sort((a, b) => Date.parse(b.recordedAt) - Date.parse(a.recordedAt)) : [];
  const lastSuspend = entries.find((entry) => entry.kind === 'Suspend') ?? null;
  const pausedDays = data?.status === 'Suspended' && lastSuspend ? Math.max(0, Math.floor((now - Date.parse(lastSuspend.recordedAt)) / DAY_MS)) : null;
  const year = new Date().getFullYear();
  const paidThisYear = entries.filter((entry) => entry.kind === 'Payment' && new Date(entry.recordedAt).getFullYear() === year);
  const complete = data ? data.totalCount <= data.items.length : false;
  const adminCount = admins.data?.totalCount;

  return (
    <>
      <Breadcrumbs items={[{ label: 'Gimnasios', to: '/gyms' }, { label: gymName }]} />

      <section className={`sx-card ${styles.hero}`} aria-busy={!data || undefined}>
        <div className={styles.hm}>
          <span className={styles.gbig} aria-hidden="true">{gymInitials(gymName)}</span>
          <div>
            <h1 className={styles.name}>{gymName}</h1>
            <p className={styles.contact}>
              <span><Icon name="building" />{gym ? (gym.isEnabled ? 'Acceso habilitado' : 'Sin acceso') : 'Cargando…'}</span>
              {adminCount !== undefined ? <span><Icon name="users" />{adminCount === 1 ? '1 administrador' : `${formatCount(adminCount)} administradores`}</span> : null}
            </p>
            {data ? <Badge tone={STATUS[data.status].tone}>{STATUS[data.status].label}</Badge> : <Skeleton width={96} height={22} />}
          </div>
        </div>
        {data ? (
          <div className="sx-actions">
            {data.status === 'Operational' ? <Button icon="close" disabled={disabled} onClick={() => setConfirm('suspend')}>Suspender gimnasio</Button> : null}
            {data.status === 'Suspended' ? <Button variant="primary" icon="play" disabled={disabled} onClick={() => setConfirm('resume')}>Reanudar gimnasio</Button> : null}
          </div>
        ) : null}
      </section>

      {pending ? <RetryBanner operation={pending} busy={ops.busy} onRetry={() => void retry()} /> : null}
      {data?.status === 'Suspended' ? <SuspendedBanner since={lastSuspend?.recordedAt ?? null} byYou={lastSuspend ? lastSuspend.actorId === account.id : null} /> : null}

      {data ? (
        <section className={styles.stats} aria-label="Cifras">
          <div className={`sx-coverage ${styles.coverage}`}>
            <span className="k">Deuda actual</span>
            <div className="v">{formatMoney(data.debtCents)}</div>
            <span className="s">{data.status === 'Pending' ? 'Sin cobros hasta habilitarlo' : data.debtCents > 0 ? 'Incluye los períodos ya vencidos' : 'Está al día'}</span>
          </div>
          <div className={`sx-card ${styles.st}`}>
            <span className="sx-meta">Precio mensual</span>
            <strong>{data.monthlyPriceCents > 0 ? formatMoney(data.monthlyPriceCents) : 'Sin precio'}</strong>
            <small>{data.monthlyPriceCents > 0 ? 'Para los próximos períodos' : 'Configuralo antes de habilitar'}</small>
          </div>
          <div className={`sx-card ${styles.st}`}>
            <span className="sx-meta">Fin del período actual</span>
            <strong>{data.status === 'Pending' ? 'Sin iniciar' : data.status === 'Suspended' ? 'En pausa' : data.effectivePeriodEnd ? formatDate(lastDay(data.effectivePeriodEnd)) : '—'}</strong>
            <small>{data.status === 'Operational' && data.effectivePeriodEnd ? `Próximo cargo el ${formatDate(data.effectivePeriodEnd)}`
              : data.status === 'Suspended' ? (pausedDays !== null ? `${pausedDays === 1 ? '1 día' : `${pausedDays} días`} en pausa, se suman al reanudar` : 'Los días en pausa se suman al reanudar') : 'Empieza al habilitarlo'}</small>
          </div>
          <div className={`sx-card ${styles.st}`}>
            <span className="sx-meta">Pagado en {year}</span>
            <strong>{formatMoney(paidThisYear.reduce((sum, entry) => sum + entry.amountCents, 0))}</strong>
            <small>{paidThisYear.length === 1 ? '1 pago registrado' : `${formatCount(paidThisYear.length)} pagos registrados`}{complete || page > 1 ? '' : ' en los últimos movimientos'}</small>
          </div>
        </section>
      ) : <div className={styles.stats}><Skeleton width="100%" height={120} /><Skeleton width="100%" height={120} /><Skeleton width="100%" height={120} /><Skeleton width="100%" height={120} /></div>}

      <section className={styles.cols}>
        <div className={styles.left}>
          {data?.status === 'Pending' ? <EnableChecklist subscription={data} admins={admins.data?.items} disabled={disabled} onEnable={() => setConfirm('enable')} /> : null}
          {data && data.status !== 'Pending' ? <PaymentCard key={`pay-${data.debtCents}`} subscription={data} disabled={disabled}
            onSubmit={(operation) => run(operation, { title: 'Pago registrado', description: `Se registró un pago de ${formatMoney(operation.amountCents)}. No cambia el acceso de los alumnos.` })} /> : null}
          {data ? <PriceCard key={`price-${data.monthlyPriceCents}`} subscription={data} disabled={disabled}
            onSubmit={(operation) => run(operation, { title: 'Precio guardado', description: `Desde el próximo período el precio es ${formatMoney(operation.amountCents)}.` })} /> : null}

          <div className="sx-card">
            <div className="sx-card-head"><div><h3>Administradores</h3><p>Quiénes administran este gimnasio</p></div></div>
            {admins.isError ? (
              <p className={styles.empty} role="alert">No pudimos cargar a los administradores. <button type="button" className="sx-link" style={{ border: 0, background: 'none', padding: 0, font: 'inherit', cursor: 'pointer' }} onClick={() => void admins.refetch()}>Probar de nuevo</button></p>
            ) : !admins.data ? <div className={styles.skel}><Skeleton width="100%" height={36} /><Skeleton width="100%" height={36} /></div>
              : admins.data.items.length === 0 ? <p className={styles.empty}>Este gimnasio no tiene administradores.</p> : (
                <ul className={`sx-rows ${styles.adm}`}>
                  {admins.data.items.map((admin) => {
                    const state = adminState(admin);
                    const email = displayEmail(admin.email);
                    return (
                      <li key={admin.accountId}>
                        <span className="sx-person"><span className="sx-avatar sx-avatar--sm" aria-hidden="true">{email.slice(0, 2).toLocaleUpperCase('es-AR')}</span><span><strong>{email}</strong></span></span>
                        {admin.emailConfirmed ? <span className="sx-access is-on"><Icon name="success" />Confirmado</span> : <span className="sx-access is-pending"><Icon name="mail" />Sin confirmar</span>}
                        <Badge tone={state.tone}>{state.label}</Badge>
                      </li>
                    );
                  })}
                </ul>
              )}
            {invitations.data && invitations.data.items.length > 0 ? (
              <div className={styles.invites}>
                <h4>Invitaciones</h4>
                <ul className="sx-rows">
                  {invitations.data.items.map((invitation) => {
                    const canResend = Date.parse(invitation.nextResendAt) <= now;
                    const email = displayEmail(invitation.email);
                    return (
                      <li key={invitation.accountId}>
                        <span className={styles.inviteMain}>
                          <span className={styles.inviteHead}><strong>{email}</strong>
                            <Badge tone={invitation.status === 'Pending' ? 'info' : invitation.status === 'Expired' ? 'warning' : 'neutral'}>
                              {invitation.status === 'Pending' ? 'Pendiente' : invitation.status === 'Expired' ? 'Venció el link' : 'Cancelada'}
                            </Badge></span>
                          <small>Enviada el {when(invitation.queuedAt)}.{invitation.status === 'Pending' ? ` El link vence el ${when(invitation.expiresAt)}.` : ''}{!canResend ? ` Podés reenviarla desde el ${when(invitation.nextResendAt)}.` : ''}</small>
                        </span>
                        <span className={styles.inviteActions}>
                          <Button size="sm" icon="refresh" disabled={!canResend || reissue.isPending} onClick={() => void doReissue(invitation)} aria-label={`Reenviar la invitación de ${email}`}>Reenviar</Button>
                          {invitation.status !== 'Cancelled' ? <Button size="sm" variant="ghost" onClick={() => setCancelling(invitation)} aria-label={`Cancelar la invitación de ${email}`}>Cancelar</Button> : null}
                        </span>
                      </li>
                    );
                  })}
                </ul>
              </div>
            ) : null}
          </div>
        </div>

        <div className="sx-card">
          <div className="sx-card-head"><div><h3>Historial de la suscripción</h3><p>Movimientos guardados, del más reciente al más antiguo</p></div></div>
          {!data ? <div className={styles.skel}><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /></div>
            : entries.length === 0 ? <p className={styles.empty}>{data.status === 'Pending' ? 'Todavía no hay movimientos. El primero es el cargo inicial al habilitarlo.' : 'No hay movimientos guardados.'}</p> : (
              <ul className={styles.ledger}>{entries.map((entry) => <LedgerRow key={entry.id} entry={entry} mine={entry.actorId === account.id} />)}</ul>
            )}
          {data && data.totalCount > 0 ? (
            <div className={`sx-pagination ${styles.footer}`}>
              <p>{formatCount(data.items.length)} de {formatCount(data.totalCount)} {data.totalCount === 1 ? 'movimiento' : 'movimientos'}</p>
              {data.totalCount > LEDGER_PAGE_SIZE ? (
                <nav className="sx-pages" aria-label="Paginación del historial">
                  <button type="button" className="sx-page is-edge" disabled={page <= 1} aria-label="Página anterior" onClick={() => setPage(page - 1)}><Icon name="chevronLeft" /></button>
                  <span className="sx-meta">Página {page}</span>
                  <button type="button" className="sx-page is-edge" disabled={page * LEDGER_PAGE_SIZE >= data.totalCount} aria-label="Página siguiente" onClick={() => setPage(page + 1)}><Icon name="chevronRight" /></button>
                </nav>
              ) : null}
            </div>
          ) : null}
        </div>
      </section>

      {data ? (
        <>
          <EnableModal open={confirm === 'enable'} gymName={gymName} priceCents={data.monthlyPriceCents} busy={ops.busy} onCancel={() => setConfirm(null)} onConfirm={() => lifecycle('Enable')} />
          <SuspendModal open={confirm === 'suspend'} gymName={gymName} debtCents={data.debtCents} busy={ops.busy} onCancel={() => setConfirm(null)} onConfirm={() => lifecycle('Suspend')} />
          <ResumeModal open={confirm === 'resume'} gymName={gymName} debtCents={data.debtCents} pausedDays={pausedDays} currentEnd={data.effectivePeriodEnd} busy={ops.busy}
            onCancel={() => setConfirm(null)} onConfirm={() => lifecycle('Resume')} />
        </>
      ) : null}
      <CancelInvitationModal invitation={cancelling} busy={cancel.isPending} onCancel={() => setCancelling(null)} onConfirm={() => void confirmCancel()} />
    </>
  );
}

function LedgerRow({ entry, mine }: { entry: SubscriptionEntry; mine: boolean }) {
  const meta = ENTRY[entry.kind] ?? { label: 'Movimiento', icon: 'file' as const };
  const who = entry.kind === 'Charge' ? `Generado automáticamente, ${formatDate(entry.recordedAt)}` : `${mine ? 'Vos' : 'Otro administrador de la plataforma'}, ${formatDate(entry.recordedAt)} ${formatTime(entry.recordedAt)}`;
  const detail = entry.kind === 'Payment' ? (entry.receivedAt ? `Recibido el ${formatDate(entry.receivedAt)}` : 'Pago manual')
    : entry.kind === 'Charge' ? (entry.periodStart && entry.periodEnd ? `Período ${formatDate(entry.periodStart)} al ${formatDate(lastDay(entry.periodEnd))}` : 'Cargo del período')
      : entry.kind === 'Price' ? 'Nuevo precio mensual para los próximos períodos'
        : entry.kind === 'Enable' ? 'Se habilitó el gimnasio y empezó el primer período'
          : entry.kind === 'Suspend' ? 'Se suspendió el acceso y el período quedó en pausa' : entry.kind === 'Resume' ? 'Volvió a estar operativo' : '';
  const showAmount = entry.kind === 'Payment' || entry.kind === 'Charge' || entry.kind === 'Price';
  return (
    <li>
      <span className={`${styles.lic}${entry.kind === 'Payment' ? ` ${styles.okc}` : ''}`} aria-hidden="true"><Icon name={meta.icon} /></span>
      <span className={styles.lt}><strong>{meta.label}</strong><small>{detail}</small><small>{who}</small></span>
      <span className={`${styles.lam}${entry.kind === 'Payment' ? ` ${styles.pos}` : ''}`}>{showAmount ? `${entry.kind === 'Payment' ? '+ ' : ''}${formatMoney(entry.amountCents)}` : ''}</span>
      <span className={styles.ldebt}><small>Deuda</small>{formatMoney(entry.debtCents)}</span>
    </li>
  );
}

/** Manual payment: amount up to the current debt and a nonfuture received date. */
function PaymentCard({ subscription, disabled, onSubmit }: { subscription: Subscription; disabled: boolean; onSubmit: (operation: SubscriptionOperation) => Promise<boolean> }) {
  const today = businessToday();
  const [amount, setAmount] = useState(subscription.debtCents > 0 ? centsToPesosInput(subscription.debtCents) : '');
  const [date, setDate] = useState(today);
  const [errors, setErrors] = useState<{ amount?: string; date?: string }>({});
  const cents = pesosToCents(amount);
  const noDebt = subscription.debtCents <= 0;
  const remaining = cents !== null && cents > 0 && cents <= subscription.debtCents ? subscription.debtCents - cents : null;

  const submit = async () => {
    const next = {
      amount: cents === null || cents <= 0 ? 'Ingresá un monto en pesos. Por ejemplo: 120.000.' : cents > subscription.debtCents ? `No puede superar la deuda de ${formatMoney(subscription.debtCents)}.` : cents > MAX_CENTS ? 'El monto es demasiado alto.' : undefined,
      date: !/^\d{4}-\d{2}-\d{2}$/.test(date) ? 'Elegí la fecha en que recibiste el pago.' : date > today ? 'La fecha no puede ser futura.' : undefined,
    };
    setErrors(next);
    if (next.amount || next.date || cents === null) return;
    const ok = await onSubmit({ action: 'Payment', key: newRequestKey(), amountCents: cents, receivedAt: receivedInstant(date) });
    if (ok) setDate(today);
  };

  return (
    <div className="sx-card">
      <div className="sx-card-head"><div><h3>Registrar pago</h3><p>Solo dinero que ya recibiste. No puede superar la deuda.</p></div></div>
      <form className={`sx-card-body ${styles.form}`} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <div>
          <label className="sx-label" htmlFor="payment-amount">Importe (ARS)</label>
          <span className={styles.money}><span className={styles.cur} aria-hidden="true">$</span>
            <input id="payment-amount" className={`sx-input${errors.amount ? ' is-error' : ''}`} inputMode="decimal" value={amount} disabled={noDebt}
              aria-invalid={errors.amount ? true : undefined} aria-describedby={errors.amount ? 'payment-amount-error' : undefined}
              onChange={(event) => { setAmount(event.target.value); setErrors((c) => ({ ...c, amount: undefined })); }} /></span>
          {errors.amount ? <p className="sx-error-text" id="payment-amount-error">{errors.amount}</p> : null}
        </div>
        <div>
          <label className="sx-label" htmlFor="payment-date">Fecha de recepción</label>
          <input id="payment-date" type="date" className={`sx-input${errors.date ? ' is-error' : ''}`} value={date} max={today} disabled={noDebt}
            aria-invalid={errors.date ? true : undefined} aria-describedby={errors.date ? 'payment-date-error' : undefined}
            onChange={(event) => { setDate(event.target.value); setErrors((c) => ({ ...c, date: undefined })); }} />
          {errors.date ? <p className="sx-error-text" id="payment-date-error">{errors.date}</p> : null}
        </div>
        <p className={`${styles.full} sx-callout`} style={{ margin: 0 }}><Icon name="infoCircle" />
          <span>{noDebt ? 'No hay deuda para registrar. Los pagos no pueden generar saldo a favor.'
            : remaining !== null ? <>Con este pago la deuda queda en <strong>{formatMoney(remaining)}</strong>. No cambia el acceso de los alumnos.</>
              : `La deuda actual es de ${formatMoney(subscription.debtCents)}.`}</span></p>
        <Button type="submit" variant="primary" icon="checkBold" className={styles.full} disabled={disabled || noDebt}>
          {cents !== null && cents > 0 ? `Registrar pago de ${formatMoney(cents)}` : 'Registrar pago'}
        </Button>
      </form>
    </div>
  );
}

/** Prospective monthly price; never changes charges already generated. */
function PriceCard({ subscription, disabled, onSubmit }: { subscription: Subscription; disabled: boolean; onSubmit: (operation: SubscriptionOperation) => Promise<boolean> }) {
  const [amount, setAmount] = useState(subscription.monthlyPriceCents > 0 ? centsToPesosInput(subscription.monthlyPriceCents) : '');
  const [error, setError] = useState<string | null>(null);
  const submit = async () => {
    const cents = pesosToCents(amount);
    const message = cents === null || cents <= 0 ? 'Ingresá un precio en pesos. Por ejemplo: 120.000.' : cents > MAX_CENTS ? 'El precio es demasiado alto.'
      : cents === subscription.monthlyPriceCents ? 'Es el precio que ya tiene.' : null;
    setError(message);
    if (message || cents === null) return;
    await onSubmit({ action: 'Price', key: newRequestKey(), amountCents: cents });
  };
  return (
    <div className="sx-card">
      <div className="sx-card-head"><div><h3>Precio mensual</h3><p>Aplica a los próximos períodos, no a los ya cobrados</p></div></div>
      <form className={`sx-card-body ${styles.row2}`} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <div>
          <span className={styles.money}><span className={styles.cur} aria-hidden="true">$</span>
            <input className={`sx-input${error ? ' is-error' : ''}`} inputMode="decimal" value={amount} aria-label="Precio mensual"
              aria-invalid={error ? true : undefined} aria-describedby={error ? 'price-error' : undefined}
              onChange={(event) => { setAmount(event.target.value); setError(null); }} /></span>
          {error ? <p className="sx-error-text" id="price-error">{error}</p> : null}
        </div>
        <Button type="submit" disabled={disabled}>Guardar precio</Button>
      </form>
    </div>
  );
}
