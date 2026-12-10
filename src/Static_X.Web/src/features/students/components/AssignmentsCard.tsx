import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Badge, Button, Modal, Select, Skeleton, useToast } from '@/components/ui';
import { usePlans } from '@/features/gym-settings/api';
import { useAllTrainers, type Trainer } from '@/features/trainers/api';
import { isAbort } from '@/lib/http';
import {
  displayEmail, planAssignmentError, trainerAssignmentError, useAssignmentMutations, usePlanAssignment, useTrainerAssignment,
} from '../api';
import styles from './Assignments.module.css';

type Editing = 'trainer' | 'plan' | null;

/** Resolves the assigned trainer from the gym's Trainer list; a missing entry is reported as unavailable. */
function trainerLabel(id: string, trainers: Trainer[] | undefined) {
  const trainer = trainers?.find((item) => item.accountId === id);
  if (!trainer) return { name: 'Entrenador no disponible', note: 'Ya no figura en Entrenadores. Asigná a otro o quitá la asignación.' };
  return { name: displayEmail(trainer.email), note: trainer.isEnabled ? null : 'Su acceso está desactivado. Podés asignar a otro entrenador.' };
}

/** GymAdmin card: one optional coach and one optional plan per ficha (GET/PUT/DELETE /api/students/{id}/trainer and /plan). */
export function AssignmentsCard({ studentId, studentName }: { studentId: number; studentName: string }) {
  const toast = useToast();
  const assignment = useTrainerAssignment(studentId, true);
  const planAssignment = usePlanAssignment(studentId, true);
  const trainers = useAllTrainers();
  const mutations = useAssignmentMutations(studentId);
  const [editing, setEditing] = useState<Editing>(null);
  const busy = mutations.clearTrainer.isPending || mutations.clearPlan.isPending;

  const clearTrainer = async () => {
    try {
      await mutations.clearTrainer.mutateAsync();
      toast({ tone: 'success', title: 'Entrenador quitado', description: `${studentName} quedó sin entrenador asignado.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos quitar al entrenador', description: trainerAssignmentError(error) });
    }
  };
  const clearPlan = async () => {
    try {
      await mutations.clearPlan.mutateAsync();
      toast({ tone: 'success', title: 'Plan quitado', description: `${studentName} vuelve a pagar la tarifa general.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos quitar el plan', description: planAssignmentError(error) });
    }
  };

  const trainerId = assignment.data;
  const trainer = trainerId ? trainerLabel(trainerId, trainers.data) : null;
  const plan = planAssignment.data;

  return (
    <div className="sx-card">
      <div className="sx-card-head"><div><h3>Entrenador y plan</h3><p>Solo el entrenador asignado ve esta ficha y arma su rutina.</p></div></div>
      <div className={`sx-card-body ${styles.rows}`}>
        <section className={styles.row} aria-label="Entrenador">
          <div className={styles.info}>
            <span className={styles.key}>Entrenador</span>
            {assignment.isError ? <span className={styles.error} role="alert">No pudimos cargar el entrenador.</span>
              : assignment.data === undefined || (trainerId && !trainers.data && !trainers.isError) ? <Skeleton width={180} height={14} />
              : trainer ? <><strong className={styles.value}>{trainer.name}</strong>{trainer.note ? <small className={styles.note}>{trainer.note}</small> : null}</>
              : <span className={styles.muted}>Sin asignar</span>}
          </div>
          <div className={styles.actions}>
            {assignment.isError ? <Button size="sm" icon="refresh" onClick={() => void assignment.refetch()}>Probar de nuevo</Button> : (
              <>
                <Button size="sm" disabled={assignment.data === undefined || busy} onClick={() => setEditing('trainer')}>
                  {trainerId ? 'Cambiar' : 'Asignar'}
                </Button>
                {trainerId ? <Button size="sm" variant="ghost" disabled={busy} loading={mutations.clearTrainer.isPending}
                  onClick={() => void clearTrainer()}>Quitar</Button> : null}
              </>
            )}
          </div>
        </section>
        <section className={styles.row} aria-label="Plan">
          <div className={styles.info}>
            <span className={styles.key}>Plan</span>
            {planAssignment.isError ? <span className={styles.error} role="alert">No pudimos cargar el plan.</span>
              : planAssignment.data === undefined ? <Skeleton width={160} height={14} />
              : plan ? (
                <span className={styles.planLine}>
                  <strong className={styles.value}>{plan.name}</strong>
                  {plan.archivedAt ? <Badge>Archivado</Badge> : null}
                </span>
              ) : <span className={styles.muted}>Sin plan, paga la tarifa general</span>}
            {plan?.archivedAt ? <small className={styles.note}>El plan está archivado pero se mantiene para esta ficha.</small> : null}
          </div>
          <div className={styles.actions}>
            {planAssignment.isError ? <Button size="sm" icon="refresh" onClick={() => void planAssignment.refetch()}>Probar de nuevo</Button> : (
              <>
                <Button size="sm" disabled={planAssignment.data === undefined || busy} onClick={() => setEditing('plan')}>{plan ? 'Cambiar' : 'Asignar'}</Button>
                {plan ? <Button size="sm" variant="ghost" disabled={busy} loading={mutations.clearPlan.isPending}
                  onClick={() => void clearPlan()}>Quitar</Button> : null}
              </>
            )}
          </div>
        </section>
      </div>

      {editing === 'trainer' ? (
        <TrainerModal studentId={studentId} studentName={studentName} current={trainerId ?? null} trainers={trainers}
          onClose={() => setEditing(null)} />
      ) : null}
      {editing === 'plan' ? (
        <PlanModal studentId={studentId} studentName={studentName} current={plan?.id ?? null} onClose={() => setEditing(null)} />
      ) : null}
    </div>
  );
}

function TrainerModal({ studentId, studentName, current, trainers, onClose }: {
  studentId: number; studentName: string; current: string | null; trainers: ReturnType<typeof useAllTrainers>; onClose: () => void;
}) {
  const toast = useToast();
  const { assignTrainer } = useAssignmentMutations(studentId);
  const options = (trainers.data ?? []).filter((trainer) => trainer.isEnabled);
  const [picked, setPicked] = useState<string | null>(null);
  const value = picked ?? (current && options.some((trainer) => trainer.accountId === current) ? current : '');
  const [error, setError] = useState<string | null>(null);
  const busy = assignTrainer.isPending;

  const submit = async () => {
    if (!value) { setError('Elegí un entrenador de la lista.'); return; }
    if (value === current) { onClose(); return; }
    try {
      await assignTrainer.mutateAsync(value);
      onClose();
      const chosen = options.find((trainer) => trainer.accountId === value);
      toast({ tone: 'success', title: 'Entrenador asignado', description: `${chosen ? displayEmail(chosen.email) : 'El entrenador'} ahora acompaña a ${studentName}.` });
    } catch (failure) {
      if (!isAbort(failure)) setError(trainerAssignmentError(failure));
    }
  };

  let content;
  if (trainers.isError) content = <p className={styles.error} role="alert">No pudimos cargar los entrenadores. Cerrá y probá de nuevo.</p>;
  else if (!trainers.data) content = <Skeleton width="100%" height={40} />;
  else if (options.length === 0) {
    content = (
      <p className={styles.muted}>
        No hay entrenadores con acceso activo. <Link to="/trainers">Invitá a uno desde Entrenadores</Link>.
      </p>
    );
  } else {
    content = (
      <Select label="Entrenador" value={value} error={error ?? undefined} disabled={busy}
        onChange={(event) => { setPicked(event.target.value); setError(null); }}
        options={[{ value: '', label: 'Elegí un entrenador' }, ...options.map((trainer) => ({ value: trainer.accountId, label: displayEmail(trainer.email) }))]} />
    );
  }

  return (
    <Modal open title={current ? 'Cambiar el entrenador' : 'Asignar un entrenador'} onClose={onClose} busy={busy}
      description={`Solo el entrenador asignado va a ver la ficha de ${studentName}. Si cambiás de entrenador, el anterior deja de verla.`}
      footer={<>
        <Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" loading={busy} disabled={!trainers.data || options.length === 0} onClick={() => void submit()}>
          {busy ? 'Guardando…' : 'Guardar'}
        </Button>
      </>}>
      {content}
    </Modal>
  );
}

function PlanModal({ studentId, studentName, current, onClose }: { studentId: number; studentName: string; current: number | null; onClose: () => void }) {
  const toast = useToast();
  const plans = usePlans(false);
  const { assignPlan } = useAssignmentMutations(studentId);
  const [value, setValue] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const busy = assignPlan.isPending;
  const options = plans.data ?? [];
  const selected = value ?? (current !== null && options.some((plan) => plan.id === current) ? String(current) : '');

  const submit = async () => {
    const planId = Number(selected);
    if (!selected || !Number.isSafeInteger(planId)) { setError('Elegí un plan de la lista.'); return; }
    if (planId === current) { onClose(); return; }
    try {
      await assignPlan.mutateAsync(planId);
      onClose();
      const chosen = options.find((plan) => plan.id === planId);
      toast({ tone: 'success', title: 'Plan asignado', description: `${studentName} ahora tiene el plan ${chosen?.name ?? 'elegido'}.` });
    } catch (failure) {
      if (!isAbort(failure)) setError(planAssignmentError(failure));
    }
  };

  let content;
  if (plans.isError) content = <p className={styles.error} role="alert">No pudimos cargar los planes. Cerrá y probá de nuevo.</p>;
  else if (!plans.data) content = <Skeleton width="100%" height={40} />;
  else if (options.length === 0) {
    content = (
      <p className={styles.muted}>
        Todavía no hay planes activos. <Link to="/configuracion?seccion=planes">Crealos en Configuración</Link>.
      </p>
    );
  } else {
    content = (
      <Select label="Plan" value={selected} error={error ?? undefined} disabled={busy}
        onChange={(event) => { setValue(event.target.value); setError(null); }}
        options={[{ value: '', label: 'Elegí un plan' }, ...options.map((plan) => ({ value: String(plan.id), label: plan.name }))]} />
    );
  }

  return (
    <Modal open title={current !== null ? 'Cambiar el plan' : 'Asignar un plan'} onClose={onClose} busy={busy}
      description="El próximo pago usa el precio del plan vigente al inicio de la nueva cobertura. Los pagos ya registrados no cambian."
      footer={<>
        <Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" loading={busy} disabled={!plans.data || options.length === 0} onClick={() => void submit()}>
          {busy ? 'Guardando…' : 'Guardar'}
        </Button>
      </>}>
      {content}
    </Modal>
  );
}
