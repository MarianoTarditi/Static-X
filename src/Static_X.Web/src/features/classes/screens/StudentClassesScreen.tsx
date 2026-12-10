import { useMemo } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Button, EmptyState, Icon, Skeleton } from '@/components/ui';
import appStyles from '@/features/student-app/screens/StudentApp.module.css';
import { addDays, businessToday, monthTitle } from '@/lib/dates';
import { formatCount } from '@/lib/format';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useMyBookings, useStudentAgenda, useWaitlistOffers, useWaitlistPositions, type Offer } from '../api';
import {
  describe, OfferCard, ordinal, STUDENT_DAYS, studentTone, useStudentClassActions, useTicker, type ClassFacts,
} from '../components/StudentClassParts';
import { businessClock, businessDateOf, dayMonth, dayNumber, longDay, shortDay } from '../time';
import styles from './StudentClasses.module.css';

const DATE = /^\d{4}-\d{2}-\d{2}$/;

function CoverageRequired() {
  return (
    <div className="sx-card">
      <EmptyState title="Reservá con la cuota al día"
        action={<Link className="sx-btn sx-btn--primary" to="/app/clases/reservas"><Icon name="calendar" />Ver mis reservas</Link>}>
        Para ver las clases y reservar un lugar necesitás la cuota al día. Tus reservas siguen vigentes y las podés cancelar.
      </EmptyState>
    </div>
  );
}

/** One class: booking state, waitlist position or live offer, and the single action that applies. */
function ClassDetailView({ item, names, booked, position, offer, now, onBack }: {
  item: ClassFacts; names: string[]; booked: boolean; position: number | null | undefined; offer: Offer | null | undefined; now: number; onBack: () => void;
}) {
  const actions = useStudentClassActions();
  const day = businessDateOf(item.startsAt);
  const started = Date.parse(item.startsAt) <= now;
  const detail = describe(item);
  const hasSeats = (item.availableSeats ?? 0) > 0;

  let state;
  if (started) {
    state = <div className={appStyles.panel}><p className={appStyles.note}>Esta clase ya empezó. No se pueden hacer cambios.</p></div>;
  } else if (booked) {
    state = (
      <>
        <div className={styles.wcard}><span className={styles.okb}><Icon name="check" />Reservada</span><div><strong>Tenés tu lugar</strong><small>Podés cancelar hasta que empiece, a las {businessClock(item.startsAt)}.</small></div></div>
        <Button className={styles.full} loading={actions.busy} onClick={() => void actions.release(item.id, detail)}>Cancelar reserva</Button>
      </>
    );
  } else if (offer) {
    state = (
      <OfferCard classId={item.id} offer={offer} detail={detail} busy={actions.busy}
        onConfirm={() => void actions.confirm(item.id, offer.offerId, detail)} onDecline={() => void actions.decline(item.id, offer.offerId, detail)} />
    );
  } else if (position) {
    state = (
      <>
        <div className={styles.wcard}>
          <span className={styles.bigpos}>{ordinal(position)}</span>
          <div><strong>Estás en la lista de espera</strong><small>{position === 1 ? 'Sos el primero de la lista.' : position === 2 ? 'Hay 1 persona antes que vos.' : `Hay ${formatCount(position - 1)} personas antes que vos.`}</small></div>
        </div>
        <p className="sx-callout"><Icon name="info" /><span>Si te ofrecen un lugar, lo vas a ver acá con el tiempo que tenés para confirmarlo. La posición no asegura un lugar.</span></p>
        <Button className={styles.full} loading={actions.busy} onClick={() => void actions.leave(item.id, detail)}>Salir de la lista de espera</Button>
      </>
    );
  } else if (position === undefined && !hasSeats) {
    state = <Skeleton width="100%" height={72} />;
  } else if (hasSeats) {
    state = <Button variant="primary" className={styles.full} loading={actions.busy} onClick={() => void actions.reserve(item.id, detail)}>Reservar</Button>;
  } else if (item.capacity !== undefined) {
    state = (
      <>
        <p className="sx-callout"><Icon name="info" /><span>La clase está llena. Si te anotás y se libera un lugar, te lo pueden ofrecer para que lo confirmes.</span></p>
        <Button className={styles.full} loading={actions.busy} onClick={() => void actions.join(item.id, detail)}>Anotarme en la lista de espera</Button>
      </>
    );
  }

  return (
    <div className={appStyles.scr}>
      <button type="button" className={styles.back} onClick={onBack}><Icon name="chevronLeft" />Clases</button>
      <div className={`${styles.ctop} ${studentTone(item.name, names)}`}>
        <span className={`sx-meta ${styles.ctopMeta}`}>{longDay(day)} {dayMonth(day)}, {businessClock(item.startsAt)} a {businessClock(item.endsAt)}</span>
        <h1>{item.name}</h1>
        {item.room ? <p>{item.room}</p> : null}
      </div>
      {state}
      {item.capacity !== undefined && item.availableSeats !== undefined ? (
        <dl className={`sx-summary ${styles.info}`}>
          <dt>Cupo</dt><dd>{formatCount(item.capacity - item.availableSeats)}/{formatCount(item.capacity)}</dd>
          <dt>Lugares libres</dt><dd>{formatCount(item.availableSeats)}</dd>
        </dl>
      ) : null}
    </div>
  );
}

