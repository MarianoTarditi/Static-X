import type { CSSProperties } from 'react';
import type { Occupancy, StaffClass } from '../api';
import { businessClock, businessDateOf, businessMinutes, dayNumber, dayMonth, longDay, seriesIndex, shortDay } from '../time';
import styles from './Classes.module.css';

const HOUR_PX = 56;
const TONES = [styles.c0, styles.c1, styles.c2, styles.c3];

export const toneClass = (name: string, names: string[]) => TONES[seriesIndex(name, names)]!;

/** "13/16", "Lleno" or "Cancelada" for a block, with the fill fraction for its bar. */
export function capacityText(item: StaffClass, occupancy: Occupancy | undefined): { label: string; tone: 'cap' | 'full' | 'off'; fill: number } {
  if (item.isCancelled || occupancy?.isCancelled) return { label: 'Cancelada', tone: 'off', fill: 0 };
  if (!occupancy) return { label: `–/${item.capacity}`, tone: 'cap', fill: 0 };
  const taken = Math.min(occupancy.capacity, occupancy.capacity - occupancy.availableSeats);
  const fill = occupancy.capacity > 0 ? taken / occupancy.capacity : 0;
  return occupancy.availableSeats === 0 ? { label: 'Lleno', tone: 'full', fill: 1 } : { label: `${occupancy.activeReservationCount}/${occupancy.capacity}`, tone: 'cap', fill };
}

interface Placed { item: StaffClass; column: number; start: number; end: number; lane: number; lanes: number }

/** Places classes in day columns and splits overlapping ones into side-by-side lanes. */
function place(classes: StaffClass[], days: string[]): Placed[] {
  const placed: Placed[] = [];
  days.forEach((day, column) => {
    const own = classes
      .filter((item) => businessDateOf(item.startsAt) === day)
      .map((item) => {
        const start = businessMinutes(item.startsAt);
        const end = businessDateOf(item.endsAt) === day ? Math.max(start + 15, businessMinutes(item.endsAt)) : 24 * 60;
        return { item, column, start, end, lane: 0, lanes: 1 };
      })
      .sort((a, b) => a.start - b.start || a.item.id.localeCompare(b.item.id));
    let cluster: Placed[] = [];
    let clusterEnd = -1;
    const close = () => { const lanes = Math.max(1, ...cluster.map((entry) => entry.lane + 1)); cluster.forEach((entry) => { entry.lanes = lanes; }); };
    for (const entry of own) {
      if (entry.start >= clusterEnd && cluster.length) { close(); cluster = []; }
      const used = new Set(cluster.filter((other) => other.end > entry.start).map((other) => other.lane));
      let lane = 0;
      while (used.has(lane)) lane += 1;
      entry.lane = lane;
      cluster.push(entry);
      clusterEnd = Math.max(clusterEnd, entry.end);
      placed.push(entry);
    }
    if (cluster.length) close();
  });
  return placed;
}

export interface WeekCalendarProps {
  days: string[];
  classes: StaffClass[];
  occupancy: Map<string, Occupancy>;
  names: string[];
  trainerName: (accountId: string) => string;
  selectedId: string | null;
  onSelect: (id: string) => void;
  today: string;
  now: Date;
}

/** Week grid (day columns × hours) with tinted class blocks, today's shading and the current-time line. */
export function WeekCalendar({ days, classes, occupancy, names, trainerName, selectedId, onSelect, today, now }: WeekCalendarProps) {
  const placed = place(classes, days);
  const startHour = Math.min(7, ...placed.map((entry) => Math.floor(entry.start / 60)));
  const endHour = Math.max(22, ...placed.map((entry) => Math.ceil(entry.end / 60)));
  const hours = Array.from({ length: endHour - startHour + 1 }, (_, index) => startHour + index);
  const columns: CSSProperties = { gridTemplateColumns: `56px repeat(${days.length}, minmax(0, 1fr))` };
  const todayIndex = days.indexOf(today);
  const nowMinutes = todayIndex >= 0 ? businessMinutes(now.toISOString()) : -1;
  const showNow = nowMinutes >= startHour * 60 && nowMinutes <= endHour * 60;

  return (
    <div className={styles.scroll}>
      <div className={`${styles.cgrid} ${styles.head}`} style={columns}>
        <div />
        {days.map((day) => (
          <div key={day} className={day === today ? `${styles.dh} ${styles.dhToday}` : styles.dh}>
            {shortDay(day)}<strong>{dayNumber(day)}</strong>
          </div>
        ))}
      </div>
      <div className={`${styles.cgrid} ${styles.body}`} style={{ ...columns, height: (endHour - startHour) * HOUR_PX }}>
        <div className={styles.hours} aria-hidden="true">
          {hours.map((hour) => <span key={hour} className={styles.hr} style={{ top: (hour - startHour) * HOUR_PX }}>{String(hour).padStart(2, '0')}:00</span>)}
        </div>
        {hours.map((hour) => <i key={hour} className={styles.hl} style={{ top: (hour - startHour) * HOUR_PX }} aria-hidden="true" />)}
        {todayIndex >= 0 ? <div className={styles.todayCol} style={{ gridColumn: `${todayIndex + 2} / span 1` }} aria-hidden="true" /> : null}
        {todayIndex >= 0 && showNow ? (
          <div className={styles.nowl} style={{ top: ((nowMinutes - startHour * 60) / 60) * HOUR_PX, gridColumn: `${todayIndex + 2} / span 1` }} aria-hidden="true"><b /></div>
        ) : null}
        {placed.map(({ item, column, start, end, lane, lanes }) => {
          const cap = capacityText(item, occupancy.get(item.id));
          const top = ((start - startHour * 60) / 60) * HOUR_PX + 2;
          const height = Math.max(24, ((end - start) / 60) * HOUR_PX - 4);
          const day = days[column]!;
          const detail = [businessClock(item.startsAt), item.room, trainerName(item.trainerAccountId)].filter(Boolean).join(', ');
          const classes = [styles.blk, toneClass(item.name, names)];
          if (item.id === selectedId) classes.push(styles.sel);
          if (item.isCancelled) classes.push(styles.cancelled);
          return (
            <button key={item.id} type="button" className={classes.join(' ')} aria-pressed={item.id === selectedId}
              aria-label={`${item.name}, ${longDay(day)} ${dayMonth(day)}, de ${businessClock(item.startsAt)} a ${businessClock(item.endsAt)}, ${cap.label === 'Lleno' ? 'sin lugares libres' : cap.label}`}
              style={{
                top, height, gridColumn: `${column + 2} / span 1`,
                left: `calc(4px + (100% - 8px) * ${lane} / ${lanes})`, width: `calc((100% - 8px) / ${lanes} - ${lanes > 1 ? 2 : 0}px)`,
              }}
              onClick={() => onSelect(item.id)}>
              <span className={styles.bt}><strong>{item.name}</strong><span className={styles[cap.tone]}>{cap.label}</span></span>
              {height >= 40 ? <small>{detail}</small> : null}
              <span className={styles.bar}><i style={{ width: `${Math.round(cap.fill * 100)}%` }} /></span>
            </button>
          );
        })}
      </div>
    </div>
  );
}
