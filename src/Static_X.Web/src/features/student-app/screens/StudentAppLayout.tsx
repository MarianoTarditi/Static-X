import { NavLink, Outlet } from 'react-router-dom';
import { Icon, type IconName } from '@/components/ui/Icon';
import { useSession } from '@/app/SessionProvider';
import styles from './StudentApp.module.css';

const ITEMS: Array<{ to: string; label: string; icon: IconName; end?: boolean }> = [
  { to: '/app', label: 'Inicio', icon: 'home', end: true },
  { to: '/app/rutina', label: 'Rutina', icon: 'dumbbell' },
  { to: '/app/clases', label: 'Clases', icon: 'calendar' },
  { to: '/app/videos', label: 'Videos', icon: 'video' },
  { to: '/app/pagos', label: 'Pagos', icon: 'card' },
  { to: '/account', label: 'Cuenta', icon: 'user' },
];

/** Student frame: one mobile column with the fixed bottom bar (sx-bottombar) instead of the staff sidebar. */
export function StudentAppLayout() {
  const { state } = useSession();
  const message = state.status === 'authenticated' ? state.message : undefined;
  return (
    <div className={styles.frame}>
      <a className={`sx-skip ${styles.skip}`} href="#content">Saltar al contenido</a>
      <main id="content" tabIndex={-1}>
        {message ? <div className={styles.scr} style={{ paddingBottom: 0 }}><p className={`sx-callout ${styles.banner}`} role="alert"><Icon name="info" />{message}</p></div> : null}
        <Outlet />
      </main>
      <nav className={`sx-bottombar ${styles.bottom}`} aria-label="Principal">
        {ITEMS.map((item) => (
          <NavLink key={item.to} to={item.to} end={item.end} className={({ isActive }) => (isActive ? 'is-active' : undefined)}>
            <Icon name={item.icon} />{item.label}
          </NavLink>
        ))}
      </nav>
    </div>
  );
}
