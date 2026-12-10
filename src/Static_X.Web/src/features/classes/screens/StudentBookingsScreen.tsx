import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, Icon, Modal, Skeleton } from '@/components/ui';
import appStyles from '@/features/student-app/screens/StudentApp.module.css';
import { businessToday } from '@/lib/dates';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useMyBookings, useStudentAgenda, useWaitlistOffers, useWaitlistPositions, type Booking } from '../api';
import { describe, ordinal, STUDENT_DAYS, useStudentClassActions, useTicker } from '../components/StudentClassParts';
import { WhatsAppCard } from '../components/WhatsAppCard';
import { businessClock, businessDateOf, countdownLabel, relativeDay } from '../time';
import styles from './StudentClasses.module.css';

const asFacts = (booking: Booking) => ({ ...booking, id: booking.classId });

/** Mis reservas (Student): upcoming bookings with cancellation, own waitlists and offers, and WhatsApp notices. */
export function StudentBookingsScreen() {
  usePageTitle('Mis reservas');
  const now = useTicker(1000);
  const today = businessToday(new Date(now));
  const bookings = useMyBookings();
  const agenda = useStudentAgenda(today, STUDENT_DAYS);
  const actions = useStudentClassActions();
  const [releasing, setReleasing] = useState<Booking | null>(null);

  const booked = useMemo(() => new Set((bookings.data ?? []).map((booking) => booking.classId)), [bookings.data]);
  const candidates = (agenda.data ?? []).filter((item) => Date.parse(item.startsAt) > now && !booked.has(item.id));
  const positions = useWaitlistPositions(candidates.map((item) => item.id));
  const waiting = candidates
    .map((item, index) => ({ item, position: positions[index]?.data }))
    .filter((entry): entry is { item: typeof entry.item; position: number } => typeof entry.position === 'number');
  const offers = useWaitlistOffers(waiting.map((entry) => entry.item.id));
  const positionsLoading = agenda.data !== undefined && positions.some((result) => result.isPending);

  const confirmRelease = async () => {
    if (!releasing) return;
    const target = releasing;
    await actions.release(target.classId, describe(asFacts(target)));
    setReleasing(null);
  };

  let list;
  if (bookings.isError) {
    list = (
      <div className={appStyles.panel} role="alert">
        <p className={appStyles.note}><strong>No pudimos cargar tus reservas.</strong> {errorMessage(bookings.error)}</p>
        <Button size="sm" icon="refresh" style={{ marginTop: 12 }} onClick={() => void bookings.refetch()}>Probar de nuevo</Button>
      </div>
    );
  } else if (!bookings.data) {
    list = <div className={appStyles.skel} aria-busy="true"><Skeleton width="100%" height={72} /><Skeleton width="100%" height={72} /></div>;
  } else if (bookings.data.length === 0) {
    list = <div className={appStyles.panel}><p className={appStyles.note}>No tenés clases reservadas. <Link className="sx-link" to="/app/clases">Elegí una clase</Link> para reservar tu lugar.</p></div>;
  } else {
    list = (
      <ul className={styles.clist}>
        {bookings.data.map((booking) => {
          const day = businessDateOf(booking.startsAt);
          const started = Date.parse(booking.startsAt) <= now;
          return (
            <li key={booking.classId}>
              <span className={styles.dbox}><small>{relativeDay(day, today)}</small><strong>{businessClock(booking.startsAt)}</strong></span>
              <span className={styles.cl}>
                <strong>{booking.name}</strong>
                {booking.room ? <small>{booking.room}</small> : null}
                <small>{started ? 'La clase ya empezó' : `Podés cancelar hasta que empiece, a las ${businessClock(booking.startsAt)}`}</small>
              </span>
              {!started ? (
                <Button size="sm" variant="ghost" disabled={actions.busy} onClick={() => setReleasing(booking)}
                  aria-label={`Cancelar la reserva de ${booking.name} de las ${businessClock(booking.startsAt)}`}>Cancelar</Button>
              ) : null}
            </li>
          );
        })}
      </ul>
    );
  }

  let waitlist;
  if (agenda.isError && agenda.error instanceof ApiError && agenda.error.status === 403) {
    waitlist = <p className={appStyles.note}>Con la cuota vencida no podemos mostrarte tus listas de espera. Cuando registren tu pago, las vas a ver acá.</p>;
  } else if (agenda.isError) {
    waitlist = <p className={appStyles.note} role="alert">No pudimos cargar tus listas de espera. {errorMessage(agenda.error)}</p>;
  } else if (!agenda.data || positionsLoading) {
    waitlist = <Skeleton width="100%" height={72} />;
  } else if (waiting.length === 0) {
    waitlist = <p className={appStyles.note}>No estás en ninguna lista de espera de los próximos días.</p>;
  } else {
    waitlist = (
      <ul className={styles.clist}>
        {waiting.map(({ item, position }, index) => {
          const offer = offers[index]?.data;
          const remaining = offer ? Date.parse(offer.expiresAt) - now : 0;
          const detail = describe(item);
          return (
            <li key={item.id}>
              <span className={styles.dbox}><small>{relativeDay(businessDateOf(item.startsAt), today)}</small><strong>{businessClock(item.startsAt)}</strong></span>
              <span className={styles.cl}>
                <strong>{item.name}</strong>
                {item.room ? <small>{item.room}</small> : null}
                <small className={offer && remaining > 0 ? styles.wfull : undefined}>
                  {offer && remaining > 0 ? <>Tenés un lugar ofrecido, quedan <span className={styles.clock}>{countdownLabel(remaining)}</span></> : `Estás ${ordinal(position)} en la lista`}
                </small>
              </span>
              {offer && remaining > 0 ? (
                <Link className="sx-btn sx-btn--primary sx-btn--sm" to={`/app/clases?clase=${item.id}`} aria-label={`Ver la oferta de ${item.name}`}>Ver oferta</Link>
              ) : (
                <Button size="sm" variant="ghost" disabled={actions.busy} onClick={() => void actions.leave(item.id, detail)}
                  aria-label={`Salir de la lista de espera de ${item.name}`}>Salir</Button>
              )}
            </li>
          );
        })}
      </ul>
    );
  }

  return (
    <div className={appStyles.scr}>
      <div className={appStyles.hd}>
        <div><span className="sx-meta">Clases</span><h1>Mis reservas</h1></div>
        <Link className="sx-link" to="/app/clases"><Icon name="calendar" /> Ver clases</Link>
      </div>
      {list}
      <div className={appStyles.sec}><h2>En lista de espera</h2></div>
      {waitlist}
      <WhatsAppCard />
      <Modal open={releasing !== null} onClose={() => setReleasing(null)} busy={actions.busy}
        title={releasing ? `¿Cancelar tu reserva de ${releasing.name}?` : ''}
        footer={<>
          <Button variant="secondary" onClick={() => setReleasing(null)} disabled={actions.busy}>Volver</Button>
          <Button variant="danger" onClick={() => void confirmRelease()} loading={actions.busy}>Cancelar reserva</Button>
        </>}>
        <p className={appStyles.note}>{releasing ? `${describe(asFacts(releasing))}. ` : ''}Tu lugar queda libre y puede pasar a la lista de espera. Si querés volver, tenés que reservar de nuevo.</p>
      </Modal>
    </div>
  );
}
