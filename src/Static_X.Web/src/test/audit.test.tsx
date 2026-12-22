import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { duration, fieldValue, paidUntil } from '@/features/audit/labels';
import { ADMIN, json, mockApi } from './api-mock';

const page = (items: unknown[]) => ({ items, from: '2026-11-22', to: '2026-12-21', page: 1, pageSize: 20, totalCount: items.length });
const VOID = {
  id: 9, event: 2, occurredAt: '2026-12-20T13:30:00Z', actorName: 'Agustina Pérez', studentId: 4, studentName: 'Ana Gómez', paymentId: 31,
  amountCents: 2_500_000, method: 1, paidUntilBefore: '2027-01-15', paidUntilAfter: '2026-12-16', detail: 'Cobro duplicado',
  changes: [{ field: 'voidReason', before: null, after: 'Cobro duplicado' }], ipAddress: '190.2.3.4', device: 'Chrome · Windows',
};

function auditApi(extra: Parameters<typeof mockApi>[0] = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/audit/payments': () => json(page([VOID])),
    'GET /api/audit/sessions': () => json(page([{ sessionId: 's-1', accountId: 'person-2', email: 'profe@example.com', startedAt: '2026-12-20T12:00:00Z',
      endedAt: '2026-12-20T13:05:00Z', status: 'Logout', durationMinutes: 65, ipAddress: '10.0.0.1', device: 'Safari · iPhone' }])),
    'GET /api/audit/events': () => json(page([{ id: 3, event: 2, occurredAt: '2026-12-20T11:00:00Z', accountId: 'person-2', email: 'profe@example.com',
      sessionId: null, failureReason: 3, administratorEmail: null, ipAddress: '10.0.0.1', device: null, userAgent: null }])),
    'GET /api/audit/students/4/trace': () => json({ studentId: 4, studentName: 'Ana Gómez', isDeleted: false, originalPaidUntil: '2026-12-16',
      originalBeforeAudit: true, transformations: [VOID], currentPaidUntil: '2026-12-16', validPayments: 2 }),
    ...extra,
  });
}

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it('formats audited values for people', () => {
  expect(paidUntil('2026-12-16')).toBe('15/12/2026');
  expect(paidUntil(null)).toBe('Sin pagos');
  expect(duration(65)).toBe('1 h 5 min');
  expect(fieldValue('method', '2')).toBe('Transferencia');
  expect(fieldValue('coverageEndExclusive', '2027-01-15')).toBe('14/01/2027');
});

it('shows collections, sessions and events with their filters in the audit screen', async () => {
  window.history.pushState({}, '', '/auditoria');
  auditApi();
  render(<App session={createSession()} />);
  expect(await screen.findByRole('heading', { name: 'Auditoría', level: 1 })).toBeVisible();
  const collections = await screen.findByRole('table', { name: 'Auditoría de cobros' });
  expect(await within(collections).findByText('Pago anulado')).toBeVisible();
  expect(within(collections).getByRole('link', { name: 'Ana Gómez' })).toHaveAttribute('href', '/auditoria/alumnos/4');
  expect(within(collections).getByText('Motivo: Cobro duplicado')).toBeVisible();

  await userEvent.click(screen.getByRole('tab', { name: 'Sesiones' }));
  const sessions = await screen.findByRole('table', { name: 'Sesiones' });
  expect(await within(sessions).findByText('Cerrada por el usuario')).toBeVisible();
  expect(within(sessions).getByText('1 h 5 min')).toBeVisible();
  expect(screen.getByLabelText('Desde')).toBeVisible();
  expect(screen.getByLabelText('Buscar por usuario')).toBeVisible();

  await userEvent.click(screen.getByRole('tab', { name: 'Eventos' }));
  const events = await screen.findByRole('table', { name: 'Eventos de sesión' });
  expect(await within(events).findByText('Contraseña incorrecta')).toBeVisible();
  expect(screen.getByRole('button', { name: /Evento/ })).toBeVisible();
});

it('rebuilds a student fee trace with its original, transformed and current states', async () => {
  window.history.pushState({}, '', '/auditoria/alumnos/4');
  auditApi();
  render(<App session={createSession()} />);
  expect(await screen.findByText('Anterior a la auditoría: sin autor ni fecha')).toBeVisible();
  expect(screen.getByRole('heading', { name: 'Transformaciones' })).toBeVisible();
  expect(screen.getByText('2 pagos válidos')).toBeVisible();
});

