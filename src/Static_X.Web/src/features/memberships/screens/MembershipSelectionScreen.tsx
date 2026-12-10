import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Badge, Button, EmptyState, Icon, Skeleton } from '@/components/ui';
import { useAccount, useSession } from '@/app/SessionProvider';
import { roleLabel } from '@/app/roles';
import { homePath } from '@/app/routing';
import { usePageTitle } from '@/lib/usePageTitle';
import { useMemberships } from '../api';
import styles from './Memberships.module.css';

/** Gym workspace selection: lists usable memberships and switches the selected one. */
export function MembershipSelectionScreen() {
  usePageTitle('Elegí tu gimnasio');
  const account = useAccount();
  const { session, state } = useSession();
  const navigate = useNavigate();
  const memberships = useMemberships();
  const [choosing, setChoosing] = useState<number | null>(null);
  const busy = state.status === 'authenticated' && state.busy;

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
  } else if (memberships.data.length === 0) {
    body = (
      <EmptyState title="Todavía no tenés gimnasios disponibles"
        action={<Button variant="secondary" icon="refresh" onClick={() => void memberships.refetch()} loading={memberships.isFetching}>Actualizar</Button>}>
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
      </ul>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div>
          <h1>Elegí tu gimnasio</h1>
          <p>{account.isPlatformAdministrator ? 'Elegí un gimnasio para trabajar con sus datos. La administración de la plataforma sigue disponible en Gimnasios.' : 'Elegí con qué gimnasio querés trabajar. Podés cambiarlo cuando quieras desde el menú.'}</p>
        </div>
      </div>
      <section className={`sx-card ${styles.card}`} aria-label="Gimnasios disponibles">{body}</section>
    </>
  );
}
