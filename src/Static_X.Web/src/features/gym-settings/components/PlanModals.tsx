import { useState } from 'react';
import { Badge, Button, Field, Modal, useToast } from '@/components/ui';
import { tariffOn, type PassPrice } from '@/features/payments/api';
import { businessToday } from '@/lib/dates';
import { formatDate, formatMoney, pesosToCents } from '@/lib/format';
import { ApiError, isAbort } from '@/lib/http';
import { LIMITS, settingsError, useSettingsMutations, type GymPlan } from '../api';
import styles from './GymSettings.module.css';

const PRICE_HINT = 'Cada alumno con este plan paga el precio vigente el día que empieza su nueva cuota, aunque pague por adelantado.';

function priceError(error: unknown) {
  if (error instanceof ApiError && error.status === 409) return 'Ya hay un precio para esa fecha. Elegí otra fecha.';
  if (error instanceof ApiError && error.status === 404) return 'Ese plan ya no existe. Actualizá la lista.';
  return settingsError(error);
}

function validatePrice(amount: string, from: string, today: string) {
  const cents = pesosToCents(amount);
  const errors: { amount?: string; from?: string } = {};
  if (cents === null || cents < 1 || cents > LIMITS.maxPriceCents) errors.amount = 'Ingresá el precio en pesos. Por ejemplo: 42.000';
  if (!/^\d{4}-\d{2}-\d{2}$/.test(from) || from < today) errors.from = `Elegí hoy o una fecha posterior. Por ejemplo: ${formatDate(today)}`;
  return { cents, errors };
}

/** Creates or edits a plan and optionally sets its first price. */
export function PlanModal({ plan, onClose }: { plan: GymPlan | null; onClose: () => void }) {
  const toast = useToast();
  const { createPlan, updatePlan, schedulePrice } = useSettingsMutations();
  const today = businessToday();
  const [name, setName] = useState(plan?.name ?? '');
  const [description, setDescription] = useState(plan?.description ?? '');
  const [weeklyLimit, setWeeklyLimit] = useState(plan?.weeklyBookingLimit?.toString() ?? '');
  const [amount, setAmount] = useState('');
  const [from, setFrom] = useState(today);
  const [errors, setErrors] = useState<{ name?: string; description?: string; weeklyLimit?: string; amount?: string; from?: string; form?: string }>({});
  const busy = createPlan.isPending || updatePlan.isPending || schedulePrice.isPending;

  const submit = async () => {
    if (busy) return;
    const next: typeof errors = {};
    if (!name.trim()) next.name = 'Escribí el nombre del plan. Por ejemplo: Pase libre';
    else if (name.trim().length > LIMITS.planName) next.name = `Usá hasta ${LIMITS.planName} caracteres.`;
    if (description.trim().length > LIMITS.planDescription) next.description = `Usá hasta ${LIMITS.planDescription} caracteres.`;
    const limit = weeklyLimit.trim();
    if (limit && (!/^\d+$/.test(limit) || Number(limit) < 1 || Number(limit) > 2_147_483_647))
      next.weeklyLimit = 'Ingrese un número entero positivo válido.';
    const withPrice = !plan && amount.trim() !== '';
    const price = withPrice ? validatePrice(amount, from, today) : null;
    Object.assign(next, price?.errors);
    setErrors(next);
    if (Object.keys(next).length > 0) return;
    const input = { name: name.trim(), description: description.trim() || null,
      ...(limit ? { weeklyBookingLimit: Number(limit) } : plan?.weeklyBookingLimit != null ? { weeklyBookingLimit: null } : {}) };
    try {
      if (plan) {
        await updatePlan.mutateAsync({ planId: plan.id, input });
        onClose();
        toast({ tone: 'success', title: 'Plan actualizado' });
        return;
      }
      const created = await createPlan.mutateAsync(input);
      if (price?.cents) {
        try {
          await schedulePrice.mutateAsync({ planId: created.id, amountCents: price.cents, effectiveFrom: from });
        } catch (error) {
          if (isAbort(error)) return;
          onClose();
          toast({ tone: 'warning', title: `Creamos ${created.name}, pero sin precio`, description: `${priceError(error)} Cargalo desde Precios.` });
          return;
        }
      }
      onClose();
      toast({ tone: 'success', title: 'Plan creado', description: price?.cents ? `${created.name}: ${formatMoney(price.cents)} desde el ${formatDate(from)}.` : `Cargá el precio de ${created.name} antes de asignarlo.` });
    } catch (error) {
      if (isAbort(error)) return;
      setErrors({ form: error instanceof ApiError && error.status === 409 ? 'El plan está archivado y ya no se puede editar.' : settingsError(error) });
    }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title={plan ? `Editar ${plan.name}` : 'Nuevo plan'}
      description={plan ? 'El precio se cambia desde Precios.' : 'Los alumnos sin plan siguen pagando la tarifa general.'}
      footer={<>
        <Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" onClick={() => void submit()} loading={busy}>{plan ? 'Guardar cambios' : 'Crear plan'}</Button>
      </>}>
      <form className={styles.stack} onSubmit={(event) => { event.preventDefault(); void submit(); }} noValidate>
        <Field label="Nombre del plan" value={name} onChange={(event) => setName(event.target.value)} error={errors.name}
          maxLength={LIMITS.planName} autoComplete="off" placeholder="Pase libre" />
        <Field label="Qué incluye (opcional)" value={description} onChange={(event) => setDescription(event.target.value)} error={errors.description}
          maxLength={LIMITS.planDescription} autoComplete="off" placeholder="Sala libre, 3 clases por semana" />
        <Field label="Límite semanal de reservas" inputMode="numeric" value={weeklyLimit} error={errors.weeklyLimit}
          onChange={(event) => setWeeklyLimit(event.target.value)} hint="De lunes a domingo. Deje el campo vacío para no establecer un límite." />
        {!plan ? (
          <div className={styles.two}>
            <Field label="Precio por cuota (opcional)" inputMode="decimal" autoComplete="off" value={amount} error={errors.amount}
              hint="Sin el signo $. Podés cargarlo después." onChange={(event) => setAmount(event.target.value)} />
            <Field label="Rige desde" type="date" min={today} value={from} error={errors.from} onChange={(event) => setFrom(event.target.value)} />
          </div>
        ) : null}
        {errors.form ? <p className={styles.err} role="alert">{errors.form}</p> : null}
        <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
      </form>
    </Modal>
  );
}

