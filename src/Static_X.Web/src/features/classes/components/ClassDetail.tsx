import { Badge, Button, Icon, Person, Skeleton, useToast } from '@/components/ui';
import { formatCount } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useAdminWaitlist, useClassMutations, useEnrollees, type Occupancy, type StaffClass, type WaitlistEntry } from '../api';
import { businessClock, businessDateOf, dayMonth, longDay } from '../time';
import { toneClass } from './WeekCalendar';
import styles from './Classes.module.css';

const fullName = (person: { firstName: string; lastName: string }) => `${person.firstName} ${person.lastName}`.trim();
const held = (seats: number) => (seats === 1 ? '1 lugar reservado' : `${formatCount(seats)} lugares reservados`);

function Retry({ text, onRetry }: { text: string; onRetry: () => void }) {
  return (
    <p className={styles.note} role="alert">{text}{' '}
      <button type="button" className="sx-link" style={{ border: 0, background: 'none', padding: 0, font: 'inherit', cursor: 'pointer' }} onClick={onRetry}>Probar de nuevo</button>
    </p>
  );
}

/** Selected class: capacity, enrollee names and the FIFO waitlist with manual assignment ("Dar lugar"). GymAdmin only. */
export function ClassDetail({ item, occupancy, occupancyError, names, trainerName, now, onEdit, onCancel }: {
  item: StaffClass; occupancy: Occupancy | undefined; occupancyError: boolean; names: string[]; trainerName: (accountId: string) => string;
  now: Date; onEdit: () => void; onCancel: () => void;
}) {
  const toast = useToast();
  const enrollees = useEnrollees(item.id);
  const waitlist = useAdminWaitlist(item.id);
  const { assign } = useClassMutations();
  const day = businessDateOf(item.startsAt);
  const cancelled = item.isCancelled || occupancy?.isCancelled === true;
  const started = Date.parse(item.startsAt) <= now.getTime();

  const people = enrollees.data?.pages.flatMap((page) => page.items) ?? [];
  const queue = waitlist.data?.pages.flatMap((page) => page.items) ?? [];
  const pages = waitlist.data?.pages ?? [];
  const nextEligible = pages.length ? pages[pages.length - 1]!.nextEligibleEntryId : null;
  const nextInView = nextEligible ? queue.find((entry) => entry.entryId === nextEligible) : undefined;
  const canAssign = !cancelled && !started && nextEligible !== null && (occupancy?.availableSeats ?? 0) > 0;

  const giveSeat = async (entryId: string, entry?: WaitlistEntry) => {
    try {
      await assign.mutateAsync({ classId: item.id, entryId });
      toast({ tone: 'success', title: 'Lugar asignado', description: entry ? `${fullName(entry)} ya tiene su reserva en ${item.name}.` : `El primer alumno elegible ya tiene su reserva en ${item.name}.` });
    } catch (error) {
      if (isAbort(error)) return;
      toast({ tone: 'danger', title: 'No pudimos dar el lugar',
        description: error instanceof ApiError && error.status === 409
          ? 'La lista de espera cambió, la clase se llenó o ya no admite cambios. Actualizamos la información.'
          : errorMessage(error) });
    }
  };

  let badge;
  if (cancelled) badge = <Badge tone="neutral">Cancelada</Badge>;
  else if (!occupancy) badge = null;
  else if (occupancy.availableSeats === 0) badge = <Badge tone="warning">{queue.length > 0 ? `Lleno, ${formatCount(queue.length)}${waitlist.hasNextPage ? ' o más' : ''} en espera` : 'Lleno'}</Badge>;
  else badge = <Badge tone="success">{occupancy.availableSeats === 1 ? '1 lugar libre' : `${formatCount(occupancy.availableSeats)} lugares libres`}</Badge>;

  const taken = occupancy ? occupancy.capacity - occupancy.availableSeats : 0;
  return (
    <aside className={`sx-card ${styles.det}`} aria-label={`Detalle de ${item.name}`}>
      <div className={`${styles.dtop} ${toneClass(item.name, names)}`}>
        <span className={`sx-eyebrow ${styles.eyebrow}`}>{longDay(day)} {dayMonth(day)}, de {businessClock(item.startsAt)} a {businessClock(item.endsAt)}</span>
        <h2>{item.name}</h2>
        <p>
          {item.room ? <><Icon name="building" />{item.room}, </> : null}
          <Icon name="userCheck" />{trainerName(item.trainerAccountId)}
        </p>
      </div>
      <div className="sx-card-body">
        {occupancyError ? <p className="sx-hint" role="alert" style={{ margin: 0 }}>No pudimos cargar el cupo de esta clase.</p> : (
          <>
            <div className={styles.capbox}>
              <div>
                {occupancy ? <><strong>{formatCount(occupancy.activeReservationCount)}/{formatCount(occupancy.capacity)}</strong><span className="sx-meta">lugares ocupados</span></>
                  : <Skeleton width={120} height={28} />}
              </div>
              {badge}
            </div>
            <div className={`sx-meter ${styles.meter}`} aria-hidden="true"><span style={{ width: `${occupancy && occupancy.capacity ? Math.round((taken / occupancy.capacity) * 100) : 0}%` }} /></div>
            {occupancy && !cancelled && occupancy.capacity - occupancy.activeReservationCount > occupancy.availableSeats
              ? <p className="sx-hint">{held(occupancy.capacity - occupancy.activeReservationCount - occupancy.availableSeats)} para ofertas de la lista de espera que todavía no vencieron.</p>
              : null}
            {cancelled ? <p className="sx-hint">Esta clase está cancelada: sus reservas se liberaron y la lista de espera se cerró.</p>
              : started ? <p className="sx-hint">La clase ya empezó: no se pueden asignar lugares desde la lista de espera.</p>
                : <p className="sx-hint">Dar lugar reserva el cupo para el primer alumno elegible de la lista, con la cuota al día.</p>}
          </>
        )}
      </div>

      <div className={styles.sec}><h3>Inscriptos</h3>{enrollees.data ? <span className="sx-meta">{formatCount(people.length)}{enrollees.hasNextPage ? '+' : ''}</span> : null}</div>
      {enrollees.isError ? <Retry text="No pudimos cargar los inscriptos." onRetry={() => void enrollees.refetch()} />
        : !enrollees.data ? <div className={styles.note}><Skeleton width="100%" height={32} /></div>
          : people.length === 0 ? <p className={styles.note}>{cancelled ? 'Sin reservas vigentes.' : 'Todavía no hay reservas.'}</p>
            : (
              <ul className={`sx-rows ${styles.lst}`}>
                {people.map((person, index) => <li key={`${index}-${fullName(person)}`}><Person name={fullName(person)} /></li>)}
              </ul>
            )}
      {enrollees.hasNextPage ? (
        <div className={styles.more}><Button size="sm" variant="ghost" loading={enrollees.isFetchingNextPage} onClick={() => void enrollees.fetchNextPage()}>Ver más inscriptos</Button></div>
      ) : null}

      <div className={styles.sec}>
        <h3>Lista de espera</h3>
        {waitlist.data ? <span className="sx-meta">{formatCount(queue.length)}{waitlist.hasNextPage ? '+' : ''}</span> : null}
      </div>
      {waitlist.isError ? <Retry text="No pudimos cargar la lista de espera." onRetry={() => void waitlist.refetch()} />
        : !waitlist.data ? <div className={styles.note}><Skeleton width="100%" height={32} /></div>
          : queue.length === 0 ? <p className={styles.note}>Nadie está esperando un lugar.</p>
            : (
              <ul className={`sx-rows ${styles.lst}`}>
                {queue.map((entry, index) => (
                  <li key={entry.entryId}>
                    <span className={styles.pos}>{index + 1}</span>
                    <span className={styles.grow}><Person name={fullName(entry)} detail={entry.entryId === nextEligible ? 'Primer alumno elegible' : undefined} /></span>
                    {entry.entryId === nextEligible && canAssign ? (
                      <Button size="sm" loading={assign.isPending} onClick={() => void giveSeat(entry.entryId, entry)} aria-label={`Dar lugar a ${fullName(entry)}`}>Dar lugar</Button>
                    ) : null}
                  </li>
                ))}
              </ul>
            )}
      {waitlist.hasNextPage ? (
        <div className={styles.more}><Button size="sm" variant="ghost" loading={waitlist.isFetchingNextPage} onClick={() => void waitlist.fetchNextPage()}>Ver más de la lista</Button></div>
      ) : null}
      {canAssign && nextEligible && !nextInView ? (
        <div className={styles.more}><Button size="sm" loading={assign.isPending} onClick={() => void giveSeat(nextEligible)}>Dar lugar al primer alumno elegible</Button></div>
      ) : null}

      {!cancelled ? (
        <div className={`sx-card-foot ${styles.ft}`}>
          <Button size="sm" icon="edit" onClick={onEdit}>Editar clase</Button>
          <Button size="sm" variant="ghost" icon="ban" onClick={onCancel}>Cancelar clase</Button>
        </div>
      ) : null}
    </aside>
  );
}
