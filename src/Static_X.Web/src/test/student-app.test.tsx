import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

const STUDENT = { ...ADMIN, id: 'person-3', email: 'martu@example.com', role: 3 };
const PAYMENT = (id: number, paidOn: string, isVoid = false) => ({
  id, sequence: id, amountCents: 4_200_000, paidOn, method: 1, extensionStart: paidOn, coverageStart: paidOn, coverageEndExclusive: '2026-12-21', isVoid,
});
const COVERAGE = {
  studentId: 31, fullName: 'Martina Gómez', active: true, pricePer30DaysCents: 4_200_000, lastPayment: PAYMENT(12, '2026-11-21'),
  businessDate: '2026-12-03', paidThrough: '2026-12-20', coverageEndExclusive: '2026-12-21', status: 1,
};
const ROUTINE = {
  routine: {
    revision: '0b8f3a4e-1c2d-4e5f-8a9b-0c1d2e3f4a5b', title: 'Fuerza base', instructions: null,
    days: [{ name: 'Piernas', instructions: null, exercises: [{ name: 'Sentadilla', sets: 4, repetitions: 8, durationSeconds: null, restSeconds: 120, notes: null }] }],
  },
};

function studentApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(STUDENT),
    'GET /api/account/csrf': () => json({ token: 'csrf-student' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 3 }]),
    'GET /api/student/me/profile': () => json({ id: 31, nombre: 'Martina', apellido: 'Gómez', email: 'martu@example.com', activo: true }),
    'GET /api/student/me/coverage': () => json(COVERAGE),
    'GET /api/student/me/payments': () => json([PAYMENT(12, '2026-11-21'), PAYMENT(11, '2026-10-22', true)]),
    'GET /api/student/me/routine': () => json(ROUTINE),
    'GET /api/routines/videos': () => json({ items: [{ id: '9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d', revision: '7d6c5b4a-3e2f-4a1b-9c8d-7e6f5a4b3c2d', title: 'Sentadilla', category: 'exercise', description: null, length: 1_000_000 }] }),
    ...extra,
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('StudentAppScreen', () => {
  it('lands a Student on /app with profile, coverage, routine and videos', async () => {
    const { calls } = studentApi();
    window.history.pushState({}, '', '/');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Martina' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/app');
    const coverage = await screen.findByRole('region', { name: 'Estado de la cuota' });
    expect(within(coverage).getByText('Cuota al día')).toBeInTheDocument();
    expect(within(coverage).getByText('18 días')).toBeInTheDocument();
    expect(within(coverage).getByText(/Cubierta hasta el/)).toBeInTheDocument();
    expect(await screen.findByText('Piernas')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Reproducir Sentadilla' })).toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'Principal' })).getByRole('link', { name: /Pagos/ })).toHaveAttribute('href', '/app/pagos');
    expect(calls.every((call) => call.method === 'GET')).toBe(true);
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
    studentApi({ 'GET /api/student/me/routine': () => json({}, 402) });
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
