import { Link } from 'react-router-dom';
import { Button, EmptyState, Icon, Skeleton } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { access } from '@/app/access';
import { errorMessage } from '@/lib/http';
import { countLabel, dayTitle, exerciseSummary, totalExercises, useStudentRoutine } from '../api';
import styles from './RoutineTab.module.css';

/** Ficha "Rutina" tab: Trainers see the published routine and open the builder; GymAdmins are told who edits it. */
export function RoutineTab({ studentId, studentActive }: { studentId: number; studentActive: boolean }) {
  const account = useAccount();
  const trainer = access.trainer(account);
  const routine = useStudentRoutine(studentId, trainer);
  const editPath = `/students/${studentId}/rutina`;

  if (!trainer) {
    return (
      <div className="sx-card">
        <EmptyState title="Las rutinas las arman los entrenadores">
          Cada entrenador arma y edita la rutina de sus alumnos desde esta pestaña. El alumno la ve en su app.
        </EmptyState>
      </div>
    );
  }
  if (routine.isError) {
    return (
      <div className="sx-card">
        <EmptyState title="No pudimos cargar la rutina" art="error" role="alert" action={<Button icon="refresh" onClick={() => void routine.refetch()}>Probar de nuevo</Button>}>
          {errorMessage(routine.error)}
        </EmptyState>
      </div>
    );
  }
  if (routine.data === undefined) {
    return <div className="sx-card" aria-busy="true"><div className={styles.skel}><Skeleton width="40%" height={20} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /></div></div>;
  }
  const data = routine.data;
  if (!data) {
    return (
      <div className="sx-card">
        <EmptyState title="Todavía no tiene rutina"
          action={studentActive ? <Link className="sx-btn sx-btn--primary" to={editPath}><Icon name="plus" />Armar rutina</Link> : undefined}>
           {studentActive ? 'Armá los días con sus ejercicios. El alumno la ve en su app cuando la publiques.' : 'La ficha está inactiva. Reactivala para armarle una rutina.'}
        </EmptyState>
      </div>
    );
  }
  return (
    <section className="sx-card">
      <div className="sx-card-head">
        <div>
          <h3>{data.title?.trim() || 'Rutina sin título'}</h3>
          <p>{countLabel(data.days.length, 'día', 'días')}, {countLabel(totalExercises(data), 'ejercicio', 'ejercicios')}</p>
        </div>
        <Link className="sx-btn sx-btn--primary sx-btn--sm" to={editPath}><Icon name="edit" />Editar rutina</Link>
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
    </section>
  );
}
