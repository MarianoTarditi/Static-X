import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { DataTable } from '@/components/ui';
import { ADMIN, ALL_PERMISSIONS, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const BUSINESS_DATE = '2026-12-03';
const row = (id: number, nombre: string, apellido: string, appAccessState: string) => ({
  id, nombre, apellido, email: `${nombre.toLowerCase()}@example.com`, activo: true, paymentStatus: 'NoPayments',
  paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState,
});
const page = (items: unknown[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, businessDate: BUSINESS_DATE });

/** Roster mock that honors `registered`: Nicolás is a ficha until `accepted.value` turns true, Julieta is a registered student. */
function segmentedApi(account = ADMIN, extra: Record<string, (call: RecordedCall) => Response> = {}) {
  const accepted = { value: false };
  const nicolas = () => row(3, 'Nicolás', 'Romero', accepted.value ? 'Active' : 'NoAccount');
  const julieta = row(1, 'Julieta', 'Paz', 'Active');
  const api = mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/permissions': () => json(ALL_PERMISSIONS),
    'GET /api/account/csrf': () => json({ token: 'csrf-token' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: account.role }]),
    'GET /api/students/roster': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      const all = [julieta, nicolas()];
      const registered = params.get('registered');
      let items = registered === null ? all : all.filter((item) => (item.appAccessState === 'Active') === (registered === 'true'));
      if (params.get('appAccessState')) items = items.filter((item) => item.appAccessState === params.get('appAccessState'));
      if (params.get('pageSize') === '1') return json({ ...page([]), totalCount: params.get('activo') === 'true' ? items.length : 0 });
      return json(page(items));
    },
    ...extra,
  });
  return { ...api, accepted };
}

const names = () => screen.getAllByRole('link', { name: /Ver la ficha de/ }).map((link) => link.getAttribute('aria-label'));

afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