it('leaves the origin of the records out of every table and detail', async () => {
  window.history.pushState({}, '', '/auditoria');
  auditApi();
  render(<App session={createSession()} />);
  const headers = (name: string) => within(screen.getByRole('table', { name })).getAllByRole('columnheader').map((header) => header.textContent);
  expect(await screen.findByText('Pago anulado')).toBeVisible();
  expect(headers('Auditoría de cobros')).toEqual(['Fecha', 'Evento', 'Alumno', 'Pagado hasta / importe', 'Usuario', 'Acciones']);
  await userEvent.click(screen.getByRole('button', { name: 'Acciones del registro 9' }));
  await userEvent.click(screen.getByRole('menuitem', { name: 'Ver detalle' }));
  expect(await screen.findByRole('dialog')).toHaveTextContent('Motivo: Cobro duplicado');
  expect(document.body).not.toHaveTextContent(/190\.2\.3\.4|Chrome/);
  await userEvent.keyboard('{Escape}');
  await userEvent.click(screen.getByRole('tab', { name: 'Sesiones' }));
  expect(await screen.findByText('Cerrada por el usuario')).toBeVisible();
  expect(headers('Sesiones')).toEqual(['Usuario', 'Inicio', 'Estado', 'Duración', 'Acciones']);
  await userEvent.click(screen.getByRole('tab', { name: 'Eventos' }));
  expect(await screen.findByText('Contraseña incorrecta')).toBeVisible();
  expect(headers('Eventos de sesión')).toEqual(['Fecha', 'Evento', 'Usuario', 'Detalle']);
  expect(document.body).not.toHaveTextContent(/10\.0\.0\.1|Safari/);
});

it('asks the server for ten rows per page in every tab', async () => {
  window.history.pushState({}, '', '/auditoria');
  const { calls } = auditApi({ 'GET /api/audit/payments': () => json({ ...page([VOID]), pageSize: 10, totalCount: 11 }) });
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('button', { name: /^(Página )?2$/ }));
  await waitFor(() => expect(calls.some((call) => call.path === '/api/audit/payments?page=2&pageSize=10')).toBe(true));
  await userEvent.click(screen.getByRole('tab', { name: 'Sesiones' }));
  await userEvent.click(screen.getByRole('tab', { name: 'Eventos' }));
  await waitFor(() => expect(calls.some((call) => call.path === '/api/audit/events?page=1&pageSize=10')).toBe(true));
  expect(calls.some((call) => call.path === '/api/audit/sessions?page=1&pageSize=10')).toBe(true);
});

it('pages a long trace keeping the order number of each transformation', async () => {
  window.history.pushState({}, '', '/auditoria/alumnos/4');
  auditApi({ 'GET /api/audit/students/4/trace': () => json({ studentId: 4, studentName: 'Ana Gómez', isDeleted: false, originalPaidUntil: null, originalBeforeAudit: false,
    transformations: Array.from({ length: 12 }, (_, index) => ({ ...VOID, id: index + 1 })), currentPaidUntil: null, validPayments: 0 }) });
  render(<App session={createSession()} />);
  const table = await screen.findByRole('table', { name: 'Transformaciones' });
  await waitFor(() => expect(within(table).getAllByRole('row')).toHaveLength(11));
  await userEvent.click(screen.getByRole('button', { name: /^(Página )?2$/ }));
  expect(within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell')[0]!.textContent)).toEqual(['11', '12']);
});

it('lets a platform administrator open the platform audit offered in the menu', async () => {
  window.history.pushState({}, '', '/plataforma/auditoria');
  auditApi({
    'GET /api/account/me': () => json({ ...ADMIN, gymId: null, role: 4, isPlatformAdministrator: true, membershipRevision: null }),
    'GET /api/account/memberships': () => json([]),
    'GET /api/platform/audit/sessions': () => json(page([])),
  });
  render(<App session={createSession()} />);
  expect(await screen.findByRole('heading', { name: 'Auditoría', level: 1 })).toBeVisible();
  expect(window.location.pathname).toBe('/plataforma/auditoria');
  expect(await screen.findByText('Sin sesiones')).toBeVisible();
});
