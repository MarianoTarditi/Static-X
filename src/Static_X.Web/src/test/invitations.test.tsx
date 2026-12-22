import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINERS = [
  { accountId: 'acc-carla', email: 'CARLA@GMAIL.COM', isEnabled: true, emailConfirmed: true },
  { accountId: 'acc-sergio', email: 'sergio@gmail.com', isEnabled: true, emailConfirmed: false },
];
const INVITATIONS = [{
  accountId: 'acc-sergio', email: 'SERGIO@GMAIL.COM', role: 2, status: 'Pending',
  queuedAt: '2026-12-01T12:00:00Z', expiresAt: '2026-12-08T12:00:00Z', nextResendAt: '2026-12-01T13:00:00Z',
}];

function trainersApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/trainers': () => json({ items: TRAINERS, page: 1, pageSize: 20, totalCount: 2 }),
    'GET /api/students/roster': () => json({ items: [], page: 1, pageSize: 100, totalCount: 0, businessDate: '2026-12-03' }),
    'GET /api/accounts/invitations': (call) => {
      const items = new URL(call.path, 'https://localhost').searchParams.get('role') === '2' ? INVITATIONS : [];
      return json({ items, totalCount: items.length });
    },
    ...extra,
  });
}

/** Chooses a role in the segmented toolbar filter («Todos N · Alumnos N · Entrenadores N»). */
async function pickRole(option: string) {
  await userEvent.click(within(screen.getByRole('group', { name: 'Filtrar por rol' })).getByRole('button', { name: new RegExp(`^${option} \\d+$`) }));
}

