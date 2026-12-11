import { useEffect, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Button, EmptyState, Segmented, Skeleton, useToast } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { useAllTrainers } from '@/features/trainers/api';
import { addDays, businessToday } from '@/lib/dates';
import { formatCount } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useClassMutations, useOccupancies, useStaffAgenda, type ClassSettings, type Occupancy, type StaffClass } from '../api';
import { ClassDetail } from '../components/ClassDetail';
import { CancelClassModal, ClassFormModal } from '../components/ClassModals';
import { capacityText, toneClass, WeekCalendar } from '../components/WeekCalendar';
import { businessClock, businessDateOf, dayMonth, dayMonthPadded, dayNumber, longDay, mondayOf, shortDay } from '../time';
import styles from '../components/Classes.module.css';

type View = 'semana' | 'dia';
const DATE = /^\d{4}-\d{2}-\d{2}$/;
const ALL_ROOMS = '__all__';

function useMinuteClock() {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 60_000);
    return () => window.clearInterval(timer);
  }, []);
  return now;
}

/** Day view: the selected day's classes as rows, for narrow screens. */
function DayList({ days, day, classes, occupancy, names, trainerName, selectedId, onDay, onSelect }: {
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

/** Clases y horarios (GymAdmin): weekly or daily agenda, class writes with revisions, enrollees and waitlist assignment. */
export function ClassesScreen() {
  usePageTitle('Clases y horarios');
  const toast = useToast();
  const now = useMinuteClock();
  const today = businessToday(now);
  const [params, setParams] = useSearchParams();
  const weekParam = params.get('semana');
  const monday = weekParam && DATE.test(weekParam) ? mondayOf(weekParam) : mondayOf(today);
  const view: View = params.get('vista') === 'dia' ? 'dia' : 'semana';
  const room = params.get('sala') ?? ALL_ROOMS;
  const selectedId = params.get('clase');

  const agenda = useStaffAgenda(monday, 7);
  const trainers = useAllTrainers();
  const { schedule, reschedule, cancel } = useClassMutations();
  const [editing, setEditing] = useState<StaffClass | 'new' | null>(null);
  const [cancelling, setCancelling] = useState<StaffClass | null>(null);

  const update = (changes: Record<string, string | null>) => setParams((current) => {
    const next = new URLSearchParams(current);
    Object.entries(changes).forEach(([key, value]) => { if (value === null) next.delete(key); else next.set(key, value); });
    return next;
  }, { replace: true });

  const all = useMemo(() => agenda.data ?? [], [agenda.data]);
  const names = useMemo(() => [...new Set(all.map((item) => item.name))], [all]);
  const rooms = useMemo(() => [...new Set(all.map((item) => item.room).filter((value): value is string => Boolean(value)))].sort((a, b) => a.localeCompare(b, 'es-AR')), [all]);
  const visible = room === ALL_ROOMS ? all : all.filter((item) => item.room === room);
  const sunday = addDays(monday, 6);
  const days = Array.from({ length: all.some((item) => businessDateOf(item.startsAt) === sunday) ? 7 : 6 }, (_, index) => addDays(monday, index));
  const dayParam = params.get('dia');
  const day = dayParam && days.includes(dayParam) ? dayParam : days.includes(today) ? today : monday;

  const active = all.filter((item) => !item.isCancelled);
  const occupancyResults = useOccupancies(active.map((item) => item.id));
  const occupancy = new Map<string, Occupancy>();
  const failed = new Set<string>();
  active.forEach((item, index) => {
    const result = occupancyResults[index];
    if (result?.data) occupancy.set(item.id, result.data);
    else if (result?.isError) failed.add(item.id);
  });

  const trainerNames = new Map((trainers.data ?? []).map((trainer) => [trainer.accountId, displayEmail(trainer.email)]));
  const trainerName = (accountId: string) => trainerNames.get(accountId) ?? 'Entrenador';
  const selected = all.find((item) => item.id === selectedId) ?? null;

  let summary = 'Cargando la agenda…';
  if (agenda.data) {
    const range = `Semana del ${dayMonthPadded(monday)} al ${dayMonthPadded(days[days.length - 1]!)}`;
    const classCount = `${formatCount(active.length)} ${active.length === 1 ? 'clase' : 'clases'}`;
    const loaded = active.every((item) => occupancy.has(item.id));
    const capacity = active.reduce((sum, item) => sum + (occupancy.get(item.id)?.capacity ?? 0), 0);
    const taken = active.reduce((sum, item) => sum + (occupancy.get(item.id)?.activeReservationCount ?? 0), 0);
    summary = `${range}, ${classCount}${loaded && capacity > 0 ? `, ${Math.round((taken / capacity) * 100)}% de ocupación` : ''}`;
  }

  const save = async (settings: ClassSettings) => {
    if (editing === 'new') {
      const created = await schedule.mutateAsync(settings);
      setEditing(null);
      const date = businessDateOf(created.startsAt);
      update({ semana: mondayOf(date) === mondayOf(today) ? null : mondayOf(date), dia: date, clase: created.id });
      toast({ tone: 'success', title: 'Clase programada', description: `${created.name}, ${longDay(date).toLocaleLowerCase('es-AR')} ${dayMonth(date)} a las ${businessClock(created.startsAt)}.` });
    } else if (editing) {
      try {
        const saved = await reschedule.mutateAsync({ target: editing, settings });
        setEditing(null);
        update({ clase: saved.id });
        toast({ tone: 'success', title: 'Cambios guardados', description: `${saved.name} quedó actualizada.` });
      } catch (error) {
        // Keep the open form on the latest revision so a retry after a conflict or lost response can succeed.
        const target = editing;
        void agenda.refetch().then((fresh) => {
          const latest = fresh.data?.find((item) => item.id === target.id);
          if (latest) setEditing((current) => (current !== null && current !== 'new' && current.id === latest.id ? latest : current));
        });
        throw error;
      }
    }
  };

  const confirmCancel = async () => {
    if (!cancelling) return;
    const target = cancelling;
    try {
      await cancel.mutateAsync(target);
      setCancelling(null);
      toast({ tone: 'info', title: 'Clase cancelada', description: `${target.name} quedó cancelada y sus reservas se liberaron.` });
    } catch (error) {
      if (isAbort(error)) return;
      setCancelling(null);
      void agenda.refetch();
      toast({ tone: 'danger', title: 'No pudimos cancelar la clase', description: error instanceof ApiError && (error.status === 409 || error.status === 404)
        ? 'La clase cambió o ya fue cancelada mientras la mirabas. Actualizamos la agenda.' : errorMessage(error) });
    }
  };

  const shiftWeek = (weeks: number) => update({ semana: addDays(monday, weeks * 7), dia: null, clase: null });
  const newDate = days.includes(day) && day >= today ? day : today;

  let calendar;
  if (agenda.isError && !agenda.data) {
    calendar = (
      <div className="sx-card">
        <EmptyState title="No pudimos cargar la agenda" art="error" role="alert" action={<Button icon="refresh" onClick={() => void agenda.refetch()}>Probar de nuevo</Button>}>
          {errorMessage(agenda.error)}
        </EmptyState>
      </div>
    );
  } else if (!agenda.data) {
    calendar = <div className="sx-card" aria-busy="true" style={{ padding: 16 }}><Skeleton width="100%" height={420} /></div>;
  } else if (all.length === 0) {
    calendar = (
      <div className="sx-card">
        <EmptyState title="No hay clases esta semana" action={<Button variant="primary" icon="plus" onClick={() => setEditing('new')}>Nueva clase</Button>}>
          Programá una clase y los alumnos con la cuota al día van a poder reservar su lugar desde la app.
        </EmptyState>
      </div>
    );
  } else {
    calendar = (
      <div className={`sx-card ${styles.cal}`}>
        {view === 'semana' ? (
          <WeekCalendar days={days} classes={visible} occupancy={occupancy} names={names} trainerName={trainerName}
            selectedId={selectedId} onSelect={(id) => update({ clase: id })} today={today} now={now} />
        ) : (
          <DayList days={days} day={day} classes={visible} occupancy={occupancy} names={names} trainerName={trainerName}
            selectedId={selectedId} onDay={(date) => update({ dia: date })} onSelect={(id) => update({ clase: id })} />
        )}
      </div>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Clases y horarios</h1><p>{summary}</p></div>
        <div className="sx-actions"><Button variant="primary" icon="plus" onClick={() => setEditing('new')}>Nueva clase</Button></div>
      </div>

      <div className={styles.toolbar}>
        <div className={styles.wk}>
          <Button iconOnly icon="chevronLeft" aria-label="Semana anterior" onClick={() => shiftWeek(-1)} />
          <Button size="sm" onClick={() => update({ semana: null, dia: today, clase: null })}>Hoy</Button>
          <Button iconOnly icon="chevronRight" aria-label="Semana siguiente" onClick={() => shiftWeek(1)} />
        </div>
        <Segmented label="Vista" value={view} onChange={(value) => update({ vista: value === 'semana' ? null : value })}
          options={[{ value: 'semana', label: 'Semana' }, { value: 'dia', label: 'Día' }]} />
        {rooms.length > 0 ? (
          <Segmented label="Sala" value={room} onChange={(value) => update({ sala: value === ALL_ROOMS ? null : value })}
            options={[{ value: ALL_ROOMS, label: 'Todas las salas' }, ...rooms.map((name) => ({ value: name, label: name }))]} />
        ) : null}
        {names.length > 0 ? (
          <div className={`sx-legend ${styles.legend}`}>
            {names.slice(0, 3).map((name) => <span key={name} className={toneClass(name, names)}><i className={styles.swatch} />{name}</span>)}
            {names.length > 3 ? <span className={styles.c3}><i className={styles.swatch} />Otras</span> : null}
          </div>
        ) : null}
      </div>

      <div className={styles.lay}>
        {calendar}
        {selected ? (
          <ClassDetail key={selected.id} item={selected} occupancy={occupancy.get(selected.id)} occupancyError={failed.has(selected.id)}
            names={names} trainerName={trainerName} now={now} onEdit={() => setEditing(selected)} onCancel={() => setCancelling(selected)} />
        ) : (
          <aside className={`sx-card ${styles.det}`} aria-label="Detalle de la clase">
            <EmptyState title="Elegí una clase">Vas a ver el cupo, quiénes reservaron y la lista de espera.</EmptyState>
          </aside>
        )}
      </div>

      {editing ? (
        <ClassFormModal target={editing === 'new' ? null : editing} date={newDate} trainers={trainers.data ?? []} trainerName={trainerName}
          hasBookings={editing !== 'new' && (occupancy.get(editing.id)?.capacity ?? 0) > (occupancy.get(editing.id)?.availableSeats ?? 0)}
          onClose={() => setEditing(null)} onSave={save} />
      ) : null}
      <CancelClassModal target={cancelling} busy={cancel.isPending} onCancel={() => setCancelling(null)} onConfirm={() => void confirmCancel()} />
    </>
  );
}