describe('Fichas and Alumnos segments', () => {
  it('lists fichas without account in Fichas and registered students in Alumnos through the registered filter', async () => {
    window.history.pushState({}, '', '/fichas');
    const { calls } = segmentedApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Fichas', level: 1 })).toBeInTheDocument();
    await screen.findByText('Nicolás Romero');
    expect(names()).toEqual(['Ver la ficha de Nicolás Romero']);
    expect(calls.some((call) => call.path.includes('/students/roster') && call.path.includes('pageSize=20') && call.path.includes('registered=false'))).toBe(true);
    expect(document.title).toBe('Fichas, Static-X');

    const nav = screen.getByRole('navigation', { name: 'Navegación principal' });
    await userEvent.click(within(nav).getByRole('link', { name: 'Alumnos' }));
    expect(await screen.findByRole('heading', { name: 'Alumnos', level: 1 })).toBeInTheDocument();
    await screen.findByText('Julieta Paz');
    expect(names()).toEqual(['Ver la ficha de Julieta Paz']);
    expect(calls.some((call) => call.path.includes('pageSize=20') && call.path.includes('registered=true'))).toBe(true);
  });

  it('shows ficha columns with cuota columns plus trainer, invitation and creation date, and offers Registrar pago on a ficha', async () => {
    window.history.pushState({}, '', '/fichas');
    const { calls } = segmentedApi(ADMIN, {
      'GET /api/students/roster': (call) => {
        const params = new URL(call.path, 'https://localhost').searchParams;
        if (params.get('pageSize') === '1') return json({ ...page([]), totalCount: 2 });
        return json(page([
          { ...row(3, 'Nicolás', 'Romero', 'NoAccount'), trainerAccountId: 'trainer-a', trainerName: 'Carla Díaz', registeredOn: '2026-11-02' },
          { ...row(4, 'Ana', 'Sosa', 'PendingInvitation'), lastInvitedAt: '2026-12-01T12:00:00Z' },
        ]));
      },
    });
    render(<App session={createSession()} />);
    const table = await screen.findByRole('table', { name: 'Fichas' });
    await within(table).findByText('Nicolás Romero');
    expect(within(table).getAllByRole('columnheader').map((cell) => cell.textContent?.replace(/[↑↓]/g, '').trim()).filter(Boolean))
      .toEqual(['Ficha', 'Cuota', 'Cubierto hasta', 'Último pago', 'Entrenador', 'Estado de la invitación', 'Acciones']);
    expect(await within(table).findByText('Carla Díaz')).toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/trainers'))).toBe(false);
    expect(within(table).getByText('Sin asignar')).toBeInTheDocument();
    expect(within(table).getByText('Sin invitar')).toBeInTheDocument();
    expect(within(table).getByText('Enviada el 01/12/2026')).toBeInTheDocument();
    expect(within(table).queryByText('02/11/2026')).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.includes('/students/roster') && call.path.includes('sort=Student'))).toBe(true);

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Nicolás Romero' }));
    const items = screen.getAllByRole('menuitem').map((item) => item.textContent);
    expect(items).toContain('Invitar a la app');
    expect(items).toContain('Eliminar ficha');
    expect(items).toContain('Registrar pago');
  });

  it('shows a trainer the name of another trainer, «Vos» for its own fichas, and «Ver rutina» when a routine exists', async () => {
    window.history.pushState({}, '', '/fichas');
    const { calls } = segmentedApi(TRAINER, {
      'GET /api/students/roster': (call) => {
        const params = new URL(call.path, 'https://localhost').searchParams;
        if (params.get('pageSize') === '1') return json({ ...page([]), totalCount: 2 });
        return json(page([
          { ...row(3, 'Nicolás', 'Romero', 'NoAccount'), trainerAccountId: 'trainer-a', trainerName: 'Carla Díaz', hasRoutine: true },
          { ...row(4, 'Ana', 'Sosa', 'NoAccount'), trainerAccountId: TRAINER.id, trainerName: 'Diego Ruiz', hasRoutine: false },
        ]));
      },
    });
    render(<App session={createSession()} />);
    const table = await screen.findByRole('table', { name: 'Fichas' });
    expect(await within(table).findByText('Carla Díaz')).toBeInTheDocument();
    expect(within(table).getByText('Vos')).toBeInTheDocument();
    expect(within(within(table).getByRole('row', { name: /Ana Sosa/ })).getByText('Sin rutina')).toBeInTheDocument();
    expect(within(within(table).getByRole('row', { name: /Nicolás Romero/ })).queryByText('Sin rutina')).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/trainers'))).toBe(false);

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Nicolás Romero' }));
    let items = screen.getAllByRole('menuitem').map((item) => item.textContent);
    expect(items).toEqual(expect.arrayContaining(['Ver rutina', 'Nueva rutina']));
    await userEvent.keyboard('{Escape}');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Ana Sosa' }));
    items = screen.getAllByRole('menuitem').map((item) => item.textContent);
    expect(items).toContain('Nueva rutina');
    expect(items).not.toContain('Ver rutina');
  });

  it.each([['/fichas', 'registered=false'], ['/students', 'registered=true']])('filters %s by «Sin rutina» through the URL and the routine query', async (path, segment) => {
    window.history.pushState({}, '', path);
    const { calls } = segmentedApi(TRAINER);
    render(<App session={createSession()} />);
    await screen.findAllByRole('link', { name: /Ver la ficha de/ });
    await userEvent.click(screen.getByRole('button', { name: /Rutina: Todas/ }));
    expect(screen.getAllByRole('menuitemradio').map((item) => item.textContent)).toEqual(['Todas', 'Con rutina', 'Sin rutina']);
    await userEvent.click(screen.getByRole('menuitemradio', { name: 'Sin rutina' }));
    await waitFor(() => expect(window.location.search).toContain('rutina=sin'));
    await waitFor(() => expect(calls.some((call) => call.path.includes('routine=none') && call.path.includes(segment) && call.path.includes('pageSize=20'))).toBe(true));
    expect(screen.getByRole('button', { name: /Rutina: Sin rutina/ })).toBeInTheDocument();
  });

  it('offers only the system states of each segment', async () => {
    window.history.pushState({}, '', '/fichas');
    segmentedApi();
    render(<App session={createSession()} />);
    await screen.findByText('Nicolás Romero');
    await userEvent.click(screen.getByRole('button', { name: /Sistema: Todas/ }));
    expect(screen.getAllByRole('menuitemradio').map((item) => item.textContent))
      .toEqual(['Todas', 'Sin cuenta', 'Invitación enviada', 'Invitación vencida']);
  });

  it('moves the same ficha to Alumnos once its account is registered, keeping its record link', async () => {
    window.history.pushState({}, '', '/fichas');
    const { accepted } = segmentedApi();
    const { unmount } = render(<App session={createSession()} />);
    expect(await screen.findByRole('link', { name: 'Ver la ficha de Nicolás Romero' })).toHaveAttribute('href', '/students/3');
    unmount();

    accepted.value = true;
    window.history.pushState({}, '', '/fichas');
    const second = render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'No hay fichas sin cuenta' })).toBeInTheDocument();
    second.unmount();

    window.history.pushState({}, '', '/students');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('link', { name: 'Ver la ficha de Nicolás Romero' })).toHaveAttribute('href', '/students/3');
    expect(names()).toEqual(['Ver la ficha de Julieta Paz', 'Ver la ficha de Nicolás Romero']);
  });

  it('shows «Invitar usuario» in both segments and «Nueva ficha» only in Fichas', async () => {
    window.history.pushState({}, '', '/students');
    segmentedApi();
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    expect(screen.getByRole('button', { name: 'Invitar usuario' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Nueva ficha' })).not.toBeInTheDocument();
    await userEvent.click(within(screen.getByRole('navigation', { name: 'Navegación principal' })).getByRole('link', { name: 'Fichas' }));
    await screen.findByText('Nicolás Romero');
    expect(screen.getByRole('button', { name: 'Invitar usuario' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Nueva ficha' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    expect(within(dialog).getByRole('button', { name: 'Entrenador' })).toBeInTheDocument();
  });

  it('opens the invite dialog from a Fichas row with that ficha preselected (GymAdmin)', async () => {
    window.history.pushState({}, '', '/fichas');
    segmentedApi();
    render(<App session={createSession()} />);
    await screen.findByText('Nicolás Romero');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Nicolás Romero' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Invitar a la app' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar usuario' });
    expect(within(dialog).getByRole('searchbox', { name: 'Buscar fichas' })).toHaveValue('Nicolás Romero');
    expect(await within(dialog).findByRole('checkbox', { name: /Nicolás Romero/ })).toBeChecked();
    expect(within(dialog).getByRole('button', { name: 'Revisar invitaciones (1)' })).toBeEnabled();
  });

  it('lets a trainer send the invitation of a preselected Fichas row in one step', async () => {
    window.history.pushState({}, '', '/fichas');
    const { calls } = segmentedApi(TRAINER, { 'POST /api/accounts/invitations': () => json({ accountId: 'acc-new' }) });
    render(<App session={createSession()} />);
    await screen.findByText('Nicolás Romero');
    expect(screen.queryByRole('button', { name: 'Nueva ficha' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Nicolás Romero' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Invitar a la app' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar alumno' });
    expect(await within(dialog).findByRole('radio', { name: /Nicolás Romero/ })).toBeChecked();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar invitación' }));
    expect(await screen.findByText('Le enviamos la invitación al alumno.')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'POST')!.body).toMatchObject({ role: 3, studentId: 3 });
  });

  it('orders Alumnos, Fichas and Entrenadores in the sidebar', async () => {
    const { NAV_SECTIONS } = await import('@/components/layout/nav');
    const items = NAV_SECTIONS.flatMap((section) => section.items).map((item) => item.to);
    expect(items.indexOf('/students')).toBeLessThan(items.indexOf('/fichas'));
    expect(items.indexOf('/fichas')).toBeLessThan(items.indexOf('/entrenadores'));
  });
});

describe('EntrenadoresScreen', () => {
  const TRAINERS = [
    { accountId: 'acc-carla', email: 'CARLA@GMAIL.COM', firstName: 'Carla', lastName: 'Ruiz', isEnabled: true, emailConfirmed: true, activatedAt: '2026-11-02T12:00:00Z', assignedStudentCount: 7, isAccepted: true, isBlocked: false },
    { accountId: 'acc-sergio', email: 'sergio@gmail.com', firstName: 'Sergio', lastName: 'Díaz', isEnabled: false, emailConfirmed: true, isAccepted: false, isBlocked: false, assignedStudentCount: 0 },
    { accountId: 'acc-ana', email: 'ana@gmail.com', firstName: '', lastName: '', isEnabled: false, emailConfirmed: true },
  ];
  const INVITATION = { accountId: 'acc-sergio', email: 'SERGIO@GMAIL.COM', role: 2, status: 'Pending',
    queuedAt: '2026-12-01T12:00:00Z', expiresAt: '2026-12-08T12:00:00Z', nextResendAt: '2026-12-01T13:00:00Z' };
  const trainersApi = (extra: Record<string, (call: RecordedCall) => Response> = {}) => mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/trainers': () => json({ items: TRAINERS, page: 1, pageSize: 100, totalCount: TRAINERS.length }),
    'GET /api/accounts/invitations': () => json({ items: [INVITATION], totalCount: 1 }),
    ...extra,
  });

  it('lists trainers with first and last name, state and per-row actions', async () => {
    window.history.pushState({}, '', '/entrenadores');
    trainersApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Entrenadores', level: 1 })).toBeInTheDocument();
    const carla = await screen.findByRole('row', { name: /Carla Ruiz/ });
    expect(within(carla).getByText('carla@gmail.com')).toBeInTheDocument();
    expect(within(carla).getByText('Activo')).toBeInTheDocument();
    expect(within(carla).getByText('7')).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Fecha de registro' })).toBeInTheDocument();
    expect(within(carla).getAllByText('02/11/2026').length).toBeGreaterThan(0);
    expect(within(screen.getByRole('row', { name: /Sergio Díaz/ })).getByText('Invitación pendiente')).toBeInTheDocument();
    expect(within(screen.getByRole('row', { name: /ana@gmail.com/ })).getByText('Suspendido')).toBeInTheDocument();
    await userEvent.click(within(screen.getByRole('row', { name: /Sergio Díaz/ })).getByRole('button', { name: 'Más acciones para Sergio Díaz' }));
    expect(within(screen.getByRole('menu')).getAllByRole('menuitem').map((item) => item.textContent))
      .toEqual(['Ver alumnos asignados', 'Reenviar invitación', 'Cancelar invitación']);
    expect(screen.queryByRole('menuitem', { name: 'Editar nombre' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Invitar usuario' })).toBeInTheDocument();
  });

  it('filters by state and deactivates a trainer after confirmation', async () => {
    window.history.pushState({}, '', '/entrenadores');
    const { calls } = trainersApi({ 'PATCH /api/trainers/acc-carla/deactivate': () => empty(204) });
    render(<App session={createSession()} />);
    await screen.findByRole('row', { name: /Carla Ruiz/ });
    await userEvent.click(within(screen.getByRole('group', { name: 'Estado de la cuenta' })).getByRole('button', { name: /^Desactivados/ }));
    await waitFor(() => expect(screen.queryByRole('row', { name: /Carla Ruiz/ })).not.toBeInTheDocument());
    await userEvent.click(within(screen.getByRole('group', { name: 'Estado de la cuenta' })).getByRole('button', { name: /^Todos/ }));
    await userEvent.click(within(await screen.findByRole('row', { name: /Carla Ruiz/ })).getByRole('button', { name: 'Más acciones para Carla Ruiz' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Desactivar acceso' }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.click(within(dialog).getAllByRole('button').at(-1)!);
    await waitFor(() => expect(calls.some((call) => call.method === 'PATCH' && call.path === '/api/trainers/acc-carla/deactivate')).toBe(true));
  });
});

describe('DataTable', () => {
  type Item = { id: number; name: string };
  const columns = [{ key: 'name', header: 'Nombre', cell: (item: Item) => item.name }];

  it('renders a busy skeleton while loading and the empty state for an empty page', () => {
    const { rerender } = render(<MemoryRouter><DataTable label="Prueba" columns={columns} rows={undefined} rowKey={(item: Item) => item.id}
      empty={<p>Sin datos</p>} /></MemoryRouter>);
    expect(screen.getByRole('table', { name: 'Prueba' }).querySelector('tbody')).toHaveAttribute('aria-busy', 'true');
    rerender(<MemoryRouter><DataTable label="Prueba" columns={columns} rows={[]} rowKey={(item: Item) => item.id} empty={<p>Sin datos</p>} /></MemoryRouter>);
    expect(screen.getByText('Sin datos')).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('opens row actions from the button, right click and Shift+F10, selects rows and paginates', async () => {
    const onSelect = vi.fn();
    const onToggle = vi.fn();
    const onPageChange = vi.fn();
    render(<MemoryRouter><DataTable label="Prueba" columns={columns} rows={[{ id: 1, name: 'Uno' }, { id: 2, name: 'Dos' }]} rowKey={(item: Item) => item.id}
      rowActions={(item: Item) => [{ label: `Abrir ${item.name}`, onSelect }]} actionsLabel={(item: Item) => `Acciones de ${item.name}`}
      selection={{ isSelected: () => false, onToggle, onTogglePage: vi.fn(), pageLabel: 'Todas', rowLabel: (item: Item) => `Elegir ${item.name}` }}
      pagination={{ page: 1, pageSize: 2, totalCount: 3, noun: 'filas', onPageChange }} /></MemoryRouter>);
    await userEvent.click(screen.getByRole('button', { name: 'Acciones de Uno' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Abrir Uno' }));
    expect(onSelect).toHaveBeenCalledTimes(1);

    expect(fireEvent.contextMenu(screen.getByText('Dos'), { clientX: 10, clientY: 10 })).toBe(false);
    expect(await screen.findByRole('menu', { name: 'Acciones de Dos' })).toBeInTheDocument();
    await userEvent.keyboard('{Escape}');

    const first = screen.getByRole('row', { name: /Uno/ });
    first.focus();
    await userEvent.keyboard('{Shift>}{F10}{/Shift}');
    expect(await screen.findByRole('menu', { name: 'Acciones de Uno' })).toBeInTheDocument();
    await userEvent.keyboard('{Escape}');

    await userEvent.click(screen.getByRole('checkbox', { name: 'Elegir Dos' }));
    expect(onToggle).toHaveBeenCalledWith({ id: 2, name: 'Dos' });
    expect(screen.getByText(/Mostrando 1–2 de 3 filas/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Página siguiente' }));
    expect(onPageChange).toHaveBeenCalledWith(2);
  });
});
