import { afterEach, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { ADMIN, empty, json, mockApi } from './api-mock';

afterEach(() => vi.unstubAllGlobals());

it('opens notification history, paginates by cursor and syncs the bell after marking a notice read', async () => {
  const notices = [
    { id: '42', businessDate: '2026-11-17', amountCents: 4200, readAt: null as string | null },
    { id: '41', businessDate: '2026-11-16', amountCents: 4100, readAt: '2026-11-17T15:00:00Z' },
    { id: '40', businessDate: '2026-11-15', amountCents: 4000, readAt: '2026-11-17T15:00:00Z' },
  ].map((item) => ({ ...item, kind: 'paymentVoided' }));
  const { calls } = mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([]),
    'GET /api/notifications': (call) => {
      const unread = notices.filter((item) => !item.readAt);
      const older = call.path.includes('beforeId=41');
      const filtered = call.path.includes('unreadOnly=true');
      return json({ unreadCount: unread.length, items: filtered ? unread : older ? notices.slice(2) : notices.slice(0, 2),
        nextBeforeId: older || filtered ? null : '41' });
    },
    'PATCH /api/notifications/42/read': () => { notices[0]!.readAt = '2026-11-17T15:00:00Z'; return empty(); },
  });
  window.history.pushState({}, '', '/dashboard');
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('button', { name: 'Notificaciones: 1 sin leer' }));
  await userEvent.click(screen.getByRole('link', { name: 'Ver todas' }));
  const history = within(await screen.findByRole('region', { name: 'Historial de notificaciones' }));
  expect(window.location.pathname).toBe('/notificaciones');
  expect(screen.queryByRole('region', { name: 'Bandeja de notificaciones' })).not.toBeInTheDocument();
  expect(history.getAllByRole('heading', { level: 3 }).map((heading) => heading.textContent)).toEqual(['17/11/2026', '16/11/2026']);
  await userEvent.click(history.getByRole('button', { name: 'Más antiguas' }));
  expect(await history.findByRole('heading', { name: '15/11/2026' })).toBeVisible();
  expect(calls.some((call) => call.path === '/api/notifications?beforeId=41')).toBe(true);
  await userEvent.click(history.getByRole('button', { name: 'Sin leer' }));
  await userEvent.click(await history.findByRole('button', { name: 'Marcar como leída' }));
  expect(await history.findByText('No hay notificaciones sin leer.')).toBeVisible();
  expect(await screen.findByRole('button', { name: 'Notificaciones: 0 sin leer' })).toBeInTheDocument();
});

it('filters the inbox and updates the bell after personal read actions', async () => {
  const notices = ['42', '41'].map((id) => ({ id, kind: 'cashClosingDiscrepancy', businessDate: '2026-11-16',
    differenceCents: -99, readAt: null as string | null }));
  const readAt = '2026-11-16T15:00:00Z';
  const { calls } = mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([]),
    'GET /api/notifications': (call) => json({ unreadCount: notices.filter((item) => !item.readAt).length,
      items: call.path.includes('unreadOnly=true') ? notices.filter((item) => !item.readAt) : notices, nextBeforeId: null }),
    'PATCH /api/notifications/42/read': () => { notices[0]!.readAt = readAt; return empty(); },
    'PATCH /api/notifications/read-all': () => { notices.forEach((item) => { item.readAt = readAt; }); return empty(); },
  });
  window.history.pushState({}, '', '/dashboard');
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('button', { name: 'Notificaciones: 2 sin leer' }));
  const panel = within(screen.getByRole('region', { name: 'Bandeja de notificaciones' }));
  expect(panel.getAllByText(/Faltante de \$ 0,99/)).toHaveLength(2);
  await userEvent.click(panel.getByRole('button', { name: 'Sin leer' }));
  await userEvent.click((await panel.findAllByRole('button', { name: 'Marcar como leída' }))[0]!);
  expect(await screen.findByRole('button', { name: 'Notificaciones: 1 sin leer' })).toBeInTheDocument();
  expect(panel.getAllByText('Cierre de caja con diferencia')).toHaveLength(1);
  await userEvent.click(panel.getByRole('button', { name: 'Marcar todo como leído' }));
  expect(await panel.findByText('No hay notificaciones sin leer.')).toBeVisible();
  expect(screen.getByRole('button', { name: 'Notificaciones: 0 sin leer' })).toBeInTheDocument();
  expect(calls.filter((call) => call.method === 'PATCH').map((call) => [call.path, call.headers.get('X-CSRF-TOKEN')]))
    .toEqual([['/api/notifications/42/read', 'csrf-admin'], ['/api/notifications/read-all', 'csrf-admin']]);
});

it('opens personal preferences from the inbox and saves only the selected category change', async () => {
  const { calls } = mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([]),
    'GET /api/notifications': () => json({ unreadCount: 2, nextBeforeId: null, items: [{
      id: '42', kind: 'paymentVoided', businessDate: '2026-11-16', amountCents: 100099, readAt: null,
    }, {
      id: '41', kind: 'classCancelled', businessDate: '2026-11-16', className: 'Pilates',
      classStartsAt: '2026-11-17T15:00:00Z', releasedBookings: 2, readAt: null,
    }] }),
    'GET /api/notifications/preferences': () => json({ cashClosingDiscrepancy: true, paymentVoided: true }),
    'PUT /api/notifications/preferences': () => empty(),
  });
  window.history.pushState({}, '', '/dashboard');
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('button', { name: 'Notificaciones: 2 sin leer' }));
  expect(screen.getByText('Importe anulado:', { exact: false })).toHaveTextContent('$ 1.000,99');
  expect(screen.getByText(/^Pilates/)).toHaveTextContent('12:00');
  expect(screen.getByText('2 reservas liberadas')).toBeVisible();
  await userEvent.click(screen.getByRole('link', { name: 'Elegir qué me llega' }));
  expect(window.location.hash).toBe('#notification-preferences');
  const paymentVoided = await screen.findByRole('checkbox', { name: 'Pago anulado' });
  expect(paymentVoided).toBeChecked();
  const classCancelled = screen.getByRole('checkbox', { name: 'Clase cancelada' });
  expect(classCancelled).toBeChecked();
  await userEvent.click(classCancelled);
  expect(await screen.findByText('Preferencias guardadas')).toBeVisible();
  expect(classCancelled).not.toBeChecked();
  expect(paymentVoided).toBeChecked();
  expect(screen.getByRole('checkbox', { name: 'Cierre de caja con diferencia' })).toBeChecked();
  const save = calls.find((call) => call.method === 'PUT' && call.path === '/api/notifications/preferences');
  expect(save?.body).toEqual({ cashClosingDiscrepancy: true, paymentVoided: true, classCancelled: false });
  expect(save?.headers.get('X-CSRF-TOKEN')).toBe('csrf-admin');
});
