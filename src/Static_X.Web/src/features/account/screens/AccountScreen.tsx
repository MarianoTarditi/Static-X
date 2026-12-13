import { useEffect, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { Avatar, Badge, Button, EmptyState, Skeleton } from '@/components/ui';
import { useAccount, useSession } from '@/app/SessionProvider';
import { roleLabel } from '@/app/roles';
import { access } from '@/app/access';
import { NotificationPreferences } from '@/features/notifications/NotificationPreferences';
import { useMemberships } from '@/features/memberships/api';
import { usePageTitle } from '@/lib/usePageTitle';
import { ChangePasswordModal } from '../components/ChangePasswordModal';
import styles from './Account.module.css';

/** My account: identity, password, gym memberships and sign-out (only what the API supports). */
export function AccountScreen() {
  usePageTitle('Mi cuenta');
  const account = useAccount();
  const { session, state } = useSession();
  const memberships = useMemberships();
  const [changing, setChanging] = useState(false);
  const location = useLocation();
  const busy = state.status === 'authenticated' && state.busy;
  useEffect(() => {
    if (location.hash === '#notification-preferences') document.getElementById('notification-preferences')?.scrollIntoView?.();
  }, [location.key, location.hash]);

  return (
    <>
      <div className="sx-page-head"><div><h1>Mi cuenta</h1><p>Tu correo, tu contraseña y los gimnasios a los que tenés acceso.</p></div></div>
      <div className={styles.cols}>
        <div className={styles.col}>
          <div className="sx-card">
            <div className="sx-card-head"><div><h3>Tus datos</h3></div></div>
            <div className="sx-card-body">
              <div className={styles.prof}>
                <Avatar name={account.email} size="xl" />
                <div><strong>{account.email}</strong><p>{roleLabel(account.role)}{account.isPlatformAdministrator && account.role !== 4 ? ', con acceso a la plataforma' : ''}</p></div>
              </div>
              <div className={styles.fl}>
                <label className="sx-label" htmlFor="account-email">Email</label>
                <input id="account-email" className={`sx-input ${styles.ro}`} value={account.email} readOnly aria-describedby="account-email-hint" />
                <p className="sx-hint" id="account-email-hint">Es el correo con el que iniciás sesión.</p>
              </div>
            </div>
          </div>
          <div className="sx-card">
            <div className="sx-card-head"><div><h3>Seguridad</h3></div></div>
            <div className="sx-card-body">
              <div className={styles.row}>
                <span><strong>Contraseña</strong><small>Al cambiarla se cierran tus sesiones en todos los dispositivos.</small></span>
                <Button size="sm" icon="lock" onClick={() => setChanging(true)} disabled={busy}>Cambiar contraseña</Button>
              </div>
            </div>
          </div>
          {access.gymAdmin(account) ? <NotificationPreferences account={account} /> : null}
        </div>
        <div className={styles.col}>
          <div className="sx-card">
            <div className="sx-card-head"><div><h3>Tus gimnasios</h3><p>Elegí con cuál trabajar. Solo ves los que tienen tu acceso habilitado.</p></div></div>
            {memberships.isPending ? (
              <ul className={`sx-rows ${styles.gyms}`} aria-busy="true" aria-label="Cargando gimnasios">
                {[0, 1].map((row) => <li key={row}><Skeleton width={36} height={36} /><span className={styles.gymName}><Skeleton width="50%" height={12} /></span></li>)}
              </ul>
            ) : memberships.isError ? (
              <EmptyState title="No pudimos cargar tus gimnasios" art="error" role="alert"
                action={<Button icon="refresh" onClick={() => void memberships.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState>
            ) : memberships.data.length === 0 ? (
              <div className="sx-card-body"><p className="sx-hint" style={{ margin: 0 }}>Todavía no tenés gimnasios disponibles.</p></div>
            ) : (
              <ul className={`sx-rows ${styles.gyms}`}>
                {memberships.data.map((membership) => (
                  <li key={membership.gymId}>
                    <span className="sx-ws-mark" aria-hidden="true">{membership.gymName.trim().charAt(0).toLocaleUpperCase('es-AR')}</span>
                    <span className={styles.gymName}><strong>{membership.gymName}</strong><small>{roleLabel(membership.role)}</small></span>
                    {membership.gymId === account.gymId
                      ? <Badge tone="success">Elegido</Badge>
                      : <Button variant="ghost" size="sm" disabled={busy} aria-label={`Cambiar a ${membership.gymName}`}
                          onClick={() => void session.selectMembership(membership.gymId)}>Cambiar</Button>}
                  </li>
                ))}
              </ul>
            )}
          </div>
          <div className="sx-card">
            <div className={`sx-card-body ${styles.out}`}>
              <p>Cerrás sesión en este dispositivo. Tus otros dispositivos siguen conectados.</p>
              <Button icon="logout" onClick={() => void session.logout()} loading={busy}>Cerrar sesión</Button>
            </div>
          </div>
        </div>
      </div>
      <ChangePasswordModal open={changing} onClose={() => setChanging(false)} />
    </>
  );
}
