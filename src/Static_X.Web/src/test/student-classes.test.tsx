import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { businessInstant, dayMonth, longDay } from '@/features/classes/time';
import { addDays, businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const STUDENT = { ...ADMIN, id: 'person-3', email: 'martu@example.com', role: 3 };
const TOMORROW = addDays(businessToday(), 1);
const at = (clock: string) => new Date(businessInstant(TOMORROW, clock)).toISOString();
const IDS = {
  funcional: '0d6f1c2a-3b4c-4d5e-8f60-718293a4b5c6',
  cross: '1e7a2b3c-4d5e-4f60-9a71-8293a4b5c6d7',
  spinning: '2f8b3c4d-5e6f-4a71-8b82-93a4b5c6d7e8',
  yoga: '3a9c4d5e-6f70-4b82-9c93-a4b5c6d7e8f9',
};
const OFFER_ID = '4b0d5e6f-7081-4c93-8da4-b5c6d7e8f9a0';
const ITEM = (id: string, name: string, start: string, end: string, availableSeats: number) =>
  ({ id, name, startsAt: at(start), endsAt: at(end), capacity: 16, room: 'Sala 1', availableSeats });
const AGENDA = [
  ITEM(IDS.funcional, 'Funcional', '10:00', '11:00', 9),
  ITEM(IDS.yoga, 'Yoga', '12:00', '13:00', 3),
  ITEM(IDS.cross, 'Cross', '19:00', '20:00', 0),
  ITEM(IDS.spinning, 'Spinning', '20:30', '21:15', 0),
];

function studentApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(STUDENT),
    'GET /api/account/csrf': () => json({ token: 'csrf-student' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 3 }]),
    'GET /api/student/me/classes': () => json({ items: AGENDA, page: 1, pageSize: 100, totalCount: AGENDA.length }),
    'GET /api/student/me/classes/bookings': () => json({
      items: [{ classId: IDS.yoga, name: 'Yoga', startsAt: at('12:00'), endsAt: at('13:00'), room: 'Sala 1' }], page: 1, pageSize: 100, hasMore: false,
    }),
    [`GET /api/student/me/classes/${IDS.funcional}/waitlist`]: () => empty(404),
    [`GET /api/student/me/classes/${IDS.cross}/waitlist`]: () => empty(404),
    [`GET /api/student/me/classes/${IDS.spinning}/waitlist`]: () => json({ position: 2 }),
    [`GET /api/student/me/classes/${IDS.spinning}/waitlist/offer`]: () => json({ offerId: OFFER_ID, expiresAt: new Date(Date.now() + 10 * 60_000).toISOString() }),
    'GET /api/student/me/waitlist-whatsapp': () => json({ isVerified: false, isPending: false }),
    ...extra,
  });
}

