import { useAccount } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { usePageTitle } from '@/lib/usePageTitle';
import { NotificationInbox } from './NotificationBell';

export function NotificationHistoryScreen() {
  const account = useAccount();
  usePageTitle('Historial de notificaciones');

  return (
    <>
      <div className="sx-page-head"><div><h1>Historial de notificaciones</h1><p>Consulte sus avisos agrupados por día.</p></div></div>
      <NotificationInbox key={JSON.stringify(accountKey(account))} account={account} history />
    </>
  );
}
