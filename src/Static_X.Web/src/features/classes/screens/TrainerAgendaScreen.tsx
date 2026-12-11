import { useMemo } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { Button, EmptyState, Segmented, Skeleton } from '@/components/ui';
import { addDays, businessToday } from '@/lib/dates';
import { formatCount } from '@/lib/format';
import { errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useOccupancies, useTrainerAgenda, type Occupancy } from '../api';
import { DayList } from '../components/DayList';
import { TrainerClassDetail } from '../components/TrainerClassDetail';
import { toneClass, WeekCalendar } from '../components/WeekCalendar';
import { businessDateOf, dayMonthPadded, mondayOf } from '../time';
import { useMinuteClock } from '../useMinuteClock';
import styles from '../components/Classes.module.css';

type View = 'semana' | 'dia';
const DATE = /^\d{4}-\d{2}-\d{2}$/;
/** The agenda shows only the signed-in trainer's classes, so the trainer name adds nothing to a block. */
const noTrainerName = () => '';

/** Mi agenda (Trainer): assigned classes in seven-day windows (GET /api/trainer/me/classes) and manual attendance. */
export function TrainerAgendaScreen() {
  usePageTitle('Mi agenda');
  const navigate = useNavigate();
  const now = useMinuteClock();
  const today = businessToday(now);
  const [params, setParams] = useSearchParams();
  const weekParam = params.get('semana');
  const monday = weekParam && DATE.test(weekParam) ? mondayOf(weekParam) : mondayOf(today);
  const view: View = params.get('vista') === 'dia' ? 'dia' : 'semana';
  const selectedId = params.get('clase');
  const agenda = useTrainerAgenda(monday, 7);

  const update = (changes: Record<string, string | null>) => setParams((current) => {
    const next = new URLSearchParams(current);
    Object.entries(changes).forEach(([key, value]) => { if (value === null) next.delete(key); else next.set(key, value); });
    return next;
  }, { replace: true });

  const all = useMemo(() => agenda.data ?? [], [agenda.data]);
  const names = useMemo(() => [...new Set(all.map((item) => item.name))], [all]);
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
  const selected = all.find((item) => item.id === selectedId) ?? null;

  let summary = 'Cargando tu agenda…';
  if (agenda.data) {
    const range = `Semana del ${dayMonthPadded(monday)} al ${dayMonthPadded(days[days.length - 1]!)}`;
    summary = `${range}, ${formatCount(active.length)} ${active.length === 1 ? 'clase asignada' : 'clases asignadas'}`;
  }

  const shiftWeek = (weeks: number) => update({ semana: addDays(monday, weeks * 7), dia: null, clase: null });

  let calendar;
  if (agenda.isError && !agenda.data) {
    calendar = (
      <div className="sx-card">
        <EmptyState title="No pudimos cargar tu agenda" art="error" role="alert" action={<Button icon="refresh" onClick={() => void agenda.refetch()}>Probar de nuevo</Button>}>
          {errorMessage(agenda.error)}
        </EmptyState>
      </div>
    );
  } else if (!agenda.data) {
    calendar = <div className="sx-card" aria-busy="true" style={{ padding: 16 }}><Skeleton width="100%" height={420} /></div>;
  } else if (all.length === 0) {
    calendar = (
      <div className="sx-card">
        <EmptyState title="No tenés clases asignadas esta semana">
          Cuando la administración te asigne una clase, la vas a ver acá con su horario y sala.
        </EmptyState>
      </div>
    );
  } else {
    calendar = (
      <div className={`sx-card ${styles.cal}`}>
        {view === 'semana' ? (
          <WeekCalendar days={days} classes={all} occupancy={occupancy} names={names} trainerName={noTrainerName}
            selectedId={selectedId} onSelect={(id) => update({ clase: id })} today={today} now={now} />
        ) : (
          <DayList days={days} day={day} classes={all} occupancy={occupancy} names={names} trainerName={noTrainerName}
            selectedId={selectedId} onDay={(date) => update({ dia: date })} onSelect={(id) => update({ clase: id })} />
        )}
      </div>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Mi agenda</h1><p>{summary}</p></div>
        <div className="sx-actions"><Button icon="users" onClick={() => navigate('/students')}>Mis alumnos</Button></div>
      </div>

      <div className={styles.toolbar}>
        <div className={styles.wk}>
          <Button iconOnly icon="chevronLeft" aria-label="Semana anterior" onClick={() => shiftWeek(-1)} />
          <Button size="sm" onClick={() => update({ semana: null, dia: today, clase: null })}>Hoy</Button>
          <Button iconOnly icon="chevronRight" aria-label="Semana siguiente" onClick={() => shiftWeek(1)} />
        </div>
        <Segmented label="Vista" value={view} onChange={(value) => update({ vista: value === 'semana' ? null : value })}
          options={[{ value: 'semana', label: 'Semana' }, { value: 'dia', label: 'Día' }]} />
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
          <TrainerClassDetail key={selected.id} item={selected} occupancy={occupancy.get(selected.id)} occupancyError={failed.has(selected.id)}
            names={names} now={now} onChanged={() => void agenda.refetch()} />
        ) : (
          <aside className={`sx-card ${styles.det}`} aria-label="Detalle de la clase">
            <EmptyState title="Elegí una clase">Vas a ver el cupo y la lista de alumnos anotados para tomar asistencia.</EmptyState>
          </aside>
        )}
      </div>
    </>
  );
}
