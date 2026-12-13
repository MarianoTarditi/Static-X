import { Avatar, Badge, Button, Icon, Skeleton, useToast } from '@/components/ui';
import { formatCount } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useAttendance, useMarkAttendance, type AttendanceItem, type Occupancy, type StaffClass } from '../api';
import { businessClock, businessDateOf, dayMonth, longDay } from '../time';
import { toneClass } from './WeekCalendar';
import styles from './Classes.module.css';
import agenda from './TrainerAgenda.module.css';

const fullName = (person: { firstName: string; lastName: string }) => `${person.firstName} ${person.lastName}`.trim();
const MARK_LABEL = { true: 'Vino', false: 'No vino', null: 'Sin marcar' } as const;

/** One booked student with the round attendance toggle from the trainer app prototype. */
function AttendanceRow({ item, disabled, pending, onToggle }: { item: AttendanceItem; disabled: boolean; pending: boolean; onToggle: () => void }) {
  const name = fullName(item);
  const state = item.present === null ? 'null' : item.present ? 'true' : 'false';
  return (
    <li className={item.present ? agenda.on : item.present === false ? agenda.off : undefined}>
      <Avatar name={name} size="sm" />
      <span className={agenda.who}><strong>{name}</strong><small>{MARK_LABEL[state]}</small></span>
      <button type="button" className={agenda.att} aria-pressed={item.present === true} disabled={disabled} aria-busy={pending || undefined}
        aria-label={`${name}: ${MARK_LABEL[state].toLocaleLowerCase('es-AR')}. ${item.present ? 'Marcar que no vino' : 'Marcar que vino'}`} onClick={onToggle}>
        <Icon name={item.present === false ? 'close' : 'checkBold'} />
      </button>
    </li>
  );
}

/** Selected assigned class for the Trainer: time, room, seats and manual attendance (GET/PUT /api/classes/{id}/attendance). */
export function TrainerClassDetail({ item, occupancy, occupancyError, names, now, onChanged }: {
  item: StaffClass; occupancy: Occupancy | undefined; occupancyError: boolean; names: string[]; now: Date; onChanged: () => void;
}) {
  const toast = useToast();
  const cancelled = item.isCancelled || occupancy?.isCancelled === true;
  const started = Date.parse(item.startsAt) <= now.getTime();
  const attendance = useAttendance(item.id, !cancelled);
  const mark = useMarkAttendance(item.id);
  const day = businessDateOf(item.startsAt);
  const people = attendance.data?.pages.flatMap((page) => page.items) ?? [];
  const present = people.filter((person) => person.present === true).length;

  const toggle = async (person: AttendanceItem) => {
    try {
      await mark.mutateAsync({ studentId: person.studentId, present: person.present !== true });
    } catch (error) {
      if (isAbort(error)) return;
      let description = errorMessage(error);
      if (error instanceof ApiError && error.status === 409) description = 'La clase todavía no empezó. Vas a poder marcar la asistencia desde el horario de inicio.';
      else if (error instanceof ApiError && error.status === 404) {
        description = `${fullName(person)} ya no tiene reserva en esta clase o la clase cambió. Actualizamos la lista.`;
        void attendance.refetch();
        onChanged();
      }
      toast({ tone: 'danger', title: 'No pudimos guardar la asistencia', description });
    }
  };

  const missing = attendance.error instanceof ApiError && attendance.error.status === 404;
  let roster;
  if (cancelled) roster = <p className={styles.note}>Esta clase está cancelada: no se toma asistencia.</p>;
  else if (attendance.isError && people.length === 0) {
    roster = missing
      ? <p className={styles.note} role="alert">Esta clase ya no está asignada a vos o fue cancelada.</p>
      : (
        <p className={styles.note} role="alert">No pudimos cargar la asistencia.{' '}
          <button type="button" className={`sx-link ${agenda.linkButton}`} onClick={() => void attendance.refetch()}>Probar de nuevo</button>
        </p>
      );
  } else if (!attendance.data) roster = <div className={styles.note}><Skeleton width="100%" height={32} /></div>;
  else if (people.length === 0) roster = <p className={styles.note}>Todavía no hay alumnos anotados.</p>;
  else {
    roster = (
      <ul className={agenda.rl} aria-label={`Asistencia de ${item.name}`}>
        {people.map((person) => (
          <AttendanceRow key={person.studentId} item={person} disabled={!started || mark.isPending}
            pending={mark.isPending && mark.variables?.studentId === person.studentId} onToggle={() => void toggle(person)} />
        ))}
      </ul>
    );
  }

  return (
    <aside className={`sx-card ${styles.det}`} aria-label={`Detalle de ${item.name}`}>
      <div className={`${styles.dtop} ${toneClass(item.name, names)}`}>
        <span className={`sx-eyebrow ${styles.eyebrow}`}>{longDay(day)} {dayMonth(day)}, de {businessClock(item.startsAt)} a {businessClock(item.endsAt)}</span>
        <h2>{item.name}</h2>
        <p>{item.room ? <><Icon name="building" />{item.room}</> : 'Sin sala asignada'}</p>
      </div>
      <div className="sx-card-body">
        {cancelled ? <Badge tone="neutral">Cancelada</Badge>
          : occupancyError ? <p className="sx-hint" role="alert" style={{ margin: 0 }}>No pudimos cargar el cupo de esta clase.</p>
            : occupancy ? (
              <div className={styles.capbox}>
                <div><strong>{formatCount(occupancy.activeReservationCount)}/{formatCount(occupancy.capacity)}</strong><span className="sx-meta">lugares ocupados</span></div>
                {occupancy.availableSeats === 0 ? <Badge tone="warning">Llena</Badge> : null}
              </div>
            ) : <Skeleton width={120} height={28} />}
      </div>

      <div className={styles.sec}>
        <h3>Asistencia</h3>
        {!cancelled && attendance.data && people.length > 0 ? (
          <span className="sx-meta">{formatCount(present)} {present === 1 ? 'vino' : 'vinieron'} de {formatCount(people.length)}{attendance.hasNextPage ? '+' : ''} {people.length === 1 ? 'anotado' : 'anotados'}</span>
        ) : null}
      </div>
      {!cancelled && people.length > 0 ? (
        <p className={`${styles.note} ${agenda.tip}`}>
          <Icon name="infoCircle" />
          {started ? 'Tocá el círculo de cada alumno para marcar si vino. Podés corregirlo cuando quieras.'
            : `Vas a poder marcar la asistencia desde las ${businessClock(item.startsAt)}.`}
        </p>
      ) : null}
      {roster}
      {attendance.hasNextPage ? (
        <div className={styles.more}><Button size="sm" variant="ghost" loading={attendance.isFetchingNextPage} onClick={() => void attendance.fetchNextPage()}>Ver más alumnos</Button></div>
      ) : null}
    </aside>
  );
}
