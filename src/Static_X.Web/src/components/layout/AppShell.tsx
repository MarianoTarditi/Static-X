import { Outlet } from 'react-router-dom';
import { Icon } from '@/components/ui';
import { useAccount, useSession } from '@/app/SessionProvider';
import { ReceptionWindowProvider } from '@/features/reception/floating/ReceptionWindowProvider';
import { Sidebar } from './Sidebar';
import { Topbar } from './Topbar';
import styles from './Layout.module.css';

/** Authenticated frame: skip link, sidebar, top bar and the routed page. */
export function AppShell() {
  const account = useAccount();
  const { state } = useSession();
  const message = state.status === 'authenticated' ? state.message : undefined;
  return (
    <ReceptionWindowProvider>
      <a className="sx-skip" href="#content">Saltar al contenido</a>
      <div className="sx-app">
        <Sidebar account={account} />
        <div className="sx-main">
          <Topbar account={account} />
          <main id="content" className={`sx-content ${styles.main}`} tabIndex={-1}>
            {message ? <p className={`sx-callout ${styles.banner}`} role="alert"><Icon name="info" />{message}</p> : null}
            <Outlet />
          </main>
        </div>
      </div>
    </ReceptionWindowProvider>
  );
}
