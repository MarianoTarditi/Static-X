import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { ActionMenu, Badge, Button, EmptyState, Icon, Pagination, Person, Skeleton, SkeletonRows, useToast } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { useCurrentGymName } from '@/features/memberships/api';
import { formatCount, formatDate, formatTime } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { TRAINER_PAGE_SIZE, useTrainerInvitations, useTrainerMutations, useTrainers, type Invitation, type Trainer } from '../api';
import { CancelInvitationModal, DeactivateTrainerModal, InviteTrainerModal } from '../components/TrainerModals';
import styles from './Trainers.module.css';

/** App access state: active, invitation sent (unconfirmed) or paused. */
function AccessState({ trainer }: { trainer: Trainer }) {
  if (!trainer.isEnabled) return <span className="sx-access"><Icon name="ban" />Acceso desactivado</span>;
  if (!trainer.emailConfirmed) return <span className="sx-access is-pending"><Icon name="mail" />Invitación enviada</span>;
  return <span className="sx-access is-on"><Icon name="success" />Activa</span>;
}

const STATUS: Record<Invitation['status'], { tone: 'info' | 'neutral' | 'warning'; label: string }> = {
  Pending: { tone: 'info', label: 'Pendiente' },
  Expired: { tone: 'warning', label: 'Venció el link' },
  Cancelled: { tone: 'neutral', label: 'Cancelada' },
};

const when = (value: string) => `${formatDate(value, { short: true })} a las ${formatTime(value)}`;

