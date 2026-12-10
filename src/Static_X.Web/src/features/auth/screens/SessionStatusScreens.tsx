import { Button, EmptyState } from '@/components/ui';
import { useSession } from '@/app/SessionProvider';
import { usePageTitle } from '@/lib/usePageTitle';
import styles from './SessionStatus.module.css';

/** Shown while the session is being confirmed; never a blank page. */
export function SessionPendingScreen() {
  usePageTitle('Cargando');
  return (
    <div className={styles.page} role="status" aria-live="polite">
      <img src="/brand/static-x-mark.svg" alt="" className={styles.mark} />
      <p>Cargando tu sesión…</p>
    </div>
  );
}

/** Reconnect screen when the identity cannot be confirmed (never assume anonymous or signed-in). */
export function SessionErrorScreen({ message }: { message: string }) {
  const { session } = useSession();
  usePageTitle('No pudimos confirmar tu sesión');
  return (
    <div className={styles.page}>
      <div className={styles.card}>
        <EmptyState title="No pudimos confirmar tu sesión" art="error" role="alert"
          action={<Button variant="primary" icon="refresh" onClick={() => void session.restore()}>Probar de nuevo</Button>}>
          {message}
        </EmptyState>
      </div>
    </div>
  );
}