async function openTomorrow() {
  await userEvent.click(await screen.findByRole('button', { name: `${longDay(TOMORROW)} ${dayMonth(TOMORROW)}` }));
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('StudentClassesScreen', () => {
  it('lists the day with seats, own booking, waitlist and offer states, and a Clases bottom-bar entry', async () => {
    const { calls } = studentApi();
    window.history.pushState({}, '', '/app/clases');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Clases' })).toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'Principal' })).getByRole('link', { name: /Clases/ })).toHaveAttribute('href', '/app/clases');
    await openTomorrow();
    expect(await screen.findByText('9 lugares libres')).toBeInTheDocument();
    expect(screen.getByText('Reservada')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: /Anotarme en la lista de espera de Cross/ })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Ver oferta' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: '1 reserva' })).toHaveAttribute('href', '/app/clases/reservas');
    expect(calls.find((call) => call.path.startsWith('/api/student/me/classes?'))!.path).toContain(encodeURIComponent('T00:00:00-03:00'));
  });

  it('reserves a seat and joins a full class waitlist with bodyless CSRF writes', async () => {
    const { calls } = studentApi({
      [`POST /api/student/me/classes/${IDS.funcional}/booking`]: () => empty(204),
      [`POST /api/student/me/classes/${IDS.cross}/waitlist`]: () => empty(204),
    });
    window.history.pushState({}, '', '/app/clases');
    render(<App session={createSession()} />);
    await openTomorrow();
    await userEvent.click(await screen.findByRole('button', { name: /^Reservar Funcional/ }));
    expect(await screen.findByText('¡Reserva confirmada!')).toBeInTheDocument();
    const reserve = calls.find((call) => call.method === 'POST' && call.path.endsWith('/booking'))!;
    expect(reserve.path).toBe(`/api/student/me/classes/${IDS.funcional}/booking`);
    expect(reserve.body).toBeUndefined();
    expect(reserve.headers.get(CSRF_HEADER)).toBe('csrf-student');
    await userEvent.click(await screen.findByRole('button', { name: /Anotarme en la lista de espera de Cross/ }));
    expect(await screen.findByText('Te anotaste en la lista de espera')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'POST' && call.path === `/api/student/me/classes/${IDS.cross}/waitlist`)).toBe(true);
  });

  it('confirms a live offer from the class detail with its countdown', async () => {
    const { calls } = studentApi({ [`POST /api/student/me/classes/${IDS.spinning}/waitlist/offers/${OFFER_ID}/confirm`]: () => empty(204) });
    window.history.pushState({}, '', `/app/clases?clase=${IDS.spinning}`);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Spinning' })).toBeInTheDocument();
    const offer = await screen.findByRole('region', { name: 'Lugar ofrecido' });
    expect(within(offer).getByRole('timer')).toHaveTextContent(/^(10:00|09:5\d)$/);
    await userEvent.click(within(offer).getByRole('button', { name: /Confirmar el lugar/ }));
    expect(await screen.findByText('¡Reserva confirmada!')).toBeInTheDocument();
    expect(calls.find((call) => call.path.endsWith('/confirm'))!.headers.get(CSRF_HEADER)).toBe('csrf-student');
  });

  it('explains that booking needs a current fee when the agenda is forbidden', async () => {
    studentApi({ 'GET /api/student/me/classes': () => empty(403) });
    window.history.pushState({}, '', '/app/clases');
    render(<App session={createSession()} />);
    expect(await screen.findByText('Reservá con la cuota al día')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver mis reservas' })).toHaveAttribute('href', '/app/clases/reservas');
  });
});

describe('StudentBookingsScreen', () => {
  it('cancels a booking after confirmation and lists own waitlists', async () => {
    const { calls } = studentApi({ [`DELETE /api/student/me/classes/${IDS.yoga}/booking`]: () => empty(204) });
    window.history.pushState({}, '', '/app/clases/reservas');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Mis reservas' })).toBeInTheDocument();
    expect(await screen.findByText(/Tenés un lugar ofrecido/)).toBeInTheDocument();
    await userEvent.click(await screen.findByRole('button', { name: /Cancelar la reserva de Yoga/ }));
    const dialog = await screen.findByRole('dialog', { name: '¿Cancelar tu reserva de Yoga?' });
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cancelar reserva' }));
    expect(await screen.findByText('Reserva cancelada')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'DELETE')!.headers.get(CSRF_HEADER)).toBe('csrf-student');
  });

  it('authorizes WhatsApp notices for the selected gym and shows the one-use code', async () => {
    const { calls } = studentApi({
      'POST /api/student/me/waitlist-whatsapp': () => json({ challenge: 'A1B2C3D4E5F6', expiresAt: new Date(Date.now() + 10 * 60_000).toISOString() }),
    });
    window.history.pushState({}, '', '/app/clases/reservas');
    render(<App session={createSession()} />);
    const card = await screen.findByRole('region', { name: 'Avisos por WhatsApp' });
    await userEvent.type(await within(card).findByLabelText('Número de WhatsApp'), '341 555');
    await userEvent.click(within(card).getByRole('button', { name: 'Autorizar y obtener el código' }));
    expect(within(card).getByText(/Ingresá el número con \+/)).toBeInTheDocument();
    await userEvent.clear(within(card).getByLabelText('Número de WhatsApp'));
    await userEvent.type(within(card).getByLabelText('Número de WhatsApp'), '+5493415550142');
    await userEvent.click(within(card).getByRole('checkbox'));
    await userEvent.click(within(card).getByRole('button', { name: 'Autorizar y obtener el código' }));
    expect(await within(card).findByText('A1B2C3D4E5F6')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/student/me/waitlist-whatsapp')!;
    expect(post.body).toEqual({ phone: '+5493415550142', authorize: true });
  });
});
