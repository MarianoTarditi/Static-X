import { useState } from 'react';
import { Badge, Button } from '@/components/ui';
import { useAccount, useSession } from '@/app/SessionProvider';
import { access } from '@/app/access';
import { roleLabel } from '@/app/roles';
import { useMemberships } from '@/features/memberships/api';
import { usePageTitle } from '@/lib/usePageTitle';
import { ChangeEmailModal } from '../components/ChangeEmailModal';
import { ChangePasswordModal } from '../components/ChangePasswordModal';
import { ProfileCard } from '../components/ProfileCard';
import { SessionsSection } from '../components/SessionsSection';
import styles from './Account.module.css';

/** My account: name, sign-in email change, password, active sessions and, only with 2+ gyms, the gym switcher. */
export function AccountScreen() {
  usePageTitle('Mi cuenta');
  const account = useAccount();
  const { session, state } = useSession();
  const memberships = useMemberships();
  // The switcher only helps with 2+ gyms; a single gym is named in the profile card instead.
  const switchable = memberships.data ?? [];
  const [changing, setChanging] = useState(false);
  const [changingEmail, setChangingEmail] = useState(false);
  const busy = state.status === 'authenticated' && state.busy;

  return (
    <>
      <div className="sx-page-head"><div><h1>Mi cuenta</h1><p>Tus datos, tu contraseña y los dispositivos con sesión abierta.</p></div></div>
      <div className={styles.cols}>
        <div className={styles.col}>
          <ProfileCard onChangeEmail={() => setChangingEmail(true)} />
          <div className="sx-card">
            <div className="sx-card-head"><div><h3>Seguridad</h3></div></div>
            <div className="sx-card-body">
              <div className={styles.row}>
                <span><strong>Contraseña</strong><small>Al cambiarla se cierran tus sesiones en todos los dispositivos.</small></span>
                <Button size="sm" icon="lock" onClick={() => setChanging(true)} disabled={busy}>Cambiar contraseña</Button>
              </div>
            </div>
          </div>
        </div>
        <div className={styles.col}>
          {access.platformOnly(account) || switchable.length < 2 ? null : <div className="sx-card">
            <div className="sx-card-head"><div><h3>Tus gimnasios</h3><p>Elegí con cuál trabajar. Solo ves los que tienen tu acceso habilitado.</p></div></div>
            <ul className={`sx-rows ${styles.gyms}`}>
              {switchable.map((membership) => (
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
          </div>}
          <div className={`sx-card ${styles.sessionsCard}`}><SessionsSection /></div>
        </div>
      </div>
      <ChangePasswordModal open={changing} onClose={() => setChanging(false)} />
      <ChangeEmailModal open={changingEmail} onClose={() => setChangingEmail(false)} />
    </>
  );
}
