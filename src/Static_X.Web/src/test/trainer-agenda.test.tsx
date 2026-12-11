import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { businessInstant, mondayOf } from '@/features/classes/time';
import { addDays, businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'acc-diego', email: 'diego@example.com', role: 2 };
const LAST_MONDAY = addDays(mondayOf(businessToday()), -7);
const NEXT_MONDAY = addDays(mondayOf(businessToday()), 7);
const PAST_ID = '0d6f1c2a-3b4c-4d5e-8f60-718293a4b5c6';
const FUTURE_ID = '1e7a2b3c-4d5e-4f60-9a71-8293a4b5c6d7';

const CLASS = (id: string, date: string) => ({
  id, name: 'Funcional', trainerAccountId: 'acc-diego', startsAt: new Date(businessInstant(date, '07:00')).toISOString(),
  endsAt: new Date(businessInstant(date, '08:00')).toISOString(), capacity: 14, room: 'Sala 1', isCancelled: false,
  revision: 'aa11bb22-cc33-4d44-8e55-ff6677889900',
});

function trainerApi(classes: unknown[], extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(TRAINER),
    'GET /api/account/csrf': () => json({ token: 'csrf-trainer' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 2 }]),
    'GET /api/trainer/me/classes': () => json({ items: classes, page: 1, pageSize: 100, totalCount: classes.length }),
    [`GET /api/classes/${PAST_ID}/occupancy`]: () => json({ capacity: 14, activeReservationCount: 2, availableSeats: 12, isCancelled: false }),
    [`GET /api/classes/${FUTURE_ID}/occupancy`]: () => json({ capacity: 14, activeReservationCount: 1, availableSeats: 13, isCancelled: false }),
    [`GET /api/classes/${PAST_ID}/attendance`]: () => json({
      items: [{ studentId: 11, firstName: 'Micaela', lastName: 'Ruiz', present: null }, { studentId: 12, firstName: 'Gonzalo', lastName: 'Medina', present: true }],
      page: 1, pageSize: 50, hasMore: false,
    }),
    [`GET /api/classes/${FUTURE_ID}/attendance`]: () => json({ items: [{ studentId: 11, firstName: 'Micaela', lastName: 'Ruiz', present: null }], page: 1, pageSize: 50, hasMore: false }),
    ...extra,
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('TrainerAgendaScreen', () => {
  beforeEach(() => { window.history.pushState({}, '', `/agenda?semana=${LAST_MONDAY}`); });

  it('reads the assigned agenda with an explicit-offset window and marks attendance with CSRF', async () => {
    const { calls } = trainerApi([CLASS(PAST_ID, addDays(LAST_MONDAY, 1))], {
      [`PUT /api/classes/${PAST_ID}/attendance/11`]: () => empty(204),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Mi agenda' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Mi agenda' })).toBeInTheDocument();
    const agenda = calls.find((call) => call.path.startsWith('/api/trainer/me/classes'))!;
    const query = new URL(agenda.path, 'https://localhost').searchParams;
    expect(query.get('from')).toBe(businessInstant(LAST_MONDAY, '00:00'));
    expect(query.get('to')).toBe(businessInstant(addDays(LAST_MONDAY, 7), '00:00'));

    await userEvent.click(await screen.findByRole('button', { name: /^Funcional, Martes/ }));
    const detail = await screen.findByRole('complementary', { name: 'Detalle de Funcional' });
    expect(await within(detail).findByText('1 vino de 2 anotados')).toBeInTheDocument();
    await userEvent.click(within(detail).getByRole('button', { name: /^Micaela Ruiz: sin marcar/ }));
    expect(await within(detail).findByText('2 vinieron de 2 anotados')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.path).toBe(`/api/classes/${PAST_ID}/attendance/11`);
    expect(put.body).toEqual({ present: true });
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-trainer');
    expect(within(detail).getByRole('button', { name: /^Micaela Ruiz: vino/ })).toHaveAttribute('aria-pressed', 'true');
  });

  it('keeps attendance read-only until the class starts', async () => {
    window.history.pushState({}, '', `/agenda?semana=${NEXT_MONDAY}&clase=${FUTURE_ID}`);
    const { calls } = trainerApi([CLASS(FUTURE_ID, addDays(NEXT_MONDAY, 1))]);
    render(<App session={createSession()} />);
    const detail = await screen.findByRole('complementary', { name: 'Detalle de Funcional' });
    expect(await within(detail).findByText('Vas a poder marcar la asistencia desde las 07:00.')).toBeInTheDocument();
    expect(within(detail).getByRole('button', { name: /^Micaela Ruiz/ })).toBeDisabled();
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
  });

  it('is not available to gym administrators', async () => {
    mockApi({
      'GET /api/account/me': () => json(ADMIN),
      'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('navigation', { name: /principal/i })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { level: 1, name: 'Mi agenda' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Mi agenda' })).not.toBeInTheDocument();
  });
});
