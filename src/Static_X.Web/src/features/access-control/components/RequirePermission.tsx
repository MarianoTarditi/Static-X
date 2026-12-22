import type { ReactNode } from 'react';
import { Link, Outlet } from 'react-router-dom';
import { Button, EmptyState, Skeleton } from '@/components/ui';
import { MODULE_LABEL } from '../labels';
import { useCan } from '../useCan';
import styles from './AccessControl.module.css';

/** Error state shown when the trainer's permissions could not be loaded. */
export function PermissionsError({ onRetry }: { onRetry: () => void }) {
  return (
    <div className="sx-card">
      <EmptyState title="No pudimos comprobar tus permisos" art="error" role="alert"
        action={<Button icon="refresh" onClick={onRetry}>Probar de nuevo</Button>}>
        Revisá tu conexión y probá de nuevo.
      </EmptyState>
    </div>
  );
}

/** Route guard: renders the screen only with the permission it needs, so opening its address without it explains why instead of failing. */
export function RequirePermission({ module, action, children }: { module: number; action: number; children?: ReactNode }) {
  const { can, pending, failed, retry } = useCan();
  if (can(module, action)) return children ?? <Outlet />;
  if (pending) {
    return (
      <div className={styles.stack} role="status" aria-label="Comprobando tus permisos">
        <Skeleton width={320} height={32} /><Skeleton width="100%" height={160} />
      </div>
    );
  }
  if (failed) return <PermissionsError onRetry={retry} />;
  return (
    <div className="sx-card">
      <EmptyState title="No tenés permiso para entrar acá"
        action={<Link className="sx-btn sx-btn--primary" to="/dashboard">Volver al Panel</Link>}>
        Esta pantalla necesita un permiso de {MODULE_LABEL[module] ?? 'otro módulo'} que tus grupos no incluyen. Pedíselo a un administrador del gimnasio.
      </EmptyState>
    </div>
  );
}