/** Immutable price history of a plan and the form to schedule the next one (today or later). */
export function PlanPricesModal({ plan, prices, onClose }: { plan: GymPlan; prices: PassPrice[] | undefined; onClose: () => void }) {
  const toast = useToast();
  const { schedulePrice } = useSettingsMutations();
  const today = businessToday();
  const { current } = tariffOn(prices ?? [], today);
  const [amount, setAmount] = useState('');
  const [from, setFrom] = useState(today);
  const [errors, setErrors] = useState<{ amount?: string; from?: string; form?: string }>({});
  const busy = schedulePrice.isPending;

  const submit = async () => {
    if (busy) return;
    const { cents, errors: next } = validatePrice(amount, from, today);
    setErrors(next);
    if (Object.keys(next).length > 0 || cents === null) return;
    try {
      await schedulePrice.mutateAsync({ planId: plan.id, amountCents: cents, effectiveFrom: from });
      onClose();
      toast({ tone: 'success', title: from === today ? 'Precio actualizado' : 'Precio programado', description: `${plan.name}: ${formatMoney(cents)} desde el ${formatDate(from)}.` });
    } catch (error) {
      if (!isAbort(error)) setErrors({ form: priceError(error) });
    }
  };

  const history = [...(prices ?? [])].reverse();
  return (
    <Modal open onClose={onClose} busy={busy} title={`Precios de ${plan.name}`} description={PRICE_HINT}
      footer={<>
        <Button onClick={onClose} disabled={busy}>Cerrar</Button>
        <Button variant="primary" onClick={() => void submit()} loading={busy}>Programar precio</Button>
      </>}>
      <div className={styles.stack}>
        {history.length > 0 ? (
          <dl className="sx-summary">
            {history.map((price) => (
              <span key={price.id} style={{ display: 'contents' }}>
                <dt>Desde el {formatDate(price.effectiveFrom)}</dt>
                <dd>{formatMoney(price.amountCents)}{' '}
                  {price.id === current?.id ? <Badge tone="success">Vigente</Badge> : price.effectiveFrom > today ? <Badge tone="info">Programado</Badge> : null}
                </dd>
              </span>
            ))}
          </dl>
        ) : <p className="sx-hint" style={{ margin: 0 }}>Este plan todavía no tiene precio. Sin precio no se pueden registrar pagos de sus alumnos.</p>}
        <form className={styles.two} onSubmit={(event) => { event.preventDefault(); void submit(); }} noValidate>
          <Field label="Precio por cuota, en pesos" inputMode="decimal" autoComplete="off" value={amount} error={errors.amount}
            hint="Sin el signo $." onChange={(event) => setAmount(event.target.value)} />
          <Field label="Rige desde" type="date" min={today} value={from} error={errors.from}
            hint="Hoy o una fecha posterior." onChange={(event) => setFrom(event.target.value)} />
          <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
        </form>
        <p className="sx-hint" style={{ margin: 0 }}>Los precios no se pueden editar ni borrar, y no puede haber dos con la misma fecha. Los pagos ya registrados no cambian.</p>
        {errors.form ? <p className={styles.err} role="alert">{errors.form}</p> : null}
      </div>
    </Modal>
  );
}

/** Archives a plan: existing assignments remain, new assignments are rejected. */
export function ArchivePlanModal({ plan, onClose }: { plan: GymPlan; onClose: () => void }) {
  const toast = useToast();
  const { archivePlan } = useSettingsMutations();
  const [error, setError] = useState<string | null>(null);
  const confirm = async () => {
    try {
      await archivePlan.mutateAsync(plan.id);
      onClose();
      toast({ tone: 'info', title: 'Plan archivado', description: `${plan.name} ya no se puede asignar. Los alumnos que lo tienen lo conservan.` });
    } catch (failure) {
      if (!isAbort(failure)) setError(settingsError(failure));
    }
  };
  return (
    <Modal open onClose={onClose} busy={archivePlan.isPending} title={`¿Archivar ${plan.name}?`}
      description="No se puede asignar a más alumnos. Los que ya lo tienen lo conservan y siguen pagando sus precios. No se puede desarchivar."
      footer={<>
        <Button onClick={onClose} disabled={archivePlan.isPending}>Cancelar</Button>
        <Button variant="danger" onClick={() => void confirm()} loading={archivePlan.isPending}>Archivar plan</Button>
      </>}>
      {error ? <p className={styles.err} role="alert">{error}</p> : null}
    </Modal>
  );
}
