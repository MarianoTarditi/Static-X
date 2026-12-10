import { useState } from 'react';
import { Icon } from '@/components/ui';
import { dayTitle, exerciseSummary, type Routine } from '../api';
import styles from './RoutineView.module.css';

/**
 * Student-facing routine: day selector, progress and exercises with a "done" mark.
 * Done marks are local to this screen only; the API does not store workout progress.
 */
export function RoutineView({ routine, initialDay = 0 }: { routine: Pick<Routine, 'days' | 'instructions'>; initialDay?: number }) {
  const [active, setActive] = useState(Math.min(initialDay, Math.max(0, routine.days.length - 1)));
  const [done, setDone] = useState<Record<string, boolean>>({});
  const day = routine.days[active];
  if (!day) return null;
  const doneCount = day.exercises.filter((_, index) => done[`${active}-${index}`]).length;
  const percent = day.exercises.length ? Math.round((doneCount / day.exercises.length) * 100) : 0;
  return (
    <div className={styles.view}>
      {routine.days.length > 1 ? (
        <div className={styles.dtabs} role="tablist" aria-label="Días de la rutina">
          {routine.days.map((item, index) => (
            <button key={index} type="button" role="tab" aria-selected={index === active} className={index === active ? styles.on : undefined}
              title={dayTitle(item, index)} onClick={() => setActive(index)}>Día {index + 1}</button>
          ))}
        </div>
      ) : null}
      <h3 className={styles.dayName}>{dayTitle(day, active)}</h3>
      <div className={styles.prog}>
        <span>{doneCount} de {day.exercises.length} hechos</span>
        <div className="sx-meter" role="progressbar" aria-label="Ejercicios hechos" aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
          <span style={{ width: `${percent}%` }} />
        </div>
      </div>
      <ul className={styles.exl}>
        {day.exercises.map((exercise, index) => {
          const key = `${active}-${index}`;
          const isDone = Boolean(done[key]);
          return (
            <li key={key} className={isDone ? styles.done : undefined}>
              <button type="button" className={styles.row} aria-pressed={isDone} onClick={() => setDone((current) => ({ ...current, [key]: !isDone }))}>
                <span className={styles.ck} aria-hidden="true">{isDone ? <Icon name="checkBold" /> : null}</span>
                <span className={styles.et}>
                  <strong>{exercise.name}</strong>
                  <small>{exerciseSummary(exercise)}</small>
                  {exercise.notes ? <small className={styles.note}>{exercise.notes}</small> : null}
                </span>
              </button>
            </li>
          );
        })}
      </ul>
      {day.instructions ? <p className={styles.tip}><Icon name="infoCircle" /><span>{day.instructions}</span></p> : null}
      {routine.instructions ? <p className={styles.tip}><Icon name="infoCircle" /><span>{routine.instructions}</span></p> : null}
    </div>
  );
}