/** Trainer team (GET/PATCH /api/trainers) and Trainer invitations (/api/accounts/invitations, role 2). Selected GymAdmin only. */
export function TrainersScreen() {
  usePageTitle('Entrenadores');
  const toast = useToast();
  const gymName = useCurrentGymName();
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  const list = useTrainers(page);
  const invitations = useTrainerInvitations();
  const { deactivate, reactivate, invite, resend, cancel } = useTrainerMutations();
  const [inviting, setInviting] = useState(false);
  const [deactivating, setDeactivating] = useState<Trainer | null>(null);
  const [cancelling, setCancelling] = useState<Invitation | null>(null);
  const [now] = useState(() => Date.now());

  const doReactivate = async (trainer: Trainer) => {
    try {
      await reactivate.mutateAsync(trainer.accountId);
      toast({ tone: 'success', title: 'Acceso reactivado', description: `${displayEmail(trainer.email)} puede volver a ingresar. Tiene que iniciar sesión de nuevo.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos reactivar el acceso', description: errorMessage(error) });
    }
  };

  const confirmDeactivate = async () => {
    if (!deactivating) return;
    const trainer = deactivating;
    try {
      await deactivate.mutateAsync(trainer.accountId);
      setDeactivating(null);
      toast({ tone: 'success', title: 'Acceso desactivado', description: `${displayEmail(trainer.email)} ya no puede ingresar a ${gymName ?? 'este gimnasio'}.`,
        action: { label: 'Deshacer', onAction: () => void doReactivate(trainer) } });
    } catch (error) {
      if (isAbort(error)) return;
      setDeactivating(null);
      toast({ tone: 'danger', title: 'No pudimos desactivar el acceso', description: errorMessage(error) });
    }
  };

  const confirmCancel = async () => {
    if (!cancelling) return;
    const invitation = cancelling;
    try {
      await cancel.mutateAsync(invitation.accountId);
      setCancelling(null);
      toast({ tone: 'info', title: 'Invitación cancelada', description: `El link de ${displayEmail(invitation.email)} ya no funciona.` });
    } catch (error) {
      if (isAbort(error)) return;
      setCancelling(null);
      toast({ tone: 'danger', title: 'No pudimos cancelar la invitación', description: errorMessage(error) });
    }
  };

  const doResend = async (invitation: Invitation) => {
    try {
      await resend.mutateAsync(invitation.accountId);
      toast({ tone: 'success', title: 'Invitación reenviada', description: `Le enviamos un link nuevo a ${displayEmail(invitation.email)}. El anterior deja de funcionar.` });
    } catch (error) {
      if (isAbort(error)) return;
      toast({ tone: 'danger', title: 'No pudimos reenviar la invitación',
        description: error instanceof ApiError && error.status === 409
          ? `Se puede reenviar una hora después del último envío, desde el ${when(invitation.nextResendAt)}.`
          : errorMessage(error) });
    }
  };

  const submitInvite = async (key: string, email: string) => {
    await invite.mutateAsync({ key, email });
    setInviting(false);
    toast({ tone: 'success', title: 'Invitación enviada', description: `Le llega un email a ${displayEmail(email)} para crear su contraseña.` });
  };

  const data = list.data;
  const active = data?.items.filter((trainer) => trainer.isEnabled && trainer.emailConfirmed).length;
  const summary = data
    ? data.totalCount === 0 ? 'Todavía no hay entrenadores en tu equipo.'
      : `${formatCount(data.totalCount)} ${data.totalCount === 1 ? 'entrenador' : 'entrenadores'}${data.totalCount <= TRAINER_PAGE_SIZE && active !== undefined ? `, ${formatCount(active)} con acceso activo` : ''}${gymName ? ` en ${gymName}` : ''}.`
    : 'Cargando el equipo…';

  let body;
  if (list.isError && !data) {
    body = (
      <div className={styles.tableError}>
        <EmptyState title="No pudimos cargar a los entrenadores" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Tus datos están bien.
        </EmptyState>
      </div>
    );
  } else if (data && data.totalCount === 0) {
    body = (
      <EmptyState title="Todavía no hay entrenadores" action={<Button variant="primary" icon="userPlus" onClick={() => setInviting(true)}>Invitar entrenador</Button>}>
        Invitá a tu equipo para que armen rutinas y vean a sus alumnos desde la app.
      </EmptyState>
    );
  } else {
    body = (
      <>
        <div className="sx-table-scroll">
          <table className={`sx-table ${styles.table}`}>
            <thead><tr><th scope="col">Entrenador</th><th scope="col">App</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
            <tbody aria-busy={!data || undefined}>
              {data ? data.items.map((trainer) => {
                const email = displayEmail(trainer.email);
                return (
                  <tr key={trainer.accountId}>
                    <td><Person name={email} detail={trainer.emailConfirmed ? 'Cuenta activada' : 'Todavía no creó su contraseña'} /></td>
                    <td><AccessState trainer={trainer} /></td>
                    <td className={styles.act}>
                      <ActionMenu label={`Acciones para ${email}`} actions={[
                        trainer.isEnabled
                          ? { label: 'Desactivar acceso', icon: 'ban', danger: true, onSelect: () => setDeactivating(trainer) }
                          : { label: 'Reactivar acceso', icon: 'rotate', onSelect: () => void doReactivate(trainer) },
                      ]} />
                    </td>
                  </tr>
                );
              }) : <SkeletonRows rows={4} columns={3} />}
            </tbody>
          </table>
        </div>
        {data && data.totalCount > TRAINER_PAGE_SIZE ? (
          <Pagination className={styles.pagination} page={data.page} pageSize={TRAINER_PAGE_SIZE} totalCount={data.totalCount}
            noun={data.totalCount === 1 ? 'entrenador' : 'entrenadores'}
            onPageChange={(next) => setParams((current) => { const nextParams = new URLSearchParams(current); if (next > 1) nextParams.set('page', String(next)); else nextParams.delete('page'); return nextParams; }, { replace: true })} />
        ) : null}
      </>
    );
  }

  const pending = invitations.data?.items ?? [];
  return (
    <>
      <div className="sx-page-head">
        <div><h1>Entrenadores</h1><p>{summary}</p></div>
        <div className="sx-actions"><Button variant="primary" icon="userPlus" onClick={() => setInviting(true)}>Invitar entrenador</Button></div>
      </div>

      <div className={styles.cols}>
        <div className={styles.left}><div className="sx-table-wrap">{body}</div></div>

        <aside className={`sx-card ${styles.invites}`} aria-label="Invitaciones">
          <div className="sx-card-head">
            <div><h3>Invitaciones</h3><p>{invitations.data ? (invitations.data.totalCount === 0 ? 'No hay invitaciones sin activar' : `${formatCount(invitations.data.totalCount)} sin activar`) : 'Cargando…'}</p></div>
          </div>
          {invitations.isError ? (
            <p className={styles.empty} role="alert">No pudimos cargar las invitaciones. <button type="button" className="sx-link" style={{ border: 0, background: 'none', padding: 0, font: 'inherit', cursor: 'pointer' }} onClick={() => void invitations.refetch()}>Probar de nuevo</button></p>
          ) : !invitations.data ? (
            <div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={36} /><Skeleton width="100%" height={36} /></div>
          ) : pending.length === 0 ? (
            <p className={styles.empty}>Cuando invites a alguien, vas a ver acá si ya activó su cuenta.</p>
          ) : (
            <ul className="sx-rows">
              {pending.map((invitation) => {
                const status = STATUS[invitation.status];
                const canResend = Date.parse(invitation.nextResendAt) <= now;
                return (
                  <li key={invitation.accountId}>
                    <span className={styles.inviteMain}>
                      <span className={styles.inviteHead}><strong>{displayEmail(invitation.email)}</strong><Badge tone={status.tone}>{status.label}</Badge></span>
                      <small>
                        Enviada el {when(invitation.queuedAt)}.{' '}
                        {invitation.status === 'Pending' ? `El link vence el ${when(invitation.expiresAt)}.` : null}
                        {!canResend ? ` Podés reenviarla desde el ${when(invitation.nextResendAt)}.` : null}
                      </small>
                    </span>
                    <span className={styles.inviteActions}>
                      <Button size="sm" icon="refresh" disabled={!canResend || resend.isPending} onClick={() => void doResend(invitation)}
                        aria-label={`Reenviar la invitación de ${displayEmail(invitation.email)}`}>Reenviar</Button>
                      {invitation.status !== 'Cancelled' ? (
                        <Button size="sm" variant="ghost" onClick={() => setCancelling(invitation)}
                          aria-label={`Cancelar la invitación de ${displayEmail(invitation.email)}`}>Cancelar</Button>
                      ) : null}
                    </span>
                  </li>
                );
              })}
            </ul>
          )}
          <p className={styles.tip}>Las invitaciones se pueden reenviar una hora después del último envío. Reenviar invalida el link anterior.</p>
        </aside>
      </div>

      {inviting ? <InviteTrainerModal onClose={() => setInviting(false)} onInvite={submitInvite} /> : null}
      <DeactivateTrainerModal trainer={deactivating} busy={deactivate.isPending} onCancel={() => setDeactivating(null)} onConfirm={() => void confirmDeactivate()} />
      <CancelInvitationModal invitation={cancelling} busy={cancel.isPending} onCancel={() => setCancelling(null)} onConfirm={() => void confirmCancel()} />
    </>
  );
}
