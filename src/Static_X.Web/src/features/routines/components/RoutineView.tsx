import { useState } from 'react';
import { Icon } from '@/components/ui';
import { useTabNavigation } from '@/components/ui/Tabs';
import { dayTitle, exerciseSummary, type Routine } from '../api';
import { RestTimer } from './RestTimer';
import styles from './RoutineView.module.css';

/**
 * Student-facing routine: day selector, progress and exercises with a "done" mark.
 * The trainer preview uses local marks; the student app supplies saved progress.
 */
export function RoutineView({ routine, initialDay = 0, progress }: {
  routine: Pick<Routine, 'days' | 'instructions'>; initialDay?: number;
  progress?: {
    marks?: ReadonlySet<string>; disabled: boolean; onSet: (day: number, exercise: number, completed: boolean) => void;
    /** Marks or clears the listed exercises of a day; resolves once every change was confirmed. */
    onSetDay?: (day: number, exercises: number[], completed: boolean) => Promise<void>;
  };
}) {
  const [active, setActive] = useState(Math.min(initialDay, Math.max(0, routine.days.length - 1)));
  const [done, setDone] = useState<Record<string, boolean>>({});
  const [bulkBusy, setBulkBusy] = useState(false);
  const { setTabRef, onTabKeyDown } = useTabNavigation();
  const day = routine.days[active];
  if (!day) return null;
  const isCompleted = (key: string) => progress ? progress.marks?.has(key) ?? false : Boolean(done[key]);
  const doneCount = day.exercises.filter((_, index) => isCompleted(`${active}-${index}`)).length;
  const allDone = day.exercises.length > 0 && doneCount === day.exercises.length;
  /** Marks every pending exercise of the day (or clears all when the day is complete). */
  const setWholeDay = async () => {
    const completed = !allDone;
    const targets = day.exercises.map((_, index) => index).filter((index) => isCompleted(`${active}-${index}`) !== completed);
    if (!progress) { setDone((current) => ({ ...current, ...Object.fromEntries(targets.map((index) => [`${active}-${index}`, completed])) })); return; }
    if (!progress.onSetDay) return;
    setBulkBusy(true);
    try { await progress.onSetDay(active, targets, completed); } catch { /* The owner reports the failure. */ } finally { setBulkBusy(false); }
  };
  const percent = day.exercises.length ? Math.round((doneCount / day.exercises.length) * 100) : 0;
  return (
    <div className={styles.view}>
      {routine.days.length > 1 ? (
        <div className={styles.dtabs} role="tablist" aria-label="Días de la rutina">
          {routine.days.map((item, index) => (
            <button key={index} ref={(node) => setTabRef(index, node)} type="button" role="tab" aria-selected={index === active}
              tabIndex={index === active ? 0 : -1} className={index === active ? styles.on : undefined}
              title={dayTitle(item, index)} onClick={() => setActive(index)}
              onKeyDown={(event) => onTabKeyDown(event, index, routine.days.length, setActive)}>Día {index + 1}</button>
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
          const isDone = isCompleted(key);
          return (
            <li key={key} className={`${styles.item}${isDone ? ` ${styles.done}` : ''}`}>
              <button type="button" className={styles.row} aria-pressed={isDone} disabled={progress?.disabled || bulkBusy} onClick={() => {
                if (progress) progress.onSet(active, index, !isDone);
                else setDone((current) => ({ ...current, [key]: !isDone }));
              }}>
                <span className={styles.ck} aria-hidden="true">{isDone ? <Icon name="checkBold" /> : null}</span>
                <span className={styles.et}>
                  <strong>{exercise.name}</strong>
                  <small>{exerciseSummary(exercise)}</small>
                  {exercise.notes ? <small className={styles.note}>{exercise.notes}</small> : null}
                </span>
              </button>
              {exercise.restSeconds ? <RestTimer seconds={exercise.restSeconds} position={index + 1} /> : null}
            </li>
          );
        })}
      </ul>
      {day.exercises.length > 0 && (!progress || progress.onSetDay) ? (
        <div className={styles.dayDone}>
          <button type="button" className={`sx-btn sx-btn--sm ${allDone ? 'sx-btn--ghost' : 'sx-btn--primary'}`} disabled={progress?.disabled || bulkBusy}
            onClick={() => void setWholeDay()}>
            <Icon name={allDone ? 'rotate' : 'checkBold'} />{bulkBusy ? 'Guardando…' : allDone ? 'Desmarcar día' : 'Marcar día completo'}
          </button>
        </div>
      ) : null}
      {day.instructions ? <p className={styles.tip}><Icon name="infoCircle" /><span>{day.instructions}</span></p> : null}
      {routine.instructions ? <p className={styles.tip}><Icon name="infoCircle" /><span>{routine.instructions}</span></p> : null}
    </div>
  );
}
