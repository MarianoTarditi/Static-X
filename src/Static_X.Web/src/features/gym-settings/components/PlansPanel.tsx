import { useState } from 'react';
import { ActionMenu, Badge, Button, EmptyState, Skeleton, Switch } from '@/components/ui';
import { formatCount } from '@/lib/format';
import { settingsError, usePlans, type GymPlan } from '../api';
import { ArchivePlanModal, PlanModal } from './PlanModals';
import styles from './GymSettings.module.css';

type Dialog = { kind: 'create' } | { kind: 'edit' | 'archive'; plan: GymPlan } | null;

const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;

/** Plan catalog (GET/POST/PUT/DELETE /api/gym/settings/plans). Plans carry no price: every student pays the general tariff. */
export function PlansPanel() {
  const [showArchived, setShowArchived] = useState(false);
  const plans = usePlans(showArchived);
  const list = plans.data ?? [];
  const [dialog, setDialog] = useState<Dialog>(null);
  const active = list.filter((plan) => !plan.archivedAt);
  return (
    <div className={styles.stack}>
      <div className="sx-table-wrap">
        <div className="sx-card-head">
          <div><h3>Planes</h3><p>{plans.data ? (active.length === 0 ? 'Todavía no hay planes' : plural(active.length, 'plan activo', 'planes activos')) : 'Cargando planes'}</p></div>
          <div className="sx-actions">
            <Switch label="Ver archivados" checked={showArchived} onChange={(event) => setShowArchived(event.target.checked)} />
            <Button size="sm" icon="plus" onClick={() => setDialog({ kind: 'create' })}>Nuevo plan</Button>
          </div>
        </div>
        {plans.isError ? (
          <EmptyState title="No pudimos cargar los planes" art="error" role="alert"
            action={<Button size="sm" icon="refresh" onClick={() => void plans.refetch()}>Reintentar</Button>}>
            {settingsError(plans.error)}
          </EmptyState>
        ) : plans.data && list.length === 0 ? (
          <EmptyState title={showArchived ? 'No hay planes' : 'Todavía no hay planes'}
            action={<Button size="sm" variant="primary" icon="plus" onClick={() => setDialog({ kind: 'create' })}>Crear el primer plan</Button>}>
            Los planes sirven para organizar a tus alumnos. Todos pagan la tarifa general del gimnasio.
          </EmptyState>
        ) : (
          <div className="sx-table-scroll">
            <table className="sx-table">
              <thead><tr><th scope="col">Plan</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
              <tbody>
                {!plans.data ? Array.from({ length: 3 }, (_, row) => (
                  <tr key={row} aria-hidden="true"><td><Skeleton width={160} height={12} /></td><td /></tr>
                )) : list.map((plan) => {
                  return (
                    <tr key={plan.id}>
                      <td className={styles.planCell}>
                        <span className={styles.planName}>
                          <strong>{plan.name}{plan.archivedAt ? <> <Badge>Archivado</Badge></> : null}</strong>
                          {plan.description ? <small>{plan.description}</small> : null}
                        </span>
                      </td>
                      <td className={styles.act}>
                        <ActionMenu label={`Opciones de ${plan.name}`} actions={[
                          ...(plan.archivedAt ? [] : [{ label: 'Editar', icon: 'edit' as const, onSelect: () => setDialog({ kind: 'edit', plan }) }]),
                          ...(plan.archivedAt ? [] : [{ label: 'Archivar', icon: 'trash' as const, danger: true, onSelect: () => setDialog({ kind: 'archive', plan }) }]),
                        ]} />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {dialog?.kind === 'create' ? <PlanModal plan={null} onClose={() => setDialog(null)} /> : null}
      {dialog?.kind === 'edit' ? <PlanModal plan={dialog.plan} onClose={() => setDialog(null)} /> : null}
      {dialog?.kind === 'archive' ? <ArchivePlanModal plan={dialog.plan} onClose={() => setDialog(null)} /> : null}
    </div>
  );
}
