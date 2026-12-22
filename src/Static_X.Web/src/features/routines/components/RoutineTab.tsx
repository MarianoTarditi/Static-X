import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, ConfirmDialog, EmptyState, Icon, Select, Skeleton, useToast } from '@/components/ui';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { errorMessage } from '@/lib/http';
import { countLabel, dayTitle, exerciseSummary, routineEditorPath, totalExercises, useDeleteRoutine, useStudentRoutine, useStudentRoutines } from '../api';
import styles from './RoutineTab.module.css';

/** Ficha "Rutina" tab: staff who can see routines pick one of the student's, and create, edit or delete it as their permissions allow. */
export function RoutineTab({ studentId, studentActive }: { studentId: number; studentActive: boolean }) {
  const { can } = useCan();
  const visible = can(Module.Routines, Action.View);
  const canCreate = studentActive && can(Module.Routines, Action.Create);
  const toast = useToast();
  const list = useStudentRoutines(studentId, visible);
  const [chosen, setChosen] = useState<number | null>(null);
  const [deleting, setDeleting] = useState(false);
  const remove = useDeleteRoutine(studentId);
  const routines = list.data ?? [];
  const selectedId = routines.some((item) => item.id === chosen) ? chosen : routines[0]?.id ?? null;
  const routine = useStudentRoutine(studentId, selectedId, visible);
  const createPath = routineEditorPath(studentId, 'nueva');

  if (!visible) return null;
  const failure = list.isError ? list : routine.isError ? routine : null;
  if (failure) {
    return (
      <div className="sx-card">
        <EmptyState title="No pudimos cargar la rutina" art="error" role="alert" action={<Button icon="refresh" onClick={() => void failure.refetch()}>Probar de nuevo</Button>}>
          {errorMessage(failure.error)}
        </EmptyState>
      </div>
    );
  }
  if (list.data === undefined) return <Loading />;
  if (routines.length === 0) {
    return (
      <div className="sx-card">
        <EmptyState title="Todavía no tiene rutina"
          action={canCreate ? <Link className="sx-btn sx-btn--primary" to={createPath}><Icon name="plus" />Armar rutina</Link> : undefined}>
          {canCreate ? 'Armá los días con sus ejercicios. El alumno la ve en su app cuando la publiques.'
            : studentActive ? 'Cuando le armen una rutina, la vas a ver acá.' : 'La ficha está inactiva. Reactivala para armarle una rutina.'}
        </EmptyState>
      </div>
    );
  }
  const data = routine.data;
  const summary = routines.find((item) => item.id === selectedId)!;
  const name = data?.name ?? summary.name;

  return (
    <section className="sx-card">
      <div className={`sx-card-head ${styles.head}`}>
        <Select className={styles.picker} label={countLabel(routines.length, 'rutina asignada', 'rutinas asignadas')} value={String(selectedId)}
          options={routines.map((item) => ({ value: String(item.id), label: item.name }))} onChange={(event) => setChosen(Number(event.target.value))} />
        <div className={`sx-actions ${styles.actions}`}>
          {canCreate ? <Link className="sx-btn sx-btn--secondary sx-btn--sm" to={createPath}><Icon name="plus" />Nueva rutina</Link> : null}
          {can(Module.Routines, Action.Update) ? <Link className="sx-btn sx-btn--primary sx-btn--sm" to={routineEditorPath(studentId, summary.id)} aria-label={`Editar ${name}`}><Icon name="edit" />Editar</Link> : null}
          {can(Module.Routines, Action.Delete) ? <Button size="sm" variant="ghost" icon="trash" aria-label={`Eliminar ${name}`} onClick={() => setDeleting(true)}>Eliminar</Button> : null}
        </div>
      </div>
      {data ? (
        <>
          <div className={styles.meta}>
            <h3>{data.name}</h3>
            <p>{countLabel(data.days.length, 'día', 'días')}, {countLabel(totalExercises(data), 'ejercicio', 'ejercicios')}</p>
          </div>
          <div className={styles.days}>
            {data.days.map((day, index) => (
              <div key={index} className={styles.day}>
                <span className="sx-eyebrow">Día {index + 1}</span>
                <h4>{dayTitle(day, index)}</h4>
                <ol>
                  {day.exercises.map((exercise, row) => (
                    <li key={row}><strong>{exercise.name}</strong><small>{exerciseSummary(exercise)}</small></li>
                  ))}
                </ol>
              </div>
            ))}
          </div>
          {data.instructions ? <p className={styles.instr}><Icon name="infoCircle" />{data.instructions}</p> : null}
        </>
      ) : <div className={styles.skel} aria-busy="true"><Skeleton width="40%" height={20} /><Skeleton width="100%" height={40} /></div>}

      <ConfirmDialog open={deleting} tone="danger" title={`¿Eliminar la rutina «${name}»?`} confirmIcon="trash"
        confirmLabel="Eliminar rutina" busyLabel="Eliminando…" busy={remove.isPending} error={remove.isError ? errorMessage(remove.error) : undefined}
        effects={['El alumno deja de verla en su app.', 'También se borra el progreso que marcó en esta rutina.', 'Sus otras rutinas no cambian.']}
        onCancel={() => { setDeleting(false); remove.reset(); }}
        onConfirm={() => remove.mutate(summary.id, {
          onSuccess: () => { setDeleting(false); setChosen(null); toast({ tone: 'success', title: 'Rutina eliminada', description: `Eliminaste «${name}».` }); },
        })} />
    </section>
  );
}

function Loading() {
  return <div className="sx-card" aria-busy="true"><div className={styles.skel}><Skeleton width="40%" height={20} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /></div></div>;
}
