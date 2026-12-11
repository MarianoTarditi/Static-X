import type { Occupancy, StaffClass } from '../api';
import { businessClock, businessDateOf, dayMonth, dayNumber, longDay, shortDay } from '../time';
import { capacityText, toneClass } from './WeekCalendar';
import styles from './Classes.module.css';

/** Day view: the selected day's classes as rows, for narrow screens. */
export function DayList({ days, day, classes, occupancy, names, trainerName, selectedId, onDay, onSelect }: {
  days: string[]; day: string; classes: StaffClass[]; occupancy: Map<string, Occupancy>; names: string[];
  trainerName: (accountId: string) => string; selectedId: string | null; onDay: (day: string) => void; onSelect: (id: string) => void;
}) {
  const own = classes.filter((item) => businessDateOf(item.startsAt) === day);
  return (
    <>
      <div className={styles.days} role="group" aria-label="Día" style={{ gridTemplateColumns: `repeat(${days.length}, minmax(0, 1fr))` }}>
        {days.map((date) => (
          <button key={date} type="button" className={date === day ? styles.on : undefined} aria-pressed={date === day}
            aria-label={`${longDay(date)} ${dayMonth(date)}`} onClick={() => onDay(date)}>
            <small>{shortDay(date)}</small><strong>{dayNumber(date)}</strong>
          </button>
        ))}
      </div>
      {own.length === 0 ? <p className={styles.dempty}>No hay clases programadas para este día.</p> : (
        <ul className={styles.dlist}>
          {own.map((item) => {
            const cap = capacityText(item, occupancy.get(item.id));
            return (
              <li key={item.id}>
                <button type="button" className={`${styles.drow} ${toneClass(item.name, names)} ${item.id === selectedId ? styles.drowSel : ''} ${item.isCancelled ? styles.cancelled : ''}`}
                  aria-pressed={item.id === selectedId} onClick={() => onSelect(item.id)}>
                  <span className={styles.tm}>{businessClock(item.startsAt)}</span>
                  <span className={styles.cl}>
                    <strong>{item.name}</strong>
                    <small>{[item.room, trainerName(item.trainerAccountId)].filter(Boolean).join(', ')}</small>
                    <span className={styles.cb} aria-hidden="true"><i style={{ width: `${Math.round(cap.fill * 100)}%` }} /></span>
                    <small className={styles[cap.tone]}>{cap.label === 'Lleno' ? 'Lleno' : cap.tone === 'off' ? 'Cancelada' : `${cap.label} lugares ocupados`}</small>
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      )}
    </>
  );
}
