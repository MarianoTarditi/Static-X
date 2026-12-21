import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Badge, Button, EmptyState, Icon, Skeleton, useToast } from '@/components/ui';
import { useAccount, useSession } from '@/app/SessionProvider';
import { roleLabel } from '@/app/roles';
import { homePath } from '@/app/routing';
import { usePageTitle } from '@/lib/usePageTitle';
import { useMemberships, useUnavailableMemberships, useWorkspaceOptions, type UnavailableMembership } from '../api';
import { CreateGymModal } from '../components/CreateGymModal';
import styles from './Memberships.module.css';

const UNAVAILABLE_BADGE: Record<UnavailableMembership['status'], string> = {
  PendingActivation: 'Pendiente de habilitación',
  Suspended: 'Suspendido',
};

/** Explains why a gym cannot be entered yet, with refresh and sign-out actions. */
function UnavailableGymCard({ membership, onRefresh, refreshing, onLogout, busy }: {
  membership: UnavailableMembership; onRefresh: () => void; refreshing: boolean; onLogout: () => void; busy: boolean;
}) {
  const pending = membership.status === 'PendingActivation';
  return (
    <EmptyState
      title={pending ? `Tu gimnasio «${membership.gymName}» todavía no está habilitado` : `El gimnasio «${membership.gymName}» está suspendido`}
      action={
        <span className={styles.cardActions}>
          <Button variant="secondary" icon="refresh" onClick={onRefresh} loading={refreshing}>Actualizar</Button>
          <Button variant="ghost" icon="logout" onClick={onLogout} disabled={busy}>Cerrar sesión</Button>
        </span>
      }>
      {pending
        ? 'Static-X está terminando de configurar tu gimnasio (precio y habilitación). Vas a poder entrar apenas quede habilitado.'
        : 'El acceso a este gimnasio está suspendido. Comunicate con Static-X para reactivarlo.'}
    </EmptyState>
  );
}

/** Gym workspace selection: lists usable memberships and switches the selected one. */
export function MembershipSelectionScreen() {
  usePageTitle('Elegí tu gimnasio');
  const account = useAccount();
  const { session, state } = useSession();
  const navigate = useNavigate();
  const memberships = useMemberships();
  const unavailable = useUnavailableMemberships();
  const unavailableList = unavailable.data ?? [];
  const refresh = () => { void memberships.refetch(); void unavailable.refetch(); };
  const refreshing = memberships.isFetching || unavailable.isFetching;
  const [choosing, setChoosing] = useState<number | null>(null);
  const busy = state.status === 'authenticated' && state.busy;
  const { canCreateGym } = useWorkspaceOptions();
  const [creating, setCreating] = useState(false);
  const toast = useToast();

  const choose = async (gymId: number) => {
    if (gymId === account.gymId) { navigate(homePath(account)); return; }
    setChoosing(gymId);
    await session.selectMembership(gymId);
    setChoosing(null);
    const next = session.getSnapshot();
    if (next.status === 'authenticated' && next.account.gymId === gymId) navigate(homePath(next.account));
  };

  let body;
  if (memberships.isPending) {
    body = (
      <div aria-busy="true" aria-label="Cargando gimnasios">
        {[0, 1, 2].map((row) => (
          <div key={row} className={styles.skeletonRow}>
            <Skeleton width={36} height={36} />
            <span style={{ flex: 1 }}><Skeleton width="40%" height={12} /><Skeleton width="20%" height={10} style={{ marginTop: 6 }} /></span>
          </div>
        ))}
      </div>
    );
  } else if (memberships.isError) {
    body = (
      <EmptyState title="No pudimos cargar tus gimnasios" art="error" role="alert"
        action={<Button variant="secondary" icon="refresh" onClick={() => void memberships.refetch()}>Probar de nuevo</Button>}>
        Revisá tu conexión y probá de nuevo.
      </EmptyState>
    );
  } else if (memberships.data.length === 0 && unavailable.isPending) {
    body = <div aria-busy="true" aria-label="Cargando gimnasios"><div className={styles.skeletonRow}><Skeleton width="40%" height={12} /></div></div>;
  } else if (memberships.data.length === 0 && unavailableList.length > 0) {
    body = (
      <div className={styles.unavailableCards}>
        {unavailableList.map((membership) => (
          <UnavailableGymCard key={membership.gymId} membership={membership} onRefresh={refresh} refreshing={refreshing}
            onLogout={() => void session.logout()} busy={busy} />
        ))}
      </div>
    );
  } else if (memberships.data.length === 0) {
    body = (
      <EmptyState title="Todavía no tenés gimnasios disponibles"
        action={<Button variant="secondary" icon="refresh" onClick={refresh} loading={refreshing}>Actualizar</Button>}>
        Puede que tu invitación esté pendiente o que tu gimnasio esté suspendido. Pedile a la administración de tu gimnasio que revise tu acceso.
      </EmptyState>
    );
  } else {
    body = (
      <ul className={styles.list}>
        {memberships.data.map((membership) => {
          const current = membership.gymId === account.gymId;
          return (
            <li key={membership.gymId}>
              <button type="button" className={styles.option} disabled={busy} aria-busy={choosing === membership.gymId || undefined}
                onClick={() => void choose(membership.gymId)}>
                <span className="sx-ws-mark" aria-hidden="true">{membership.gymName.trim().charAt(0).toLocaleUpperCase('es-AR')}</span>
                <span className={styles.name}><strong>{membership.gymName}</strong><small>{roleLabel(membership.role)}</small></span>
                {current ? <Badge tone="success">Elegido</Badge> : null}
                <Icon name="chevronRight" className={styles.go} />
              </button>
            </li>
          );
        })}
        {unavailableList.map((membership) => (
          <li key={`unavailable-${membership.gymId}`}>
            <div className={`${styles.option} ${styles.unavailable}`} aria-disabled="true">
              <span className="sx-ws-mark" aria-hidden="true">{membership.gymName.trim().charAt(0).toLocaleUpperCase('es-AR')}</span>
              <span className={styles.name}><strong>{membership.gymName}</strong><small>{roleLabel(membership.role)}</small></span>
              <Badge tone={membership.status === 'Suspended' ? 'danger' : 'warning'}>{UNAVAILABLE_BADGE[membership.status]}</Badge>
            </div>
          </li>
        ))}
      </ul>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div>
          <h1>Elegí tu gimnasio</h1>
          <p>Elegí con qué gimnasio querés trabajar. Podés cambiarlo cuando quieras desde el menú.</p>
        </div>
        {canCreateGym ? <Button variant="primary" icon="plus" onClick={() => setCreating(true)}>Crear gimnasio</Button> : null}
      </div>
      <section className={`sx-card ${styles.card}`} aria-label="Gimnasios disponibles">{body}</section>
      {creating ? (
        <CreateGymModal onClose={() => setCreating(false)} onDone={() => {
          setCreating(false);
          toast({ tone: 'success', title: 'Gimnasio creado. Static-X lo va a habilitar en breve.' });
        }} />
      ) : null}
    </>
  );
}
