import { useNavigate } from 'react-router-dom';
import { Avatar, Icon } from '@/components/ui';
import { useMenu } from '@/components/ui/useMenu';
import { useSession } from '@/app/SessionProvider';
import { roleLabel } from '@/app/roles';
import type { Account } from '@/app/session';
import { useMemberships } from '@/features/memberships/api';
import { useTheme } from '@/lib/theme';
import styles from './Layout.module.css';

/** Account menu from the top bar: personal links, theme selector (stored per device) and sign-out. */
export function UserMenu({ account }: { account: Account }) {
  const { session, state } = useSession();
  const navigate = useNavigate();
  const { open, toggle, close, triggerRef, menuRef } = useMenu<HTMLButtonElement>();
  const [theme, setTheme] = useTheme();
  const memberships = useMemberships();
  const gym = memberships.data?.find((membership) => membership.gymId === account.gymId);
  const context = [roleLabel(account.role), gym?.gymName].filter(Boolean).join(', ');
  const busy = state.status === 'authenticated' && state.busy;
  const go = (path: string) => { close(false); navigate(path); };

  return (
    <div className={styles.userAnchor}>
      <button ref={triggerRef} type="button" className="sx-topbar-user" aria-haspopup="menu" aria-expanded={open}
        aria-controls={open ? 'user-menu' : undefined} aria-label={`Menú de ${account.email}`} onClick={toggle}>
        <Avatar name={account.email} size="sm" />
        <span className={styles.userText}><strong>{account.email}</strong><small>{roleLabel(account.role)}</small></span>
        <Icon name={open ? 'chevronUp' : 'chevronDown'} style={{ color: 'var(--text-muted)' }} />
      </button>
      {open ? (
        <div ref={menuRef} className={`sx-usermenu ${styles.userMenu}`} id="user-menu" role="menu" aria-label={`Menú de ${account.email}`}>
          <div className="sx-usermenu-head">
            <Avatar name={account.email} />
            <span><strong>{account.email}</strong><small>{context}</small></span>
          </div>
          <hr className="sx-usermenu-sep" />
          <button type="button" className="sx-usermenu-item" role="menuitem" onClick={() => go('/account')}><Icon name="user" />Mi cuenta</button>
          {(memberships.data?.length ?? 0) > 1 ? (
            <button type="button" className="sx-usermenu-item" role="menuitem" onClick={() => go('/memberships')}><Icon name="switch" />Cambiar de gimnasio</button>
          ) : null}
          <hr className="sx-usermenu-sep" />
          <span className="sx-usermenu-label" id="theme-label">Tema</span>
          <div className="sx-theme-toggle" role="radiogroup" aria-labelledby="theme-label">
            <button type="button" role="radio" aria-checked={theme === 'light'} onClick={() => setTheme('light')}><Icon name="sun" />Claro</button>
            <button type="button" role="radio" aria-checked={theme === 'dark'} onClick={() => setTheme('dark')}><Icon name="moon" />Oscuro</button>
          </div>
          <p className="sx-usermenu-hint">Se guarda en este dispositivo.</p>
          <hr className="sx-usermenu-sep" />
          <button type="button" className="sx-usermenu-item" role="menuitem" disabled={busy}
            onClick={() => { close(false); void session.logout(); }}>
            <Icon name="logout" />Cerrar sesión
          </button>
        </div>
      ) : null}
    </div>
  );
}
