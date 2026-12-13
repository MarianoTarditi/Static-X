import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Button, Icon, useToast } from '@/components/ui';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useStudentClassMutations, type Offer } from '../api';
import { formatCount } from '@/lib/format';
import { businessClock, businessDateOf, countdownLabel, relativeDay, seriesIndex } from '../time';
import styles from '../screens/StudentClasses.module.css';

/** The student agenda covers today and the next six business days. */
export const STUDENT_DAYS = 7;

const TONES = [styles.c0, styles.c1, styles.c2, styles.c3];
export const studentTone = (name: string, names: string[]) => TONES[seriesIndex(name, names)]!;

/** Minimal class facts shared by agenda items and own bookings. */
export interface ClassFacts { id: string; name: string; startsAt: string; endsAt: string; room: string | null; capacity?: number; availableSeats?: number }

/** "Funcional, hoy 18:00, Sala 1" for toasts and labels. */
export const describe = (item: ClassFacts) =>
  [item.name, `${relativeDay(businessDateOf(item.startsAt)).toLocaleLowerCase('es-AR')} ${businessClock(item.startsAt)}`, item.room].filter(Boolean).join(', ');

/** Waitlist position as a Spanish ordinal: "2.º". */
export const ordinal = (position: number) => `${formatCount(position)}.º`;

/** Current time, re-rendered every `intervalMs` while mounted. */
export function useTicker(intervalMs: number) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), intervalMs);
    return () => window.clearInterval(timer);
  }, [intervalMs]);
  return now;
}

const COVERAGE = 'Para reservar o anotarte necesitás la cuota al día. Pagá en recepción y probá de nuevo.';

function message(error: unknown, conflict: string, notFound?: string): string {
  if (error instanceof ApiError) {
    if (error.code === 'weekly-booking-limit') return 'Alcanzaste el límite de reservas de tu plan para la semana de esta clase.';
    if (error.status === 409) return conflict;
    if (error.status === 403) return COVERAGE;
    if (error.status === 404 && notFound) return notFound;
  }
  return errorMessage(error);
}

/** Own booking, waitlist and offer actions with fixed Spanish outcomes; each returns whether it succeeded. */
export function useStudentClassActions() {
  const toast = useToast();
  const mutations = useStudentClassMutations();
  const run = async (action: () => Promise<void>, success: { title: string; description?: string }, failure: string, describe: (error: unknown) => string) => {
    try {
      await action();
      toast({ tone: 'success', ...success });
      return true;
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: failure, description: describe(error) });
      return false;
    }
  };
  return {
    busy: mutations.reserve.isPending || mutations.release.isPending || mutations.join.isPending || mutations.leave.isPending ||
      mutations.confirm.isPending || mutations.decline.isPending,
    reserve: (id: string, detail: string) => run(() => mutations.reserve.mutateAsync(id), { title: '¡Reserva confirmada!', description: detail },
      'No pudimos reservar tu lugar', (error) => message(error,
        'La clase se llenó, la lista de espera tiene prioridad para los lugares libres o ya empezó. Si está llena, anotate en la lista de espera.',
        'La clase ya no está disponible.')),
    release: (id: string, detail: string) => run(() => mutations.release.mutateAsync(id), { title: 'Reserva cancelada', description: `Liberaste tu lugar en ${detail}.` },
      'No pudimos cancelar tu reserva', (error) => message(error, 'La clase ya empezó: la reserva no se puede cancelar.', 'Ya no tenés una reserva vigente en esta clase.')),
    join: (id: string, detail: string) => run(() => mutations.join.mutateAsync(id), { title: 'Te anotaste en la lista de espera', description: detail },
      'No pudimos anotarte en la lista de espera', (error) => message(error,
        'Puede que haya lugares para reservar directamente, que ya tengas una reserva o que la clase ya haya empezado.', 'La clase ya no está disponible.')),
    leave: (id: string, detail: string) => run(() => mutations.leave.mutateAsync(id), { title: 'Saliste de la lista de espera', description: detail },
      'No pudimos sacarte de la lista de espera', (error) => message(error, 'La clase ya empezó.', 'Ya no estás en la lista de espera de esta clase.')),
    confirm: (classId: string, offerId: string, detail: string) => run(() => mutations.confirm.mutateAsync({ classId, offerId }),
      { title: '¡Reserva confirmada!', description: detail }, 'No pudimos confirmar el lugar',
      (error) => message(error, 'La oferta ya no está disponible: venció, ya la respondiste o la clase cambió.', 'No encontramos la oferta.')),
    decline: (classId: string, offerId: string, detail: string) => run(() => mutations.decline.mutateAsync({ classId, offerId }),
      { title: 'Rechazaste el lugar', description: `Saliste de la lista de espera de ${detail}.` }, 'No pudimos rechazar el lugar',
      (error) => message(error, 'La oferta ya no está disponible.', 'No encontramos la oferta.')),
  };
}

/** Live waitlist offer with its exclusive deadline countdown; confirming books the exact offered seat. */
export function OfferCard({ classId, offer, detail, busy, onConfirm, onDecline }: {
  classId: string; offer: Offer; detail: string; busy: boolean; onConfirm: () => void; onDecline: () => void;
}) {
  const now = useTicker(1000);
  const queryClient = useQueryClient();
  const remaining = Date.parse(offer.expiresAt) - now;
  const expired = remaining <= 0;
  useEffect(() => {
    if (expired) void queryClient.invalidateQueries({ queryKey: ['classes', 'student'] });
  }, [expired, queryClient, classId]);

  return (
    <section className={styles.offer} aria-label="Lugar ofrecido">
      <div className={styles.offerHead}>
        <Icon name={expired ? 'clock' : 'success'} />
        <span>
          <strong>{expired ? 'La oferta venció' : '¡Se liberó un lugar para vos!'}</strong>
          <small>
            {expired ? 'Ya no se puede confirmar este lugar.'
              : <>Confirmalo antes de las {businessClock(offer.expiresAt)}. Te quedan <span className={styles.clock} role="timer" aria-live="off">{countdownLabel(remaining)}</span>.</>}
          </small>
        </span>
      </div>
      {!expired ? (
        <div className={styles.offerActions}>
          <Button variant="primary" icon="check" loading={busy} onClick={onConfirm} aria-label={`Confirmar el lugar en ${detail}`}>Confirmar lugar</Button>
          <Button disabled={busy} onClick={onDecline} aria-label={`Rechazar el lugar en ${detail}`}>Rechazar</Button>
        </div>
      ) : null}
    </section>
  );
}