beforeEach(() => { window.history.pushState({}, '', '/invitaciones'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('InvitationsScreen trainer management', () => {
  it('never leaves the «Fecha» column empty: activation, last send, revocation and ficha registration', async () => {
    const roster = (id: number, nombre: string, appAccessState: string, dates: Record<string, string | null>) => ({
      id, nombre, apellido: 'Paz', email: `${nombre.toLowerCase()}@example.com`, activo: true, paymentStatus: 'NoPayments', paidThrough: null,
      lastPaidOn: null, lastPaymentMethod: null, appAccessState, accessActivatedAt: null, lastInvitedAt: null, registeredOn: null, ...dates,
    });
    trainersApi({
      'GET /api/trainers': () => json({ items: [
        { ...TRAINERS[0], activatedAt: '2026-11-20T15:00:00Z', lastInvitedAt: '2026-11-19T15:00:00Z' },
        { ...TRAINERS[1], activatedAt: null, lastInvitedAt: '2026-12-01T12:00:00Z' },
        { accountId: 'acc-rev', email: 'rev@gmail.com', isEnabled: true, emailConfirmed: false, activatedAt: null, lastInvitedAt: '2026-11-02T12:00:00Z' },
      ], page: 1, pageSize: 20, totalCount: 3 }),
      'GET /api/accounts/invitations': (call) => {
        const items = new URL(call.path, 'https://localhost').searchParams.get('role') === '2' ? [...INVITATIONS, {
          accountId: 'acc-rev', email: 'rev@gmail.com', role: 2, status: 'Cancelled', queuedAt: '2026-11-02T12:00:00Z',
          expiresAt: '2026-11-09T12:00:00Z', nextResendAt: '2026-11-02T13:00:00Z', revokedAt: '2026-11-05T12:00:00Z',
        }] : [];
        return json({ items, totalCount: items.length });
      },
      'GET /api/students/roster': () => json({ items: [
        roster(41, 'Lucia', 'Active', { accessActivatedAt: '2026-10-10T12:00:00Z', lastInvitedAt: '2026-10-09T12:00:00Z', registeredOn: '2026-10-01' }),
        roster(42, 'Mora', 'PendingInvitation', { lastInvitedAt: '2026-11-11T12:00:00Z', registeredOn: '2026-10-02' }),
        roster(43, 'Nico', 'NoAccount', { registeredOn: '2026-10-03' }),
        roster(44, 'Ines', 'InvitationExpired', { lastInvitedAt: '2026-11-12T12:00:00Z', registeredOn: '2026-10-04' }),
        roster(45, 'Teo', 'AccessSuspended', { accessActivatedAt: '2026-10-15T12:00:00Z', registeredOn: '2026-10-05' }),
        { ...roster(46, 'Vera', 'InactiveFicha', { registeredOn: '2026-10-06' }), activo: false },
      ], page: 1, pageSize: 100, totalCount: 6, businessDate: '2026-12-03' }),
    });
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    await within(main).findByRole('button', { name: 'Página siguiente' });
    expect(within(main).getByRole('columnheader', { name: 'Fecha' })).toBeInTheDocument();
    // Six rows per page: collect each row's date and status across every page before asserting.
    const EMAILS = ['carla@gmail.com', 'sergio@gmail.com', 'rev@gmail.com', 'lucia@example.com', 'mora@example.com', 'nico@example.com', 'ines@example.com', 'teo@example.com', 'vera@example.com'];
    const dates = new Map<string, string | null>();
    const statuses = new Map<string, string | null>();
    for (;;) {
      for (const row of within(main).getAllByRole('row').slice(1)) {
        const email = EMAILS.find((candidate) => row.textContent?.includes(candidate));
        if (!email) continue;
        dates.set(email, row.querySelector('[title*=":"]')?.getAttribute('title') ?? null);
        statuses.set(email, row.querySelector('.sx-access')?.textContent ?? null);
      }
      const next = within(main).getByRole('button', { name: 'Página siguiente' });
      if ((next as HTMLButtonElement).disabled) break;
      await userEvent.click(next);
    }
    const dateOf = (text: string) => dates.get(text);
    expect(dateOf('carla@gmail.com')).toBe('Activada: 20/11/2026');
    expect(dateOf('sergio@gmail.com')).toBe('Último envío: 01/12/2026');
    expect(dateOf('rev@gmail.com')).toBe('Revocada: 05/11/2026');
    expect(dateOf('lucia@example.com')).toBe('Activada: 10/10/2026');
    expect(dateOf('mora@example.com')).toBe('Último envío: 11/11/2026');
    expect(dateOf('nico@example.com')).toBe('Alta de la ficha: 03/10/2026');
    expect(dateOf('ines@example.com')).toBe('Último envío: 12/11/2026');
    expect(dateOf('teo@example.com')).toBe('Activada: 15/10/2026');
    expect(dateOf('vera@example.com')).toBe('Alta de la ficha: 06/10/2026');
    const statusOf = (text: string) => statuses.get(text);
    expect(statusOf('ines@example.com')).toBe('Vencida');
    expect(statusOf('teo@example.com')).toBe('Dado de baja');
    expect(statusOf('vera@example.com')).toBe('Ficha inactiva');
  });

  it('shows the deactivation date for disabled trainers, falling back to activation when unknown', async () => {
    trainersApi({
      'GET /api/trainers': () => json({ items: [
        { accountId: 'acc-off', email: 'off@gmail.com', isEnabled: false, emailConfirmed: true, activatedAt: '2026-11-20T15:00:00Z', lastInvitedAt: null, deactivatedAt: '2026-12-02T15:00:00Z' },
        { accountId: 'acc-old', email: 'old@gmail.com', isEnabled: false, emailConfirmed: true, activatedAt: '2026-11-21T15:00:00Z', lastInvitedAt: null, deactivatedAt: null },
      ], page: 1, pageSize: 20, totalCount: 2 }),
      'GET /api/accounts/invitations': () => json({ items: [], totalCount: 0 }),
    });
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    await within(main).findByText('off@gmail.com');
    const dateOf = (text: string) => within(within(main).getByText(text).closest('tr')!).getByTitle(/:/).getAttribute('title');
    expect(dateOf('off@gmail.com')).toBe('Desactivado: 02/12/2026');
    expect(dateOf('old@gmail.com')).toBe('Activada: 21/11/2026');
  });

  it('lists trainers with their app state and the pending Trainer invitations', async () => {
    const { calls } = trainersApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    expect(await within(main).findByText('carla@gmail.com')).toBeInTheDocument();
    expect(within(main).getByText('Activa')).toBeInTheDocument();
    expect(within(main).getByText('Pendiente')).toBeInTheDocument();
    await userEvent.click(await within(main).findByRole('button', { name: 'Más acciones para sergio@gmail.com' }));
    expect(screen.getByRole('menuitem', { name: 'Reenviar invitación' })).toBeEnabled();
    expect(screen.queryByRole('menuitem', { name: 'Editar nombre' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/accounts/invitations?role=2&offset=0&pageSize=100')).toBe(true);
    expect(document.title).toBe('Invitaciones, Static-X');
  });

  it('deactivates access only after confirmation and offers undo', async () => {
    const { calls } = trainersApi({
      'PATCH /api/trainers/acc-carla/deactivate': () => empty(204),
      'PATCH /api/trainers/acc-carla/reactivate': () => empty(204),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Más acciones para carla@gmail.com' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Desactivar acceso' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Desactivar el acceso de carla@gmail.com?' });
    expect(calls.some((call) => call.method === 'PATCH')).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Desactivar acceso' }));
    expect(await screen.findByText('Acceso desactivado')).toBeInTheDocument();
    const patch = calls.find((call) => call.method === 'PATCH')!;
    expect(patch.path).toBe('/api/trainers/acc-carla/deactivate');
    expect(patch.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    await userEvent.click(screen.getByRole('button', { name: 'Deshacer' }));
    expect(await screen.findByText('Acceso reactivado')).toBeInTheDocument();
  });

  it('opens the same trainer ⋮ menu with right click on the row', async () => {
    trainersApi();
    render(<App session={createSession()} />);
    const items = (menu: HTMLElement) => within(menu).getAllByRole('menuitem').map((item) => [item.textContent, (item as HTMLButtonElement).disabled]);
    const trigger = await screen.findByRole('button', { name: 'Más acciones para carla@gmail.com' });
    await userEvent.click(trigger);
    const expected = items(screen.getByRole('menu'));
    await userEvent.keyboard('{Escape}');
    const row = trigger.closest('tr')!;
    expect(fireEvent.contextMenu(row.cells[1]!, { clientX: 50, clientY: 50 })).toBe(false);
    expect(items(await screen.findByRole('menu', { name: 'Más acciones para carla@gmail.com' }))).toEqual(expected);
  });

  it('invites a trainer with required first name, last name and email through «Invitar usuario»', async () => {
    const { calls } = trainersApi({ 'POST /api/accounts/invitations': () => json({ accountId: 'acc-new' }) });
    render(<App session={createSession()} />);
    expect(screen.queryByRole('button', { name: 'Invitar entrenador' })).not.toBeInTheDocument();
    await userEvent.click(await screen.findByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    await userEvent.click(within(within(dialog).getByRole('group', { name: 'Tipo de usuario' })).getByRole('button', { name: 'Entrenador' }));
    await userEvent.type(within(dialog).getByLabelText('Mail'), 'nuevo');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar invitación' }));
    expect(within(dialog).getByText('Ingresá un mail válido. Por ejemplo: carla@gmail.com')).toBeInTheDocument();
    expect(within(dialog).getByText('Ingresá el nombre.')).toBeInTheDocument();
    expect(within(dialog).getByText('Ingresá el apellido.')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'POST')).toBe(false);
    await userEvent.type(within(dialog).getByLabelText('Mail'), '@gmail.com');
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Laura');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Gómez');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar invitación' }));
    expect(await screen.findByText('Invitación enviada', { selector: 'strong' })).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/accounts/invitations')!;
    expect(post.body).toMatchObject({ email: 'nuevo@gmail.com', role: 2, firstName: 'Laura', lastName: 'Gómez' });
    expect((post.body as { key: string }).key.length).toBeGreaterThan(0);
  });

  it('keeps the typed email when switching between Alumno and Entrenador', async () => {
    trainersApi();
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Mail nuevo' }));
    await userEvent.type(within(dialog).getByLabelText('Mail'), 'keep@gmail.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Entrenador' }));
    expect(within(dialog).getByLabelText('Mail')).toHaveValue('keep@gmail.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Alumno' }));
    expect(within(dialog).getByLabelText('Mail')).toHaveValue('keep@gmail.com');
  });

  it('creates a ficha and its invitation from a new email with first and last name', async () => {
    const { calls } = trainersApi({ 'POST /api/accounts/invitations': () => json({ accountId: 'acc-student' }) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Mail nuevo' }));
    await userEvent.type(within(dialog).getByLabelText('Mail'), 'ana@gmail.com');
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Ana');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Paz');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha e invitar' }));
    expect(within(dialog).getByText('Ingresá el DNI.')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'POST' && call.path === '/api/accounts/invitations')).toBe(false);
    await userEvent.type(within(dialog).getByLabelText('DNI'), '30123456');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha e invitar' }));
    expect(await screen.findByText('Invitación enviada', { selector: 'strong' })).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/accounts/invitations')!;
    expect(post.body).toMatchObject({ email: 'ana@gmail.com', role: 3, firstName: 'Ana', lastName: 'Paz', dni: '30123456' });
    expect(post.body).not.toHaveProperty('studentId');
  });

  it('warns when the new email already has a ficha and offers to use it instead', async () => {
    const { calls } = trainersApi({
      'GET /api/students/lookup': (call) => (new URL(call.path, 'https://localhost').searchParams.get('email') === 'ana@gmail.com'
        ? json({ id: 44, firstName: 'Ana', lastName: 'Paz', isActive: true, appAccessState: 'NoAccount' }) : json({ status: 404 }, 404)),
      'POST /api/accounts/invitations/students/bulk/preview': () => json({ previewToken: 'token', rows: [] }),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Mail nuevo' }));
    await userEvent.type(within(dialog).getByLabelText('Mail'), ' ANA@gmail.com');
    expect(await within(dialog).findByText(/Ya hay una ficha con ese mail/)).toBeInTheDocument();
    expect(within(dialog).getByText('Ana Paz')).toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/students/roster') && call.path.includes('ana%40gmail.com'))).toBe(false);
    expect(within(dialog).getByRole('button', { name: 'Crear ficha e invitar' })).toBeDisabled();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Usar esa ficha' }));
    expect(await screen.findByRole('dialog', { name: 'Invitar a la app' })).toBeInTheDocument();
    await waitFor(() => expect(calls.find((call) => call.path === '/api/accounts/invitations/students/bulk/preview')?.body).toMatchObject({ studentIds: [44] }));
    expect(calls.some((call) => call.method === 'POST' && call.path === '/api/accounts/invitations')).toBe(false);
  });

  it('shows the trainer name with the email in the list', async () => {
    trainersApi({ 'GET /api/trainers': () => json({ items: [{ ...TRAINERS[0], firstName: 'Carla', lastName: 'Ruiz' }], page: 1, pageSize: 20, totalCount: 1 }) });
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    expect(await within(main).findByText('Carla Ruiz')).toBeInTheDocument();
    expect(within(main).getByText('carla@gmail.com')).toBeInTheDocument();
  });

  it('filters roles and revokes only a pending invitation after confirmation', async () => {
    const { calls } = trainersApi({ 'POST /api/accounts/invitations/acc-sergio/cancel': () => empty(204) });
    render(<App session={createSession()} />);
    await screen.findByText('sergio@gmail.com');
    expect(screen.getByRole('button', { name: /^Todos \d+$/ })).toHaveAttribute('aria-pressed', 'true');
    await pickRole('Alumnos');
    expect(window.location.search).toContain('filtro=alumnos');
    expect(screen.queryByRole('button', { name: 'Más acciones para sergio@gmail.com' })).not.toBeInTheDocument();
    await pickRole('Entrenadores');
    await userEvent.click(await screen.findByRole('button', { name: 'Más acciones para sergio@gmail.com' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Revocar invitación' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Revocar la invitación de sergio@gmail.com?' });
    expect(calls.some((call) => call.path.includes('/cancel'))).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Revocar invitación' }));
    expect(await screen.findByText('Invitación revocada', { selector: 'strong' })).toBeInTheDocument();
    const post = calls.find((call) => call.path === '/api/accounts/invitations/acc-sergio/cancel?role=2');
    expect(post?.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('sends a new invitation for a revoked row through the resend endpoint', async () => {
    const revoked = [{ ...INVITATIONS[0], status: 'Cancelled', nextResendAt: '2026-01-01T00:00:00Z' }];
    const { calls } = trainersApi({
      'GET /api/accounts/invitations': (call) => {
        const items = new URL(call.path, 'https://localhost').searchParams.get('role') === '2' ? revoked : [];
        return json({ items, totalCount: items.length });
      },
      'POST /api/accounts/invitations/acc-sergio/resend': () => empty(204),
    });
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    expect(await within(main).findByText('Revocada')).toBeInTheDocument();
    await userEvent.click(within(main).getByRole('button', { name: 'Más acciones para sergio@gmail.com' }));
    expect(screen.queryByRole('menuitem', { name: 'Reenviar invitación' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Enviar invitación' }));
    expect(await screen.findByText('Invitación enviada', { selector: 'strong' })).toBeInTheDocument();
    const post = calls.find((call) => call.path === '/api/accounts/invitations/acc-sergio/resend?role=2');
    expect(post?.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para sergio@gmail.com' }));
    expect(screen.queryByRole('menuitem', { name: 'Revocar invitación' })).not.toBeInTheDocument();
  });

  it('selects an existing student ficha and opens the protected invitation preview', async () => {
    const { calls } = trainersApi({
      'GET /api/students/roster': () => json({ items: [{ id: 31, nombre: 'Ana', apellido: 'Paz', email: 'ANA@EXAMPLE.COM', activo: true,
        paymentStatus: 'NoPayments', paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState: 'NoAccount' }],
      page: 1, pageSize: 20, totalCount: 1, businessDate: '2026-12-03' }),
      'POST /api/accounts/invitations/students/bulk/preview': () => json({ previewToken: 'token', rows: [] }),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Invitar usuario' }));
    const selector = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    await userEvent.click(await within(selector).findByRole('checkbox'));
    await userEvent.click(within(selector).getByRole('button', { name: 'Revisar invitaciones (1)' }));
    expect(await screen.findByRole('dialog', { name: 'Invitar a la app' })).toBeInTheDocument();
    expect(calls.some((call) => call.path.includes('appAccessState=NoAccount') && call.path.includes('activo=true'))).toBe(true);
    await waitFor(() => expect(calls.find((call) => call.path === '/api/accounts/invitations/students/bulk/preview')?.body).toMatchObject({ studentIds: [31] }));
  });

  it('keeps the requested navigation order without reminders', async () => {
    trainersApi();
    render(<App session={createSession()} />);
    const nav = await screen.findByRole('navigation', { name: 'Navegación principal' });
    expect([...nav.querySelectorAll('.sx-sidebar-section, .sx-nav-item')].map((node) => node.textContent?.trim())).toEqual([
      'Paneles', 'Panel', 'Reportes', 'Auditoría', 'Gestión', 'Fichas', 'Alumnos', 'Entrenadores', 'Invitaciones', 'Usuarios y permisos', 'Cobros',
      'Recepción', 'Check-in', 'Cuenta', 'Configuración', 'Mi cuenta',
    ]);
    expect(within(nav).getByRole('link', { name: 'Entrenadores' })).toHaveAttribute('href', '/entrenadores');
    expect(within(nav).queryByRole('link', { name: 'Recordatorios' })).not.toBeInTheDocument();
  });
});

describe('InvitationsScreen row selection', () => {
  it('selects one row, selects the page and clears the selection when the filter changes', async () => {
    trainersApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    await userEvent.click(await within(main).findByRole('checkbox', { name: 'Seleccionar carla@gmail.com' }));
    expect(within(main).getByText('1 cuenta seleccionada')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/invitaciones');
    await userEvent.click(within(main).getByRole('checkbox', { name: 'Seleccionar todas las cuentas de esta página' }));
    expect(within(main).getByText('2 cuentas seleccionadas')).toBeInTheDocument();
    expect(within(main).getByRole('checkbox', { name: 'Seleccionar sergio@gmail.com' })).toBeChecked();
    await pickRole('Entrenadores');
    await waitFor(() => expect(within(main).queryByRole('region', { name: 'Cuentas seleccionadas' })).not.toBeInTheDocument());
    expect(within(main).getByRole('checkbox', { name: 'Seleccionar carla@gmail.com' })).not.toBeChecked();
  });
});
