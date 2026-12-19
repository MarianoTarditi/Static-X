import { useState } from 'react';
import { Button, Icon } from '@/components/ui';
import { useTabNavigation } from '@/components/ui/Tabs';
import { VideoPlayerModal } from '@/features/videos/components/VideoModals';
import { dayTitle, exerciseSummary, type Routine } from '../api';
import styles from './RoutineView.module.css';

/**
 * Student-facing routine: day selector, progress and exercises with a "done" mark.
 * The trainer preview uses local marks; the student app supplies saved progress.
 */
export function RoutineView({ routine, initialDay = 0, progress }: {
  routine: Pick<Routine, 'days' | 'instructions'>; initialDay?: number;
  progress?: { marks?: ReadonlySet<string>; disabled: boolean; onSet: (day: number, exercise: number, completed: boolean) => void };
}) {
  const [active, setActive] = useState(Math.min(initialDay, Math.max(0, routine.days.length - 1)));
  const [done, setDone] = useState<Record<string, boolean>>({});
  const [playing, setPlaying] = useState<{ id: string; title: string } | null>(null);
  const { setTabRef, onTabKeyDown } = useTabNavigation();
  const day = routine.days[active];
  if (!day) return null;
  const isCompleted = (key: string) => progress ? progress.marks?.has(key) ?? false : Boolean(done[key]);
  const doneCount = day.exercises.filter((_, index) => isCompleted(`${active}-${index}`)).length;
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
            <li key={key} className={isDone ? styles.done : undefined}>
              <button type="button" className={styles.row} aria-pressed={isDone} disabled={progress?.disabled} onClick={() => {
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
              {exercise.videoId ? <Button size="sm" variant="ghost" icon="play"
                onClick={() => setPlaying({ id: exercise.videoId!, title: exercise.name })}>Ver demostración</Button> : null}
            </li>
          );
        })}
      </ul>
      {day.instructions ? <p className={styles.tip}><Icon name="infoCircle" /><span>{day.instructions}</span></p> : null}
      {routine.instructions ? <p className={styles.tip}><Icon name="infoCircle" /><span>{routine.instructions}</span></p> : null}
      {playing ? <VideoPlayerModal video={playing} onClose={() => setPlaying(null)} /> : null}
    </div>
  );
}