/** Clases (Student): next seven days, reserve or join the waitlist, and the class detail with offers. */
export function StudentClassesScreen() {
  usePageTitle('Clases');
  const now = useTicker(30_000);
  const today = businessToday(new Date(now));
  const [params, setParams] = useSearchParams();
  const days = Array.from({ length: STUDENT_DAYS }, (_, index) => addDays(today, index));
  const dayParam = params.get('dia');
  const day = dayParam && DATE.test(dayParam) && days.includes(dayParam) ? dayParam : today;
  const selectedId = params.get('clase');

  const agenda = useStudentAgenda(today, STUDENT_DAYS);
  const bookings = useMyBookings();
  const actions = useStudentClassActions();
  const booked = useMemo(() => new Set((bookings.data ?? []).map((booking) => booking.classId)), [bookings.data]);
  const all = useMemo(() => agenda.data ?? [], [agenda.data]);
  const names = useMemo(() => [...new Set(all.map((item) => item.name))], [all]);
  const upcoming = all.filter((item) => Date.parse(item.startsAt) > now);
  const ofDay = upcoming.filter((item) => businessDateOf(item.startsAt) === day);
  const selected: ClassFacts | undefined = all.find((item) => item.id === selectedId) ??
    (bookings.data ?? []).map((booking) => ({ ...booking, id: booking.classId })).find((item) => item.id === selectedId);

  const tracked = selected ? (booked.has(selected.id) ? [] : [selected.id]) : ofDay.filter((item) => !booked.has(item.id)).map((item) => item.id);
  const positions = useWaitlistPositions(tracked);
  const positionOf = new Map(tracked.map((id, index) => [id, positions[index]?.data]));
  const offered = tracked.filter((id) => typeof positionOf.get(id) === 'number');
  const offers = useWaitlistOffers(offered);
  const offerOf = new Map(offered.map((id, index) => [id, offers[index]?.data]));

  const update = (changes: Record<string, string | null>) => setParams((current) => {
    const next = new URLSearchParams(current);
    Object.entries(changes).forEach(([key, value]) => { if (value === null) next.delete(key); else next.set(key, value); });
    return next;
  });

  if (selectedId && selected) {
    return (
      <ClassDetailView item={selected} names={names} booked={booked.has(selected.id)} position={positionOf.get(selected.id)}
        offer={offerOf.get(selected.id)} now={now} onBack={() => update({ clase: null })} />
    );
  }

  const bookingCount = bookings.data?.length;
  let body;
  if (agenda.isError && agenda.error instanceof ApiError && agenda.error.status === 403) {
    body = <CoverageRequired />;
  } else if (agenda.isError) {
    body = (
      <div className={appStyles.panel} role="alert">
        <p className={appStyles.note}><strong>No pudimos cargar las clases.</strong> {errorMessage(agenda.error)}</p>
        <Button size="sm" icon="refresh" style={{ marginTop: 12 }} onClick={() => void agenda.refetch()}>Probar de nuevo</Button>
      </div>
    );
  } else if (!agenda.data) {
    body = <div className={appStyles.skel} aria-busy="true"><Skeleton width="100%" height={72} /><Skeleton width="100%" height={72} /><Skeleton width="100%" height={72} /></div>;
  } else if (ofDay.length === 0) {
    body = <div className={appStyles.panel}><p className={appStyles.note}>{day === today ? 'No quedan clases para hoy.' : 'No hay clases programadas para este día.'} Probá con otro día.</p></div>;
  } else {
    body = (
      <ul className={styles.clist}>
        {ofDay.map((item) => {
          const isBooked = booked.has(item.id);
          const position = positionOf.get(item.id);
          const offer = offerOf.get(item.id);
          const full = item.availableSeats === 0;
          const fill = item.capacity > 0 ? Math.min(1, (item.capacity - item.availableSeats) / item.capacity) : 0;
          const detail = describe(item);
          let status: string;
          if (isBooked) status = 'Tenés lugar';
          else if (offer) status = 'Tenés un lugar ofrecido';
          else if (position) status = `Estás ${ordinal(position)} en la lista de espera`;
          else if (full) status = 'Lleno';
          else status = item.availableSeats === 1 ? '1 lugar libre' : `${formatCount(item.availableSeats)} lugares libres`;
          const warn = !isBooked && (full || Boolean(offer) || Boolean(position));
          let action;
          if (isBooked) action = <span className={styles.okb}><Icon name="check" />Reservada</span>;
          else if (offer) action = <Button size="sm" variant="primary" onClick={() => update({ clase: item.id })}>Ver oferta</Button>;
          else if (position) action = <Button size="sm" onClick={() => update({ clase: item.id })} aria-label={`Ver tu lugar en la lista de espera de ${item.name}`}>En espera</Button>;
          else if (!full) action = <Button size="sm" variant="primary" disabled={actions.busy} onClick={() => void actions.reserve(item.id, detail)} aria-label={`Reservar ${item.name} de las ${businessClock(item.startsAt)}`}>Reservar</Button>;
          else if (position === null) action = <Button size="sm" disabled={actions.busy} onClick={() => void actions.join(item.id, detail)} aria-label={`Anotarme en la lista de espera de ${item.name} de las ${businessClock(item.startsAt)}`}>Lista de espera</Button>;
          return (
            <li key={item.id} className={studentTone(item.name, names)}>
              <button type="button" className={styles.open} onClick={() => update({ clase: item.id })} aria-label={`Ver ${item.name} de las ${businessClock(item.startsAt)}`}>
                <span className={styles.tm}>{businessClock(item.startsAt)}</span>
                <span className={styles.cl}>
                  <strong>{item.name}</strong>
                  {item.room ? <small>{item.room}</small> : null}
                  <span className={styles.cb} aria-hidden="true"><i style={{ width: `${Math.round(fill * 100)}%` }} /></span>
                  <small className={warn ? styles.wfull : undefined}>{status}</small>
                </span>
              </button>
              <span className={styles.act}>{action}</span>
            </li>
          );
        })}
      </ul>
    );
  }

  return (
    <div className={appStyles.scr}>
      <div className={appStyles.hd}>
        <div><span className="sx-meta">{monthTitle(day)}</span><h1>Clases</h1></div>
        <Link className={`sx-chip ${styles.chipLink}`} to="/app/clases/reservas">
          {bookingCount === undefined ? 'Mis reservas' : bookingCount === 1 ? '1 reserva' : `${formatCount(bookingCount)} reservas`}
        </Link>
      </div>
      {agenda.isError && agenda.error instanceof ApiError && agenda.error.status === 403 ? null : (
        <div className={styles.days} role="group" aria-label="Día">
          {days.map((date) => (
            <button key={date} type="button" className={date === day ? styles.on : undefined} aria-pressed={date === day}
              aria-label={`${longDay(date)} ${dayMonth(date)}`} onClick={() => update({ dia: date === today ? null : date })}>
              <small>{shortDay(date)}</small><strong>{dayNumber(date)}</strong>
            </button>
          ))}
        </div>
      )}
      {body}
    </div>
  );
}
