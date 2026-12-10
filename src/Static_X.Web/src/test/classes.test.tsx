import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { businessInstant, mondayOf } from '@/features/classes/time';
import { addDays, businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const NEXT_MONDAY = addDays(mondayOf(businessToday()), 7);
const TUESDAY = addDays(NEXT_MONDAY, 1);
const CROSS_ID = '0d6f1c2a-3b4c-4d5e-8f60-718293a4b5c6';
const FUNC_ID = '1e7a2b3c-4d5e-4f60-9a71-8293a4b5c6d7';
const CROSS_REVISION = 'aa11bb22-cc33-4d44-8e55-ff6677889900';
const ENTRY_1 = '2f8b3c4d-5e6f-4a71-8b82-93a4b5c6d7e8';
const ENTRY_2 = '3a9c4d5e-6f70-4b82-9c93-a4b5c6d7e8f9';

const CLASS = (id: string, name: string, start: string, end: string, extra: Record<string, unknown> = {}) => ({
  id, name, trainerAccountId: 'acc-diego', startsAt: new Date(businessInstant(TUESDAY, start)).toISOString(),
  endsAt: new Date(businessInstant(TUESDAY, end)).toISOString(), capacity: 15, room: 'Box', isCancelled: false,
  revision: CROSS_REVISION, ...extra,
});
const CROSS = CLASS(CROSS_ID, 'Cross', '19:00', '20:00');
const FUNCIONAL = CLASS(FUNC_ID, 'Funcional', '07:00', '08:00', { room: 'Sala 1', revision: '99887766-5544-4332-8211-00ffeeddccbb' });

function classesApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/trainers': () => json({ items: [{ accountId: 'acc-diego', email: 'diego@gmail.com', isEnabled: true, emailConfirmed: true }], page: 1, pageSize: 100, totalCount: 1 }),
    'GET /api/classes': () => json({ items: [FUNCIONAL, CROSS], page: 1, pageSize: 100, totalCount: 2 }),
    [`GET /api/classes/${CROSS_ID}/occupancy`]: () => json({ capacity: 15, activeReservationCount: 15, availableSeats: 0, isCancelled: false }),
    [`GET /api/classes/${FUNC_ID}/occupancy`]: () => json({ capacity: 15, activeReservationCount: 13, availableSeats: 2, isCancelled: false }),
    [`GET /api/classes/${CROSS_ID}/enrollees`]: () => json({ items: [{ firstName: 'Camila', lastName: 'Sosa' }], page: 1, pageSize: 50, hasMore: false }),
    [`GET /api/classes/${CROSS_ID}/waitlist`]: () => json({
      items: [{ entryId: ENTRY_1, firstName: 'Tomás', lastName: 'Aguirre' }, { entryId: ENTRY_2, firstName: 'Martina', lastName: 'Giménez' }],
      page: 1, pageSize: 50, hasMore: false, nextEligibleEntryId: ENTRY_1,
    }),
    [`GET /api/classes/${FUNC_ID}/enrollees`]: () => json({ items: [], page: 1, pageSize: 50, hasMore: false }),
    [`GET /api/classes/${FUNC_ID}/waitlist`]: () => json({
      items: [{ entryId: ENTRY_1, firstName: 'Tomás', lastName: 'Aguirre' }], page: 1, pageSize: 50, hasMore: false, nextEligibleEntryId: ENTRY_1,
    }),
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', `/clases?semana=${NEXT_MONDAY}`); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('ClassesScreen', () => {
  it('reads the week with an explicit-offset window and shows occupancy per class', async () => {
    const { calls } = classesApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Clases y horarios' })).toBeInTheDocument();
    const cross = await screen.findByRole('button', { name: /^Cross, Martes/ });
    expect(cross).toHaveAccessibleName(expect.stringContaining('sin lugares libres'));
    expect(await screen.findByText('13/15')).toBeInTheDocument();
    expect(screen.getByText(/2 clases, 93% de ocupación/)).toBeInTheDocument();
    const agenda = calls.find((call) => call.path.startsWith('/api/classes?'))!;
    expect(agenda.path).toContain(`from=${encodeURIComponent(`${NEXT_MONDAY}T00:00:00-03:00`)}`);
    expect(agenda.path).toContain(`to=${encodeURIComponent(`${addDays(NEXT_MONDAY, 7)}T00:00:00-03:00`)}`);
    expect(agenda.path).toContain('pageSize=100');
    expect(document.title).toBe('Clases y horarios, Static-X');
  });

  it('shows enrollees and the waitlist, and gives the seat only to the next eligible entry', async () => {
    const { calls } = classesApi({ [`POST /api/classes/${FUNC_ID}/waitlist/assign`]: () => empty(204) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: /^Cross, Martes/ }));
    const detail = await screen.findByRole('complementary', { name: 'Detalle de Cross' });
    expect(await within(detail).findByText('Camila Sosa')).toBeInTheDocument();
    expect(await within(detail).findByText('Lleno, 2 en espera')).toBeInTheDocument();
    // A full class cannot take a manual assignment.
    expect(within(detail).queryByRole('button', { name: /Dar lugar/ })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: /^Funcional, Martes/ }));
    const funcional = await screen.findByRole('complementary', { name: 'Detalle de Funcional' });
    await userEvent.click(await within(funcional).findByRole('button', { name: 'Dar lugar a Tomás Aguirre' }));
    expect(await screen.findByText('Lugar asignado')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path.endsWith('/waitlist/assign'))!;
    expect(post.body).toEqual({ expectedEntryId: ENTRY_1 });
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('creates a class with explicit Buenos Aires offsets', async () => {
    const created = CLASS('4b0d5e6f-7081-4c93-8da4-b5c6d7e8f9a0', 'Spinning', '20:30', '21:15', { capacity: 20, room: null });
    const { calls } = classesApi({ 'POST /api/classes': () => json(created, 201) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Nueva clase' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nueva clase' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Programar clase' }));
    expect(within(dialog).getByText('Escribí el nombre de la clase. Por ejemplo: Funcional.')).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Spinning');
    const date = within(dialog).getByLabelText('Fecha');
    await userEvent.clear(date);
    await userEvent.type(date, TUESDAY);
    const start = within(dialog).getByLabelText('Inicio');
    await userEvent.clear(start);
    await userEvent.type(start, '20:30');
    const end = within(dialog).getByLabelText('Fin');
    await userEvent.clear(end);
    await userEvent.type(end, '21:15');
    const capacity = within(dialog).getByLabelText('Cupo');
    await userEvent.clear(capacity);
    await userEvent.type(capacity, '20');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Programar clase' }));
    expect(await screen.findByText('Clase programada')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/classes')!;
    expect(post.body).toEqual({
      name: 'Spinning', trainerAccountId: 'acc-diego', startsAt: `${TUESDAY}T20:30:00-03:00`, endsAt: `${TUESDAY}T21:15:00-03:00`, capacity: 20, room: null,
    });
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('edits and cancels with the class revision header, without hyphens', async () => {
    const { calls } = classesApi({
      [`PUT /api/classes/${CROSS_ID}`]: () => json({ ...CROSS, capacity: 18, revision: 'bb11bb22-cc33-4d44-8e55-ff6677889900' }),
      [`POST /api/classes/${CROSS_ID}/cancel`]: () => json({ ...CROSS, isCancelled: true }),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: /^Cross, Martes/ }));
    const detail = await screen.findByRole('complementary', { name: 'Detalle de Cross' });
    await userEvent.click(within(detail).getByRole('button', { name: 'Editar clase' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar clase' });
    expect(within(dialog).getByLabelText('Inicio')).toHaveValue('19:00');
    const capacity = within(dialog).getByLabelText('Cupo');
    await userEvent.clear(capacity);
    await userEvent.type(capacity, '18');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Guardar cambios' }));
    expect(await screen.findByText('Cambios guardados')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.headers.get('X-Class-Revision')).toBe(CROSS_REVISION.replace(/-/g, ''));
    expect(put.body).toMatchObject({ name: 'Cross', capacity: 18, startsAt: `${TUESDAY}T19:00:00-03:00`, room: 'Box' });

    await userEvent.click(within(await screen.findByRole('complementary', { name: 'Detalle de Cross' })).getByRole('button', { name: 'Cancelar clase' }));
    const confirm = await screen.findByRole('dialog', { name: /¿Cancelar Cross/ });
    expect(calls.some((call) => call.path.endsWith('/cancel'))).toBe(false);
    await userEvent.click(within(confirm).getByRole('button', { name: 'Cancelar clase' }));
    expect(await screen.findByText('Clase cancelada')).toBeInTheDocument();
    const cancel = calls.find((call) => call.path.endsWith('/cancel'))!;
    expect(cancel.method).toBe('POST');
    expect(cancel.body).toBeUndefined();
    expect(cancel.headers.get('X-Class-Revision')).toMatch(/^[0-9a-f]{32}$/);
    expect(cancel.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('explains a conflicting edit without showing the server message', async () => {
    classesApi({ [`PUT /api/classes/${CROSS_ID}`]: () => new Response(JSON.stringify({ title: 'server text' }), { status: 409 }) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: /^Cross, Martes/ }));
    await userEvent.click(within(await screen.findByRole('complementary', { name: 'Detalle de Cross' })).getByRole('button', { name: 'Editar clase' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar clase' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Guardar cambios' }));
    expect(await within(dialog).findByText(/No pudimos guardar los cambios/)).toBeInTheDocument();
    expect(screen.queryByText('server text')).not.toBeInTheDocument();
  });
});
