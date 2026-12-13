import { useState } from 'react';
import { ActionMenu, Badge, Button, EmptyState, Icon, Skeleton, Switch } from '@/components/ui';
import { tariffOn, type PassPrice } from '@/features/payments/api';
import { businessToday } from '@/lib/dates';
import { formatCount, formatDate, formatMoney } from '@/lib/format';
import { settingsError, usePlanPrices, usePlans, type GymPlan } from '../api';
import { ArchivePlanModal, PlanModal, PlanPricesModal } from './PlanModals';
import styles from './GymSettings.module.css';

type Dialog = { kind: 'create' } | { kind: 'edit' | 'prices' | 'archive'; plan: GymPlan } | null;

const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;

/**
 * Plan catalog (GET/POST/PUT/DELETE /api/gym/settings/plans) with each plan's current and next price
 * (GET/POST …/{planId}/prices). Prices are keyed to the start of the student's new coverage period.
 */
export function PlansPanel() {
  const [showArchived, setShowArchived] = useState(false);
  const plans = usePlans(showArchived);
  const list = plans.data ?? [];
  const priceQueries = usePlanPrices(list.map((plan) => plan.id));
  const [dialog, setDialog] = useState<Dialog>(null);
  const today = businessToday();
  const pricesOf = (index: number): PassPrice[] | undefined => priceQueries[index]?.data;
  const active = list.filter((plan) => !plan.archivedAt);
  const scheduled = list
    .map((plan, index) => ({ plan, next: tariffOn(pricesOf(index) ?? [], today).next }))
    .filter((item) => !item.plan.archivedAt && item.next);
  const firstDate = scheduled.map((item) => item.next!.effectiveFrom).sort()[0];

  return (
    <div className={styles.stack}>
      {scheduled.length > 0 && firstDate ? (
        <div className="sx-callout" role="status">
          <Icon name="calendar" />
          <span>
            <strong>{scheduled.length === 1 ? `Precio nuevo programado para ${scheduled[0]!.plan.name}` : `Precios nuevos programados para ${plural(scheduled.length, 'plan', 'planes')}`}</strong>
            <small className={styles.calloutText}>
              Desde el {formatDate(firstDate)}. Cada alumno paga el precio nuevo en la cuota que empieza desde esa fecha, aunque pague por adelantado.
            </small>
          </span>
        </div>
      ) : null}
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
            Sin planes, todos los alumnos pagan la tarifa general. Con planes, cada alumno puede tener uno con su propio precio.
          </EmptyState>
        ) : (
          <div className="sx-table-scroll">
            <table className="sx-table">
              <thead><tr><th scope="col">Plan</th><th scope="col">Precio</th><th scope="col">Precio nuevo</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
              <tbody>
                {!plans.data ? Array.from({ length: 3 }, (_, row) => (
                  <tr key={row} aria-hidden="true"><td><Skeleton width={160} height={12} /></td><td><Skeleton width={70} height={12} /></td><td><Skeleton width={70} height={12} /></td><td /></tr>
                )) : list.map((plan, index) => {
                  const query = priceQueries[index];
                  const { current, next } = tariffOn(pricesOf(index) ?? [], today);
                  return (
                    <tr key={plan.id}>
                      <td className={styles.planCell}>
                        <span className={styles.planName}>
                          <strong>{plan.name}{plan.archivedAt ? <> <Badge>Archivado</Badge></> : null}</strong>
                          {plan.description ? <small>{plan.description}</small> : null}
                          {plan.weeklyBookingLimit != null ? <small>Límite semanal: {plan.weeklyBookingLimit.toLocaleString('es-AR')}</small> : null}
                        </span>
                      </td>
                      <td className="sx-amount">
                        {query?.isError ? <span className={styles.muted}>Sin datos</span>
                          : !query?.data ? <Skeleton width={70} height={12} />
                            : current ? formatMoney(current.amountCents) : <Badge tone="warning">Sin precio</Badge>}
                      </td>
                      <td className={styles.next}>
                        {next ? <><span className="sx-amount">{formatMoney(next.amountCents)}</span><small>desde el {formatDate(next.effectiveFrom)}</small></> : <span className={styles.muted}>—</span>}
                      </td>
                      <td className={styles.act}>
                        <ActionMenu label={`Opciones de ${plan.name}`} actions={[
                          ...(plan.archivedAt ? [] : [{ label: 'Editar', icon: 'edit' as const, onSelect: () => setDialog({ kind: 'edit', plan }) }]),
                          { label: 'Precios', icon: 'cash' as const, onSelect: () => setDialog({ kind: 'prices', plan }) },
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
      {dialog?.kind === 'prices' ? (
        <PlanPricesModal plan={dialog.plan} prices={pricesOf(list.findIndex((plan) => plan.id === dialog.plan.id))} onClose={() => setDialog(null)} />
      ) : null}
      {dialog?.kind === 'archive' ? <ArchivePlanModal plan={dialog.plan} onClose={() => setDialog(null)} /> : null}
    </div>
  );
}
