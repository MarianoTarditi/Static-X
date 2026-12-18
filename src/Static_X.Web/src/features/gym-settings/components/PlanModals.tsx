import { useState } from 'react';
import { Button, Field, Modal, useToast } from '@/components/ui';
import { ApiError, isAbort } from '@/lib/http';
import { LIMITS, settingsError, useSettingsMutations, type GymPlan } from '../api';
import styles from './GymSettings.module.css';

/** Creates or edits a plan. Every student pays the general gym tariff regardless of plan. */
export function PlanModal({ plan, onClose }: { plan: GymPlan | null; onClose: () => void }) {
  const toast = useToast();
  const { createPlan, updatePlan } = useSettingsMutations();
  const [name, setName] = useState(plan?.name ?? '');
  const [description, setDescription] = useState(plan?.description ?? '');
  const [errors, setErrors] = useState<{ name?: string; description?: string; form?: string }>({});
  const busy = createPlan.isPending || updatePlan.isPending;

  const submit = async () => {
    if (busy) return;
    const next: typeof errors = {};
    if (!name.trim()) next.name = 'Escribí el nombre del plan. Por ejemplo: Pase libre';
    else if (name.trim().length > LIMITS.planName) next.name = `Usá hasta ${LIMITS.planName} caracteres.`;
    if (description.trim().length > LIMITS.planDescription) next.description = `Usá hasta ${LIMITS.planDescription} caracteres.`;
    setErrors(next);
    if (Object.keys(next).length > 0) return;
    const input = { name: name.trim(), description: description.trim() || null,
      // The weekly booking limit belongs to the archived class module: preserve any stored value unchanged.
      ...(plan?.weeklyBookingLimit != null ? { weeklyBookingLimit: plan.weeklyBookingLimit } : {}) };
    try {
      if (plan) {
        await updatePlan.mutateAsync({ planId: plan.id, input });
        onClose();
        toast({ tone: 'success', title: 'Plan actualizado' });
        return;
      }
      const created = await createPlan.mutateAsync(input);
      onClose();
      toast({ tone: 'success', title: 'Plan creado', description: `Ya podés asignar ${created.name} a tus alumnos.` });
    } catch (error) {
      if (isAbort(error)) return;
      setErrors({ form: error instanceof ApiError && error.status === 409 ? 'El plan está archivado y ya no se puede editar.' : settingsError(error) });
    }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title={plan ? `Editar ${plan.name}` : 'Nuevo plan'}
      description="Todos los alumnos pagan la tarifa general del gimnasio, tengan o no un plan."
      footer={<>
        <Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" onClick={() => void submit()} loading={busy}>{plan ? 'Guardar cambios' : 'Crear plan'}</Button>
      </>}>
      <form className={styles.stack} onSubmit={(event) => { event.preventDefault(); void submit(); }} noValidate>
        <Field label="Nombre del plan" value={name} onChange={(event) => setName(event.target.value)} error={errors.name}
          maxLength={LIMITS.planName} autoComplete="off" placeholder="Pase libre" />
        <Field label="Qué incluye (opcional)" value={description} onChange={(event) => setDescription(event.target.value)} error={errors.description}
          maxLength={LIMITS.planDescription} autoComplete="off" placeholder="Sala libre y musculación" />
        {errors.form ? <p className={styles.err} role="alert">{errors.form}</p> : null}
        <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
      </form>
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
      description="No se puede asignar a más alumnos. Los que ya lo tienen lo conservan. No se puede desarchivar."
      footer={<>
        <Button onClick={onClose} disabled={archivePlan.isPending}>Cancelar</Button>
        <Button variant="danger" onClick={() => void confirm()} loading={archivePlan.isPending}>Archivar plan</Button>
      </>}>
      {error ? <p className={styles.err} role="alert">{error}</p> : null}
    </Modal>
  );
}
