import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, Modal, Select, Skeleton, useToast } from '@/components/ui';
import { useAllTrainers, type Trainer } from '@/features/trainers/api';
import { isAbort } from '@/lib/http';
import {
  displayEmail, trainerAssignmentError, useAssignmentMutations, useTrainerAssignment,
} from '../api';
import styles from './Assignments.module.css';

type Editing = 'trainer' | null;

/** Resolves the assigned trainer from the gym's Trainer list; a missing entry is reported as unavailable. */
function trainerLabel(id: string, trainers: Trainer[] | undefined) {
  const trainer = trainers?.find((item) => item.accountId === id);
  if (!trainer) return { name: 'Entrenador no disponible', note: 'Ya no figura en Entrenadores. Asigná a otro o quitá la asignación.' };
  return { name: displayEmail(trainer.email), note: trainer.isEnabled ? null : 'Su acceso está desactivado. Podés asignar a otro entrenador.' };
}

/** GymAdmin card: one optional coach per ficha (GET/PUT/DELETE /api/students/{id}/trainer). */
export function AssignmentsCard({ studentId, studentName }: { studentId: number; studentName: string }) {
  const toast = useToast();
  const assignment = useTrainerAssignment(studentId, true);
  const trainers = useAllTrainers();
  const mutations = useAssignmentMutations(studentId);
  const [editing, setEditing] = useState<Editing>(null);
  const busy = mutations.clearTrainer.isPending;

  const clearTrainer = async () => {
    try {
      await mutations.clearTrainer.mutateAsync();
      toast({ tone: 'success', title: 'Entrenador quitado', description: `${studentName} quedó sin entrenador asignado.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos quitar al entrenador', description: trainerAssignmentError(error) });
    }
  };
  const trainerId = assignment.data;
  const trainer = trainerId ? trainerLabel(trainerId, trainers.data) : null;

  return (
    <div className="sx-card">
      <div className="sx-card-head"><div><h2>Entrenador</h2><p>Dato informativo y opcional: todos los entrenadores del gimnasio pueden ver la ficha y armar su rutina.</p></div></div>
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
      </div>

      {editing === 'trainer' ? (
        <TrainerModal studentId={studentId} studentName={studentName} current={trainerId ?? null} trainers={trainers}
          onClose={() => setEditing(null)} />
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
      description={`Vas a registrar quién acompaña a ${studentName}. Es solo informativo: no cambia quién puede ver su ficha.`}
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
