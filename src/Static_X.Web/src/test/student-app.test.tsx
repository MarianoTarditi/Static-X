import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const STUDENT = { ...ADMIN, id: 'person-3', email: 'martu@example.com', role: 3 };
const PAYMENT = (id: number, paidOn: string, isVoid = false) => ({
  id, sequence: id, amountCents: 4_200_000, paidOn, method: 1, extensionStart: paidOn, coverageStart: paidOn, coverageEndExclusive: '2026-12-21', isVoid,
});
const COVERAGE = {
  studentId: 31, fullName: 'Martina Gómez', active: true, pricePer30DaysCents: 4_200_000, lastPayment: PAYMENT(12, '2026-11-21'),
  businessDate: '2026-12-03', paidThrough: '2026-12-20', coverageEndExclusive: '2026-12-21', status: 1,
};
const ROUTINE = {
  id: 4, name: 'Fuerza base', revision: '0b8f3a4e-1c2d-4e5f-8a9b-0c1d2e3f4a5b', instructions: null,
  days: [{ name: 'Piernas', instructions: null, exercises: [{ name: 'Sentadilla', sets: 4, repetitions: 8, durationSeconds: null, restSeconds: 120, notes: null }] }],
};
const SECOND = {
  id: 7, name: 'Movilidad', revision: '7d6c5b4a-3e2f-4a1b-9c8d-7e6f5a4b3c2d', instructions: null,
  days: [{ name: 'Cadera', instructions: null, exercises: [{ name: 'Puente de glúteos', sets: 3, repetitions: 12, durationSeconds: null, restSeconds: 45, notes: null }] }],
};
const SUMMARY = (routine: typeof ROUTINE) => ({ id: routine.id, name: routine.name, revision: routine.revision, dayCount: 1, exerciseCount: 1 });

const PROGRESS_PATH = `/api/student/me/routines/${ROUTINE.id}/${ROUTINE.revision}/progress`;

function studentApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(STUDENT),
    'GET /api/account/csrf': () => json({ token: 'csrf-student' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 3 }]),
    'GET /api/student/me/profile': () => json({ id: 31, nombre: 'Martina', apellido: 'Gómez', email: 'martu@example.com', activo: true }),
    'GET /api/student/me/coverage': () => json(COVERAGE),
    'GET /api/student/me/payments': () => json([PAYMENT(12, '2026-11-21'), PAYMENT(11, '2026-10-22', true)]),
    'GET /api/student/me/payments/count': () => json({ totalCount: 2 }),
    'GET /api/student/me/routines': () => json({ routines: [SUMMARY(ROUTINE)] }),
    'GET /api/student/me/routines/4': () => json(ROUTINE),
    [`GET ${PROGRESS_PATH}`]: () => json({ businessDate: '2026-12-03', completedByDay: {} }),
    ...extra,
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('StudentAppScreen', () => {
  it('restores a saved exercise mark and clears it for the displayed business date', async () => {
    window.history.replaceState({}, '', '/app/rutina');
    let completed = true;
    const { calls } = studentApi({
      [`GET ${PROGRESS_PATH}`]: () => json({ businessDate: '2026-12-03', completedByDay: completed ? { 0: [0] } : {} }),
      [`PUT ${PROGRESS_PATH}/0/0`]: (call) => {
        completed = (call.body as { completed: boolean }).completed;
        return empty();
      },
    });
    render(<App session={createSession()} />);
    const exercise = await screen.findByRole('button', { name: /Sentadilla/, pressed: true });
    expect(screen.getByRole('progressbar', { name: 'Ejercicios hechos' })).toHaveAttribute('aria-valuenow', '100');
    await userEvent.click(exercise);
    await waitFor(() => expect(exercise).toHaveAttribute('aria-pressed', 'false'));
    expect(calls.find((call) => call.path === `${PROGRESS_PATH}/0/0`)?.body).toEqual({ businessDate: '2026-12-03', completed: false });
    expect(screen.getByRole('progressbar', { name: 'Ejercicios hechos' })).toHaveAttribute('aria-valuenow', '0');
  });

  it('lets the student pick one of several routines and tracks progress on the selected one', async () => {
    window.history.replaceState({}, '', '/app/rutina');
    const secondProgress = `/api/student/me/routines/${SECOND.id}/${SECOND.revision}/progress`;
    const { calls } = studentApi({
      'GET /api/student/me/routines': () => json({ routines: [SUMMARY(ROUTINE), SUMMARY(SECOND)] }),
      'GET /api/student/me/routines/7': () => json(SECOND),
      [`GET ${secondProgress}`]: () => json({ businessDate: '2026-12-03', completedByDay: {} }),
      [`PUT ${secondProgress}/0/0`]: () => empty(),
    });
    render(<App session={createSession()} />);
    const selector = await screen.findByRole('combobox', { name: 'Rutina' });
    expect(within(selector).getAllByRole('option').map((option) => option.textContent)).toEqual(['Fuerza base', 'Movilidad']);
    expect(await screen.findByRole('button', { name: /Sentadilla/ })).toBeInTheDocument();

    await userEvent.selectOptions(selector, '7');
    expect(window.location.search).toBe('?rutina=7');
    const exercise = await screen.findByRole('button', { name: /Puente de glúteos/ });
    expect(screen.queryByRole('button', { name: /Sentadilla/ })).not.toBeInTheDocument();
    await waitFor(() => expect(exercise).toBeEnabled());
    await userEvent.click(exercise);
    await waitFor(() => expect(calls.some((call) => call.method === 'PUT' && call.path === `${secondProgress}/0/0`)).toBe(true));
    expect(calls.some((call) => call.method === 'PUT' && call.path.startsWith(PROGRESS_PATH))).toBe(false);
  });

  it('marks the whole day complete with one confirmed change per pending exercise and can undo it', async () => {
    window.history.replaceState({}, '', '/app/rutina');
    const marks = new Set<number>([1]);
    const two = { ...ROUTINE, days: [{ ...ROUTINE.days[0]!, exercises: [...ROUTINE.days[0]!.exercises,
      { name: 'Estocadas', sets: 3, repetitions: 10, durationSeconds: null, restSeconds: null, notes: null },
      { name: 'Peso muerto', sets: 3, repetitions: 6, durationSeconds: null, restSeconds: 90, notes: null }] }] };
    const put = (position: number) => (call: RecordedCall) => {
      if ((call.body as { completed: boolean }).completed) marks.add(position); else marks.delete(position);
      return empty();
    };
    const { calls } = studentApi({
      'GET /api/student/me/routines/4': () => json(two),
      [`GET ${PROGRESS_PATH}`]: () => json({ businessDate: '2026-12-03', completedByDay: { 0: [...marks] } }),
      [`PUT ${PROGRESS_PATH}/0/0`]: put(0), [`PUT ${PROGRESS_PATH}/0/1`]: put(1), [`PUT ${PROGRESS_PATH}/0/2`]: put(2),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('button', { name: /Estocadas/, pressed: true })).toBeInTheDocument();
    const markDay = await screen.findByRole('button', { name: 'Marcar día completo' });
    await waitFor(() => expect(markDay).toBeEnabled());
    await userEvent.click(markDay);
    const undo = await screen.findByRole('button', { name: 'Desmarcar día' });
    const puts = calls.filter((call) => call.method === 'PUT');
    expect(puts.map((call) => call.path)).toEqual([`${PROGRESS_PATH}/0/0`, `${PROGRESS_PATH}/0/2`]);
    expect(puts.every((call) => (call.body as { completed: boolean; businessDate: string }).completed && (call.body as { businessDate: string }).businessDate === '2026-12-03')).toBe(true);
    expect(screen.getByRole('progressbar', { name: 'Ejercicios hechos' })).toHaveAttribute('aria-valuenow', '100');
    await waitFor(() => expect(undo).toBeEnabled());
    await userEvent.click(undo);
    expect(await screen.findByRole('button', { name: 'Marcar día completo' })).toBeInTheDocument();
    await waitFor(() => expect(marks.size).toBe(0));
  });

  it('shows a rest timer for exercises that have rest', async () => {
    window.history.replaceState({}, '', '/app/rutina');
    studentApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('timer')).toHaveTextContent('2:00');
    expect(screen.getByRole('button', { name: 'Iniciar descanso del ejercicio 1' })).toBeInTheDocument();
  });

  it('lands a Student on /app with profile, coverage and routine', async () => {
    const { calls } = studentApi();
    window.history.pushState({}, '', '/');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Hola, Martina' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/app');
    const coverage = await screen.findByRole('region', { name: 'Estado de la cuota' });
    expect(within(coverage).getByText('Cuota al día')).toBeInTheDocument();
    expect(within(coverage).getByText('18 días')).toBeInTheDocument();
    expect(within(coverage).getByText(/Cubierta hasta el/)).toBeInTheDocument();
    expect(await screen.findByText('Fuerza base')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Empezar' })).toHaveAttribute('href', '/app/rutina?rutina=4');
    // Same shell as staff: the sidebar lists only the student's own screens.
    const nav = screen.getByRole('navigation', { name: 'Navegación principal' });
    expect(within(nav).getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual(['/', '/app', '/app/rutina', '/app/pagos', '/account']);
    expect(within(nav).getByRole('link', { name: 'Inicio' })).toHaveClass('is-active');
    expect(within(nav).queryByRole('link', { name: /Alumnos|Cobros|Fichas|Check-in/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('search')).not.toBeInTheDocument();
    expect(calls.every((call) => call.method === 'GET')).toBe(true);
  });

  it('pages the payment history 10 at a time so older payments stay reachable', async () => {
    const { calls } = studentApi({
      'GET /api/student/me/payments': (call) => json(call.path.includes('page=2')
        ? [PAYMENT(3, '2025-01-05')]
        : Array.from({ length: 10 }, (_, index) => PAYMENT(20 - index, '2026-11-21'))),
      'GET /api/student/me/payments/count': () => json({ totalCount: 11 }),
    });
    window.history.pushState({}, '', '/app/pagos');
    render(<App session={createSession()} />);
    expect(await screen.findByText(/Mostrando 1–10 de 11 pagos/)).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/student/me/payments?page=1&pageSize=10')).toBe(true);
    await userEvent.click(screen.getByRole('button', { name: 'Página 2' }));
    expect(await screen.findByRole('link', { name: /Ver el recibo N° 3 / })).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/student/me/payments?page=2&pageSize=10')).toBe(true);
  });

  it('shows the fee state with the approved words and a voided payment', async () => {
    studentApi();
    window.history.pushState({}, '', '/app/pagos');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Mis pagos' })).toBeInTheDocument();
    expect(await screen.findByText('Al día')).toBeInTheDocument();
    expect(screen.getByText('$ 42.000', { selector: 'strong' })).toBeInTheDocument();
    expect(await screen.findByText('Anulado')).toBeInTheDocument();
  });

  it('pauses the routine without coverage and points to payments', async () => {
    studentApi({ 'GET /api/student/me/routines': () => json({}, 402) });
    window.history.pushState({}, '', '/app/rutina');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Tu rutina está en pausa' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('link', { name: 'Ver mis pagos' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Mis pagos' })).toBeInTheDocument();
  });

  it('keeps staff out of the student app', async () => {
    mockApi({
      'GET /api/account/me': () => json(ADMIN), 'GET /api/account/csrf': () => json({ token: 't' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
      'GET /api/students/roster': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0, businessDate: '2026-12-03' }),
      'GET /api/payments/summary': () => json({ businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    });
    window.history.pushState({}, '', '/app');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Alumnos' })).toBeInTheDocument();
  });
});
