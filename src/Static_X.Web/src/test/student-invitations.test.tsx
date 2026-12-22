import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, ALL_PERMISSIONS, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const ROW = (id: number, nombre: string, apellido: string, email: string, appAccessState = 'NoAccount') => ({
  id, nombre, apellido, email, activo: true, paymentStatus: 'Current', paidThrough: '2026-12-20', lastPaidOn: '2026-11-20',
  lastPaymentMethod: 'Cash', appAccessState,
});
const ROWS = [ROW(1, 'Julieta', 'Paz', 'JULIPAZ@GMAIL.COM'), ROW(2, 'Bruno', 'Ledesma', 'bruno@', 'NoAccount'), ROW(3, 'Nicolás', 'Romero', 'nico@gmail.com', 'Active')];
const PREVIEW = {
  previewToken: 'token-1',
  rows: [
    { studentId: 1, name: 'Julieta Paz', email: 'JULIPAZ@GMAIL.COM', status: 'Ready' },
    { studentId: 2, name: 'Bruno Ledesma', email: 'bruno@', status: 'InvalidEmail' },
    { studentId: 3, name: 'Nicolás Romero', email: 'nico@gmail.com', status: 'AlreadyInvited' },
  ],
};

function api(extra: Record<string, (call: RecordedCall) => Response> = {}, account = ADMIN) {
  return mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/permissions': () => json(ALL_PERMISSIONS),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: account.role }]),
    'GET /api/students/roster': () => json({ items: ROWS, page: 1, pageSize: 20, totalCount: 3, businessDate: '2026-12-03' }),
    'POST /api/accounts/invitations/students/bulk/preview': () => json(PREVIEW),
    ...extra,
  });
}

async function openPreview() {
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('checkbox', { name: 'Seleccionar todos los de esta página' }));
  await userEvent.click(screen.getByRole('button', { name: 'Invitar a la app' }));
  return screen.findByRole('dialog', { name: 'Invitar a la app' });
}

beforeEach(() => { window.history.pushState({}, '', '/fichas'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('bulk student invitations', () => {
  it('previews per-row statuses and confirms only the ready rows with the same batch and token', async () => {
    const { calls } = api({ 'POST /api/accounts/invitations/students/bulk': () => json([{ studentId: 1, status: 'Queued' }]) });
    const dialog = await openPreview();
    expect(await within(dialog).findByText('Lista para invitar')).toBeInTheDocument();
    expect(within(dialog).getByText('Email no válido')).toBeInTheDocument();
    expect(within(dialog).getByText('Ya tiene cuenta o invitación')).toBeInTheDocument();
    expect(within(dialog).getByText('julipaz@gmail.com')).toBeInTheDocument();
    const preview = calls.find((call) => call.path === '/api/accounts/invitations/students/bulk/preview')!;
    const { batchId, studentIds } = preview.body as { batchId: string; studentIds: number[] };
    expect(studentIds).toEqual([1, 2, 3]);
    expect(batchId).toMatch(/^[0-9a-f-]{36}$/);
    expect(preview.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(calls.some((call) => call.path === '/api/accounts/invitations/students/bulk')).toBe(false);

    await userEvent.click(within(dialog).getByRole('button', { name: 'Confirmar envío (1)' }));
    expect(await within(dialog).findByText('Envío solicitado')).toBeInTheDocument();
    const confirm = calls.find((call) => call.path === '/api/accounts/invitations/students/bulk')!;
    expect(confirm.body).toEqual({ batchId, studentIds: [1], previewToken: 'token-1' });
    expect(confirm.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(screen.getByText('Invitaciones solicitadas')).toBeInTheDocument();
  });

  it('retries a failed confirmation with the identical payload and re-reviews the same batch after a 409', async () => {
    const responses = [500, 409];
    const { calls } = api({ 'POST /api/accounts/invitations/students/bulk': () => empty(responses.shift() ?? 409) });
    const dialog = await openPreview();
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Confirmar envío (1)' }));
    expect(await within(dialog).findByText(/no se van a duplicar las invitaciones/)).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Confirmar envío (1)' }));
    expect(await within(dialog).findByText(/La vista previa ya no coincide con este lote/)).toBeInTheDocument();
    const confirms = calls.filter((call) => call.path === '/api/accounts/invitations/students/bulk');
    expect(confirms[1]!.body).toEqual(confirms[0]!.body);

    await userEvent.click(within(dialog).getByRole('button', { name: 'Revisar de nuevo' }));
    expect(await within(dialog).findByRole('button', { name: 'Confirmar envío (1)' })).toBeEnabled();
    const previews = calls.filter((call) => call.path === '/api/accounts/invitations/students/bulk/preview');
    expect(previews).toHaveLength(2);
    expect((previews[1]!.body as { batchId: string }).batchId).toBe((previews[0]!.body as { batchId: string }).batchId);
  });

  it('marks conflicting rows for another review', async () => {
    api({ 'POST /api/accounts/invitations/students/bulk': () => json([{ studentId: 1, status: 'Conflict' }]) });
    const dialog = await openPreview();
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Confirmar envío (1)' }));
    expect(await within(dialog).findByText('Cambió el email: revisala de nuevo')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Revisar de nuevo' })).toBeInTheDocument();
  });
});

describe('student profile assignments', () => {
  it('shows the registration date, and own assignment to the assigned trainer', async () => {
    window.history.pushState({}, '', '/students/1');
    api({
      'GET /api/students/1/profile': () => json({
        student: ROWS[0], businessDate: '2026-12-03', trainerAccountId: 'person-2', planId: 4, planName: 'Pase libre', registeredOn: '2025-03-14',
      }),
      'GET /api/payments/students/1': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0, hasMore: false }),
    }, TRAINER);
    render(<App session={createSession()} />);
    expect(await screen.findByText('Alumno desde 14/03/2025')).toBeInTheDocument();
    expect(screen.getByText('Entrenador: vos')).toBeInTheDocument();
    expect(screen.queryByText('Pase libre')).not.toBeInTheDocument();
    expect(screen.getByText('14/03/2025')).toBeInTheDocument();
  });
});
