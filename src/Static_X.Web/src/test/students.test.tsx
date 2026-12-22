import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { FeeStatus } from '@/components/ui';
import { parseRosterPage, rosterPath } from '@/features/students/api';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, ALL_PERMISSIONS, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const BUSINESS_DATE = '2026-12-03';

const ROWS = [
  {
    id: 1, nombre: 'Julieta', apellido: 'Paz', email: 'JULIPAZ@GMAIL.COM', activo: true, paymentStatus: 'Expired',
    paidThrough: '2026-11-28', lastPaidOn: '2026-10-29', lastPaymentMethod: 'Transfer', appAccessState: 'Active',
  },
  {
    id: 2, nombre: 'Bruno', apellido: 'Ledesma', email: 'bruno@hotmail.com', activo: true, paymentStatus: 'ExpiringSoon',
    paidThrough: '2026-12-05', lastPaidOn: '2026-11-05', lastPaymentMethod: 'Cash', appAccessState: 'PendingInvitation',
  },
  {
    id: 3, nombre: 'Nicolás', apellido: 'Romero', email: 'nico.romero@gmail.com', activo: true, paymentStatus: 'NoPayments',
    paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState: 'NoAccount',
  },
];

const page = (items: unknown[], totalCount = items.length) => ({ items, page: 1, pageSize: 20, totalCount, businessDate: BUSINESS_DATE });

function rosterHandler(rows: Array<{ nombre: string; apellido: string }> = ROWS) {
  return (call: RecordedCall) => {
    const params = new URL(call.path, 'https://localhost').searchParams;
    if (params.get('pageSize') === '1') return json(page([], params.get('activo') === 'true' || params.get('appAccessState') === 'Active' ? 214 : 23));
    const search = params.get('search')?.toLowerCase();
    const items = search ? rows.filter((row) => `${row.nombre} ${row.apellido}`.toLowerCase().includes(search)) : rows;
    return json(page(items));
  };
}

function studentsApi(extra: Record<string, (call: RecordedCall) => Response> = {}, account = ADMIN) {
  return mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/permissions': () => json(ALL_PERMISSIONS),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: account.role }]),
    'GET /api/students/roster': rosterHandler(),
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', '/students'); });
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

describe('roster contract', () => {
  it('builds the English query contract with single-value state filters', () => {
    expect(rosterPath({ page: 2, search: ' ana ', filter: 'inactive' })).toBe('/students/roster?page=2&pageSize=20&search=ana&activo=false');
    expect(rosterPath({ page: 1, filter: 'all', paymentStatus: FeeStatus.Expired, appAccess: 'PendingInvitation' }))
      .toBe('/students/roster?page=1&pageSize=20&paymentStatus=Expired&appAccessState=PendingInvitation');
    expect(rosterPath({ page: 1, filter: 'all', sort: 'LastPayment', descending: true }))
      .toBe('/students/roster?page=1&pageSize=20&sort=LastPayment&descending=true');
    expect(rosterPath({ page: 1, filter: 'all', routine: 'none' })).toBe('/students/roster?page=1&pageSize=20&routine=none');
  });

  it('parses enum names and rejects unknown values', () => {
    const parsed = parseRosterPage(page(ROWS));
    expect(parsed.items[0]).toMatchObject({ paymentStatus: FeeStatus.Expired, lastPaymentMethod: 2, appAccessState: 'Active' });
    expect(() => parseRosterPage(page([{ ...ROWS[0], paymentStatus: 3 }]))).toThrow();
    expect(() => parseRosterPage(page([{ ...ROWS[0], appAccessState: 'Invited' }]))).toThrow();
    for (const state of ['InactiveFicha', 'AccessSuspended', 'InvitationExpired'] as const)
      expect(parseRosterPage(page([{ ...ROWS[0], appAccessState: state }])).items[0]?.appAccessState).toBe(state);
    expect(() => parseRosterPage(page([{ ...ROWS[0], appAccessState: 'Unavailable' }]))).toThrow();
  });
});

describe('StudentsScreen', () => {
  it('lists the roster with cuota, coverage, last payment and app columns', async () => {
    studentsApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('link', { name: 'Ver la ficha de Julieta Paz' })).toHaveAttribute('href', '/students/1');
    expect(screen.getByText('julipaz@gmail.com')).toBeInTheDocument();
    expect(await screen.findByText('214 alumnos registrados activos y 23 dados de baja en Fénix Training Club.')).toBeInTheDocument();
    const julieta = screen.getByRole('row', { name: /Julieta Paz/ });
    expect(within(julieta).getByText('Vencida')).toBeInTheDocument();
    expect(within(julieta).getByText('28/11/2026')).toBeInTheDocument();
    expect(within(julieta).getByText('Transferencia')).toBeInTheDocument();
    expect(within(julieta).getByText('Activa')).toBeInTheDocument();
    expect(within(screen.getByRole('row', { name: /Bruno Ledesma/ })).getByText('Invitación enviada')).toBeInTheDocument();
    const nicolas = screen.getByRole('row', { name: /Nicolás Romero/ });
    expect(within(nicolas).getByText('Sin pagos')).toBeInTheDocument();
    expect(within(nicolas).getByText('Nunca')).toBeInTheDocument();
    expect(within(nicolas).getByText('Sin cuenta')).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Estado en sistema' })).toBeInTheDocument();
    expect(within(julieta).queryByRole('link', { name: /rutina/ })).not.toBeInTheDocument();
    expect(within(julieta).queryByRole('button', { name: /Registrar pago/ })).not.toBeInTheDocument();
    expect(document.title).toBe('Alumnos, Static-X');
  });

  it('opens the trainer routine editor from the roster action', async () => {
    studentsApi({}, TRAINER);
    render(<App session={createSession()} />);
    const row = await screen.findByRole('row', { name: /Julieta Paz/ });
    await userEvent.click(within(row).getByRole('button', { name: 'Más acciones para Julieta Paz' }));
    const menu = screen.getByRole('menu', { name: 'Más acciones para Julieta Paz' });
    expect(within(menu).getAllByRole('menuitem').map((item) => item.textContent)).toEqual(['Registrar pago', 'Nueva rutina']);
    await userEvent.click(within(menu).getByRole('menuitem', { name: 'Nueva rutina' }));
    await waitFor(() => expect(window.location.pathname).toBe('/students/1/rutina/nueva'));
  });

  it('shows Todos first by default and switches between active and unenrolled students', async () => {
    const { calls } = studentsApi();
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    const state = screen.getByRole('group', { name: 'Estado del alumno' });
    expect(screen.queryByRole('group', { name: 'Estado de la ficha' })).not.toBeInTheDocument();
    expect(within(state).getAllByRole('button').map((button) => button.textContent?.trim()))
      .toEqual(['Todos 237', 'Activos 214', 'Dados de baja 23']);
    expect(within(state).getByRole('button', { name: /Todos/ })).toHaveAttribute('aria-pressed', 'true');
    expect(calls.some((call) => call.path.includes('/students/roster?') && call.path.includes('pageSize=20') && !call.path.includes('appAccessState='))).toBe(true);

    await userEvent.click(within(state).getByRole('button', { name: /Activos/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('pageSize=20') && call.path.includes('appAccessState=Active'))).toBe(true));
    await userEvent.click(within(state).getByRole('button', { name: /Dados de baja/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('pageSize=20') && call.path.includes('appAccessState=AccessSuspended'))).toBe(true));
    expect(calls.some((call) => call.path.includes('pageSize=20') && call.path.includes('activo='))).toBe(false);
    await userEvent.click(within(state).getByRole('button', { name: /Todos/ }));
    expect(within(state).getByRole('button', { name: /Todos/ })).toHaveAttribute('aria-pressed', 'true');
  });

  it('sorts alumno, cubierta hasta and último pago through the paged roster API', async () => {
    const { calls } = studentsApi();
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    const table = screen.getByRole('table');

    await userEvent.click(within(table).getByRole('button', { name: /Alumno.*Ordenar ascendente/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('sort=Student'))).toBe(true));
    expect(within(table).getByRole('columnheader', { name: /Alumno/ })).toHaveAttribute('aria-sort', 'ascending');

    await userEvent.click(within(table).getByRole('button', { name: /Alumno.*Ordenar descendente/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('sort=Student') && call.path.includes('descending=true'))).toBe(true));
    expect(within(table).getByRole('columnheader', { name: /Alumno/ })).toHaveAttribute('aria-sort', 'descending');

    await userEvent.click(within(table).getByRole('button', { name: /Cubierto hasta.*Ordenar ascendente/ }));
    await waitFor(() => expect(calls.some((call) => !call.path.includes('sort=') && !call.path.includes('descending='))).toBe(true));
    expect(within(table).getByRole('columnheader', { name: /Cubierto hasta/ })).toHaveAttribute('aria-sort', 'ascending');

    await userEvent.click(within(table).getByRole('button', { name: /Último pago.*Ordenar ascendente/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('sort=LastPayment'))).toBe(true));
    expect(within(table).getByRole('columnheader', { name: /Último pago/ })).toHaveAttribute('aria-sort', 'ascending');
  });

  it('searches by name and filters by cuota and app through the API', async () => {
    const { calls } = studentsApi();
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.type(within(screen.getByRole('main')).getByRole('searchbox', { name: 'Buscar alumnos' }), 'bru');
    await waitFor(() => expect(screen.queryByText('Julieta Paz')).not.toBeInTheDocument());
    expect(calls.some((call) => call.path.includes('/students/roster') && call.path.includes('search=bru') && !call.path.includes('activo='))).toBe(true);

    await userEvent.click(screen.getByRole('button', { name: /Cuota: Todas/ }));
    await userEvent.click(screen.getByRole('menuitemradio', { name: 'Vencida' }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('paymentStatus=Expired'))).toBe(true));
    expect(screen.queryByRole('button', { name: /Sistema/ })).not.toBeInTheDocument();
    await userEvent.click(within(screen.getByRole('group', { name: 'Estado del alumno' })).getByRole('button', { name: /Dados de baja/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('paymentStatus=Expired') && call.path.includes('appAccessState=AccessSuspended') && call.path.includes('registered=true'))).toBe(true));
  });

  it('opens the shared invite dialog preset to Alumno from the page header, also for trainers', async () => {
    studentsApi({}, TRAINER);
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    expect(screen.queryByRole('button', { name: 'Nueva ficha' })).not.toBeInTheDocument();
    expect(within(screen.getByRole('main')).getByRole('searchbox', { name: 'Buscar alumnos' })).toHaveAttribute('placeholder', 'Buscá por nombre, apellido o DNI');
    await userEvent.click(screen.getByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar alumno' });
    expect(within(dialog).queryByRole('button', { name: /Entrenador/ })).not.toBeInTheDocument();
    expect(within(dialog).getByRole('searchbox', { name: 'Buscar fichas' })).toHaveAttribute('placeholder', 'Buscá por nombre, apellido o DNI');
  });

  it('lets trainers invite exactly one existing ficha through the single invitation endpoint, never bulk or new fichas', async () => {
    const { calls } = studentsApi({ 'POST /api/accounts/invitations': () => json({ accountId: 'acc-new' }) }, TRAINER);
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar alumno' });
    expect(within(dialog).queryByRole('button', { name: 'Mail nuevo' })).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Buscar ficha' })).not.toBeInTheDocument();
    const send = within(dialog).getByRole('button', { name: 'Enviar invitación' });
    expect(send).toBeDisabled();
    await userEvent.click(await within(dialog).findByRole('radio', { name: /Nicolás Romero/ }));
    await userEvent.click(send);
    expect(await screen.findByText('Le enviamos la invitación al alumno.')).toBeInTheDocument();
    const posts = calls.filter((call) => call.method === 'POST');
    expect(posts.map((call) => call.path)).toEqual(['/api/accounts/invitations']);
    expect(posts[0]!.body).toMatchObject({ email: 'nico.romero@gmail.com', role: 3, studentId: 3 });
    expect(posts[0]!.body).not.toHaveProperty('firstName');
    expect(calls.some((call) => call.path.includes('/bulk'))).toBe(false);
  });

  it('keeps the trainer invite dialog open with a Spanish message when the ficha was already invited', async () => {
    studentsApi({ 'POST /api/accounts/invitations': () => json({ title: 'conflict' }, 409) }, TRAINER);
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Invitar usuario' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar alumno' });
    await userEvent.click(await within(dialog).findByRole('radio', { name: /Nicolás Romero/ }));
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar invitación' }));
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Esa ficha ya tiene una cuenta o una invitación reciente.');
  });

  it('creates a ficha with the CSRF header and shows a Spanish confirmation', async () => {
    const { calls } = studentsApi({
      'POST /api/students': (call) => json({ id: 4, ...(call.body as object), activo: true }, 201),
    });
    window.history.pushState({}, '', '/fichas');
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Nueva ficha' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nueva ficha' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));
    expect(within(dialog).getByText('Ingresá el nombre. Por ejemplo: Lucía')).toBeInTheDocument();
    expect(within(dialog).getByText('Ingresá el DNI.')).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('DNI'), '12-34');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));
    expect(within(dialog).getByText(/Ingresá un DNI válido de 7 u 8 dígitos/)).toBeInTheDocument();
    await userEvent.clear(within(dialog).getByLabelText('DNI'));
    await userEvent.type(within(dialog).getByLabelText('DNI'), '30.123.456');
    expect(within(dialog).getByLabelText('DNI')).toHaveAttribute('inputmode', 'numeric');
    expect(within(dialog).getByLabelText('DNI')).toHaveAttribute('autocomplete', 'off');

    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Lucía');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Fernández');
    await userEvent.type(within(dialog).getByLabelText('Email'), 'lucia@gmail.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));

    expect(await screen.findByText('Ficha creada')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/students')!;
    expect(post.body).toEqual({ nombre: 'Lucía', apellido: 'Fernández', email: 'lucia@gmail.com', dni: '30.123.456' });
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('maps a duplicate email conflict to a field error', async () => {
    studentsApi({ 'POST /api/students': () => json({ title: 'Conflict' }, 409) });
    window.history.pushState({}, '', '/fichas');
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Nueva ficha' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nueva ficha' });
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Julieta');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Paz');
    await userEvent.type(within(dialog).getByLabelText('Email'), 'julipaz@gmail.com');
    await userEvent.type(within(dialog).getByLabelText('DNI'), '30123456');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));
    expect(await within(dialog).findByText('Ya hay una ficha con ese email en tu gimnasio.')).toBeInTheDocument();
  });

  it('logically deletes an account-free ficha after confirmation', async () => {
    const { calls } = studentsApi({
      'DELETE /api/students/3': () => empty(204),
    });
    window.history.pushState({}, '', '/fichas');
    render(<App session={createSession()} />);
    await screen.findByText('Nicolás Romero');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Nicolás Romero' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Eliminar ficha' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Eliminar la ficha de Nicolás Romero?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Eliminar ficha' }));
    expect(await screen.findByText('Ficha eliminada')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'DELETE' && call.path === '/api/students/3')).toBe(true);
  });

  it('opens the ficha when clicking anywhere on the row', async () => {
    studentsApi();
    render(<App session={createSession()} />);
    const row = await screen.findByRole('row', { name: /Julieta Paz/ });
    await userEvent.click(within(row).getByText('Vencida'));
    await waitFor(() => expect(window.location.pathname).toBe('/students/1'));
  });

  it('does not open the ficha from the row action buttons', async () => {
    studentsApi();
    render(<App session={createSession()} />);
    const row = await screen.findByRole('row', { name: /Julieta Paz/ });
    await userEvent.click(within(row).getByRole('button', { name: 'Más acciones para Julieta Paz' }));
    expect(screen.getByRole('menu', { name: 'Más acciones para Julieta Paz' })).toBeInTheDocument();
    expect(within(screen.getByRole('menu')).getAllByRole('menuitem').map((item) => item.textContent))
      .toEqual(['Registrar pago', 'Ver rutina', 'Nueva rutina', 'Editar ficha']);
    await userEvent.click(screen.getByRole('menuitem', { name: 'Registrar pago' }));
    expect(await screen.findByRole('dialog', { name: 'Registrar pago' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/students');
    await userEvent.keyboard('{Escape}');
    await userEvent.click(within(screen.getByRole('row', { name: /Julieta Paz/ })).getByRole('button', { name: 'Más acciones para Julieta Paz' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Ver rutina' }));
    await waitFor(() => expect(window.location.search).toBe('?tab=rutina'));
  });

  it('opens the row action menu on right click', async () => {
    studentsApi();
    render(<App session={createSession()} />);
    const row = await screen.findByRole('row', { name: /Bruno Ledesma/ });
    const event = fireEvent.contextMenu(within(row).getByText('Invitación enviada'), { clientX: 120, clientY: 80 });
    expect(event).toBe(false);
    const menu = await screen.findByRole('menu', { name: 'Más acciones para Bruno Ledesma' });
    expect(within(menu).getByRole('menuitem', { name: 'Registrar pago' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Ver rutina' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Editar ficha' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Eliminar ficha' })).not.toBeInTheDocument();
    expect(window.location.pathname).toBe('/students');
  });

  it('reactivates an unenrolled student after confirmation, from the menu and the right-click menu', async () => {
    const suspended = { ...ROWS[0], id: 4, nombre: 'Sofía', apellido: 'Vera', appAccessState: 'AccessSuspended', accessRestorable: true, registered: true };
    const blocked = { ...ROWS[0], id: 5, nombre: 'Tomás', apellido: 'Gil', appAccessState: 'AccessSuspended', accessRestorable: false, registered: true };
    const { calls } = studentsApi({
      'GET /api/students/roster': rosterHandler([suspended, blocked]),
      'PATCH /api/students/4/reactivate': () => json({ id: 4, nombre: 'Sofía', apellido: 'Vera', email: 'JULIPAZ@GMAIL.COM', activo: true }),
    });
    render(<App session={createSession()} />);
    const blockedRow = await screen.findByRole('row', { name: /Tomás Gil/ });
    fireEvent.contextMenu(within(blockedRow).getByText('Dado de baja'), { clientX: 10, clientY: 10 });
    const blockedMenu = await screen.findByRole('menu', { name: 'Más acciones para Tomás Gil' });
    expect(within(blockedMenu).queryByRole('menuitem', { name: 'Reactivar alumno' })).not.toBeInTheDocument();
    await userEvent.keyboard('{Escape}');
    fireEvent.contextMenu(within(screen.getByRole('row', { name: /Sofía Vera/ })).getByText('Dado de baja'), { clientX: 10, clientY: 10 });
    const menu = await screen.findByRole('menu', { name: 'Más acciones para Sofía Vera' });
    expect(within(menu).getByRole('menuitem', { name: 'Reactivar alumno' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Desactivar ficha' })).not.toBeInTheDocument();
    await userEvent.keyboard('{Escape}');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Sofía Vera' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Reactivar alumno' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Reactivar a Sofía Vera como alumno?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Reactivar alumno' }));
    expect(await screen.findByText('Alumno reactivado')).toBeInTheDocument();
    const patch = calls.find((call) => call.method === 'PATCH' && call.path === '/api/students/4/reactivate');
    expect(patch?.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('unenrolls a registered student instead of deactivating its ficha', async () => {
    const registered = { ...ROWS[0], nombre: 'Julieta', apellido: 'Paz', registered: true };
    const { calls } = studentsApi({
      'GET /api/students/roster': rosterHandler([registered]),
      'PATCH /api/students/1/unenroll': () => json({ id: 1, nombre: 'Julieta', apellido: 'Paz', email: 'JULIPAZ@GMAIL.COM', activo: true }),
    });
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    expect(screen.queryByText('Ficha inactiva')).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Julieta Paz' }));
    expect(within(screen.getByRole('menu')).getAllByRole('menuitem').map((item) => item.textContent))
      .toEqual(['Registrar pago', 'Ver rutina', 'Nueva rutina', 'Editar ficha', 'Dar de baja']);
    await userEvent.click(screen.getByRole('menuitem', { name: 'Dar de baja' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Dar de baja a Julieta Paz?' });
    expect(within(dialog).getByText('Se conserva todo su historial: pagos, asistencias, rutinas y observaciones.')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Dar de baja' }));
    expect(await screen.findByText('Alumno dado de baja')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'PATCH' && call.path === '/api/students/1/unenroll')).toBe(true);
    expect(calls.some((call) => call.path.endsWith('/deactivate'))).toBe(false);
  });

  it('opens the last student action menu outside the clipped table and positions it above when space is limited', async () => {
    studentsApi();
    vi.stubGlobal('innerHeight', 300);
    vi.stubGlobal('innerWidth', 600);
    const rectangle = (x: number, y: number, width: number, height: number) =>
      ({ x, y, width, height, left: x, top: y, right: x + width, bottom: y + height }) as DOMRect;
    const original = HTMLElement.prototype.getBoundingClientRect;
    let triggerTop = 250;
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
      if (this.tagName === 'BUTTON' && this.getAttribute('aria-label') === 'Más acciones para Nicolás Romero')
        return rectangle(500, triggerTop, 36, 36);
      if (this.getAttribute('role') === 'menu') return rectangle(0, 0, 220, 120);
      return original.call(this);
    });

    render(<App session={createSession()} />);
    await screen.findByText('Nicolás Romero');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Nicolás Romero' }));
    const menu = screen.getByRole('menu', { name: 'Más acciones para Nicolás Romero' });
    expect(menu.parentElement).toBe(document.body);
    expect(menu).toHaveStyle({ top: '126px', left: '316px', visibility: 'visible' });
    expect(within(menu).getByRole('menuitem', { name: 'Editar ficha' })).toBeInTheDocument();
    triggerTop = 190;
    fireEvent.scroll(window);
    expect(menu).toHaveStyle({ top: '66px', left: '316px' });
    await userEvent.keyboard('{Escape}');
    expect(screen.queryByRole('menu', { name: 'Más acciones para Nicolás Romero' })).not.toBeInTheDocument();
  });

  it('exports the selected fichas as an Excel file with the CSRF header and revokes the object URL', async () => {
    const createObjectURL = vi.fn(() => 'blob:https://localhost/export');
    const revokeObjectURL = vi.fn();
    Object.assign(URL, { createObjectURL, revokeObjectURL });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    const { calls } = studentsApi({
      'POST /api/students/export': () => new Response(new Uint8Array([80, 75, 3, 4]), {
        status: 200, headers: { 'Content-Type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' },
      }),
    });
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('checkbox', { name: 'Seleccionar a Bruno Ledesma' }));
    await userEvent.click(screen.getByRole('checkbox', { name: 'Seleccionar a Julieta Paz' }));
    expect(screen.getByText('2 seleccionados')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Exportar a Excel' }));

    expect(await screen.findByText('Exportación lista')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/students/export')!;
    expect(post.body).toEqual({ studentIds: [1, 2] });
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(createObjectURL).toHaveBeenCalledTimes(1);
    expect(click).toHaveBeenCalledTimes(1);
    await waitFor(() => expect(revokeObjectURL).toHaveBeenCalledWith('blob:https://localhost/export'));
  });

  it('maps a missing ficha in the export to Spanish copy', async () => {
    studentsApi({ 'POST /api/students/export': () => json({ title: 'Not found' }, 404) });
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('checkbox', { name: 'Seleccionar todos los de esta página' }));
    expect(screen.getByText('3 seleccionados')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Exportar a Excel' }));
    expect(await screen.findByText('Una o más fichas seleccionadas ya no están disponibles. Revisá la selección y probá de nuevo.')).toBeInTheDocument();
  });

  it('shows trainers the gym roster empty state, without admin actions', async () => {
    studentsApi({ 'GET /api/students/roster': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      return json(page([], params.get('pageSize') === '1' ? 0 : 0));
    } }, TRAINER);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Todavía no hay alumnos registrados' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Nueva ficha' })).not.toBeInTheDocument();
  });

  it('places the trainer routine review filter at the end of the filter bar and sends its query state', async () => {
    const { calls } = studentsApi({}, TRAINER);
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    const button = screen.getByRole('button', { name: 'Rutinas por revisar' });
    expect(button.parentElement?.lastElementChild).toBe(button);
    expect(screen.queryByText('Ordenado por vencimiento')).not.toBeInTheDocument();
    await userEvent.click(button);
    expect(button).toHaveAttribute('aria-pressed', 'true');
    await waitFor(() => expect(calls.some((call) => call.path.includes('routineReviewDue=true'))).toBe(true));
  });

  it('lets trainers register a payment but hides selection and ficha management', async () => {
    studentsApi({}, TRAINER);
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
    fireEvent.contextMenu(within(screen.getByRole('row', { name: /Julieta Paz/ })).getByText('Activa'), { clientX: 40, clientY: 40 });
    const menu = await screen.findByRole('menu', { name: 'Más acciones para Julieta Paz' });
    expect(within(menu).getByRole('menuitem', { name: 'Registrar pago' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Editar ficha' })).not.toBeInTheDocument();
    await userEvent.click(within(menu).getByRole('menuitem', { name: 'Registrar pago' }));
    expect(await screen.findByRole('dialog', { name: 'Registrar pago' })).toBeInTheDocument();
  });

  it('shows a Spanish error state when the roster fails', async () => {
    mockApi({
      'GET /api/account/me': () => json(ADMIN),
      'GET /api/account/csrf': () => json({ token: 't' }),
      'GET /api/account/memberships': () => json([]),
      'GET /api/students/roster': () => json({ title: 'Server exploded' }, 500),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'No pudimos cargar los alumnos' })).toBeInTheDocument();
    expect(screen.queryByText(/Server exploded/)).not.toBeInTheDocument();
  });
});

describe('StudentProfileScreen', () => {
  const PROFILE = { student: { ...ROWS[0], email: 'julipaz@gmail.com' }, businessDate: BUSINESS_DATE };
  const TRAINERS = {
    items: [
      { accountId: 'trainer-a', email: 'CARLA@EXAMPLE.COM', isEnabled: true, emailConfirmed: true },
      { accountId: 'trainer-b', email: 'diego@example.com', isEnabled: true, emailConfirmed: true },
    ],
    page: 1, pageSize: 100, totalCount: 2,
  };

  function profileApi(extra: Record<string, (call: RecordedCall) => Response> = {}, account = ADMIN) {
    return studentsApi({
      'GET /api/students/1/profile': () => json(PROFILE),
      'GET /api/students/1/dni': () => json(false),
      'GET /api/payments/students/1': () => json([]),
      'GET /api/payments/prices': () => json([]),
      'GET /api/trainers': () => json(TRAINERS),
      'GET /api/students/1/trainer': () => json({ studentId: 1, trainerAccountId: 'trainer-a' }),
      ...extra,
    }, account);
  }

  beforeEach(() => { window.history.pushState({}, '', '/students/1'); });

  it('keeps plans and the reception DNI off the ficha summary', async () => {
    profileApi({ 'GET /api/students/1/profile': () => json({ ...PROFILE, planId: 5, planName: 'Pase libre' }) });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 2, name: 'Entrenador' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Plan' })).not.toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'DNI para recepción' })).not.toBeInTheDocument();
    expect(screen.queryByText('Pase libre')).not.toBeInTheDocument();
  });

  it('shows «Sin DNI» in the ficha header for the gym administrator', async () => {
    profileApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Julieta Paz' })).toBeInTheDocument();
    expect(await screen.findByText('Sin DNI')).toBeInTheDocument();
  });

  it('shows coverage and app badges from the profile, and the assigned trainer', async () => {
    profileApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Julieta Paz' })).toBeInTheDocument();
    expect(screen.getByText('Cuota vencida')).toBeInTheDocument();
    expect(screen.getByText('Usa la app')).toBeInTheDocument();
    expect(await screen.findByText('Entrenador: carla@example.com')).toBeInTheDocument();
  });

  it('offers the fee and Registrar pago on an active ficha without a registered account', async () => {
    profileApi();
    render(<App session={createSession()} />);
    await screen.findByRole('heading', { level: 1, name: 'Julieta Paz' });
    expect(screen.getByText('Cuota vencida')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Registrar pago' })).toBeInTheDocument();
  });

  it('offers Reactivar alumno on an unenrolled registered student, never the ficha actions', async () => {
    profileApi({ 'GET /api/students/1/profile': () => json({ ...PROFILE, student: { ...PROFILE.student, appAccessState: 'AccessSuspended', accessRestorable: true, registered: true } }) });
    render(<App session={createSession()} />);
    await screen.findByRole('heading', { level: 1, name: 'Julieta Paz' });
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones' }));
    expect(screen.queryByRole('menuitem', { name: 'Desactivar ficha' })).not.toBeInTheDocument();
    expect(screen.queryByText('Ficha inactiva')).not.toBeInTheDocument();
    expect(screen.getByText('Dado de baja')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Reactivar alumno' }));
    expect(await screen.findByRole('dialog', { name: '¿Reactivar a Julieta Paz como alumno?' })).toBeInTheDocument();
  });

  it('offers Dar de baja instead of Reactivar alumno when the access is not restorable by the gym', async () => {
    profileApi({ 'GET /api/students/1/profile': () => json({ ...PROFILE, student: { ...PROFILE.student, appAccessState: 'AccessSuspended', accessRestorable: false, registered: true } }) });
    render(<App session={createSession()} />);
    await screen.findByRole('heading', { level: 1, name: 'Julieta Paz' });
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones' }));
    expect(screen.queryByRole('menuitem', { name: 'Reactivar alumno' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Dar de baja' })).toBeInTheDocument();
  });

  it('offers void only for the latest valid payment and requires a reason', async () => {
    const payment = (id: number, sequence: number) => ({
      id, sequence, amountCents: 4_200_000, paidOn: '2026-12-03', method: 1,
      extensionStart: '2026-12-03', coverageStart: '2026-12-03', coverageEndExclusive: '2027-01-02',
      isVoid: false, registeredAt: '2026-12-03T14:52:00Z', audit: null,
    });
    const { calls } = profileApi({
      'GET /api/payments/students/1': () => json([payment(2870, 2), payment(2869, 1)]),
      'POST /api/payments/students/1/2870/void': () => empty(204),
    });
    window.history.replaceState({}, '', '/students/1?tab=pagos');
    render(<App session={createSession()} />);
    await screen.findByRole('button', { name: 'Acciones del pago N° 2869' });
    await userEvent.click(screen.getByRole('button', { name: 'Acciones del pago N° 2869' }));
    expect(screen.queryByRole('menuitem', { name: 'Anular pago' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Acciones del pago N° 2870' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Anular pago' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Anular el pago N° 2870?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Anular pago' }));
    expect(within(dialog).getByRole('alert')).toHaveTextContent('Contá por qué lo anulás');
    await userEvent.type(within(dialog).getByLabelText('Motivo'), 'Cargado dos veces');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Anular pago' }));
    expect(await screen.findByText('Anulaste el pago N° 2870')).toBeInTheDocument();
    expect(calls.find((call) => call.path === '/api/payments/students/1/2870/void')?.body).toEqual({ reason: 'Cargado dos veces' });
  });

  it('opens the payment ⋮ menu with right click and the context-menu key on a history row', async () => {
    const payment = (id: number) => ({
      id, sequence: id, amountCents: 4_200_000, paidOn: '2026-12-03', method: 1,
      extensionStart: '2026-12-03', coverageStart: '2026-12-03', coverageEndExclusive: '2027-01-02',
      isVoid: false, registeredAt: '2026-12-03T14:52:00Z', audit: null,
    });
    profileApi({ 'GET /api/payments/students/1': () => json([payment(2870), payment(2869)]) });
    window.history.replaceState({}, '', '/students/1?tab=pagos');
    render(<App session={createSession()} />);
    const items = (menu: HTMLElement) => within(menu).getAllByRole('menuitem').map((item) => [item.textContent, (item as HTMLButtonElement).disabled]);
    await userEvent.click(await screen.findByRole('button', { name: 'Acciones del pago N° 2870' }));
    const expected = items(screen.getByRole('menu'));
    await userEvent.keyboard('{Escape}');
    const row = screen.getByText('N° 2870').closest('tr')!;
    const event = fireEvent.contextMenu(within(row).getByText('Válido'), { clientX: 200, clientY: 120 });
    expect(event).toBe(false);
    const menu = await screen.findByRole('menu', { name: 'Acciones del pago N° 2870' });
    expect(items(menu)).toEqual(expected);
    expect(expected.map(([label]) => label)).toEqual(['Ver recibo', 'Imprimir', 'Anular pago']);
    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(row).toHaveFocus());
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    row.focus();
    fireEvent.keyDown(row, { key: 'ContextMenu' });
    expect(await screen.findByRole('menu', { name: 'Acciones del pago N° 2870' })).toBeInTheDocument();
  });

  it('paginates the payment history so the card never grows', async () => {
    const payment = (id: number) => ({
      id, sequence: id, amountCents: 4_200_000, paidOn: '2026-12-03', method: 1,
      extensionStart: '2026-12-03', coverageStart: '2026-12-03', coverageEndExclusive: '2027-01-02',
      isVoid: false, registeredAt: '2026-12-03T14:52:00Z', audit: null,
    });
    profileApi({
      'GET /api/payments/students/1': (call) => {
        const page = new URL(call.path, 'https://localhost').searchParams.get('page');
        return json(page === '1' ? Array.from({ length: 20 }, (_, i) => payment(100 - i)) : Array.from({ length: 5 }, (_, i) => payment(80 - i)));
      },
    });
    window.history.replaceState({}, '', '/students/1?tab=pagos');
    render(<App session={createSession()} />);
    expect(await screen.findByText(/Mostrando 1–6 de 25 pagos/)).toBeInTheDocument();
    const table = screen.getByText('N° 100').closest('table')!;
    expect(within(table).getAllByRole('row')).toHaveLength(7);
    await userEvent.click(screen.getByRole('button', { name: 'Página siguiente' }));
    expect(screen.getByText(/Mostrando 7–12 de 25 pagos/)).toBeInTheDocument();
    expect(screen.getByText('N° 90')).toBeInTheDocument();
    expect(screen.queryByText('N° 100')).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Página 5' }));
    expect(within(table).getAllByRole('row')).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'Página siguiente' })).toBeDisabled();
  });

  it('shows the general tariff on the ficha even when a legacy plan is stored', async () => {
    profileApi({
      'GET /api/students/1/profile': () => json({ ...PROFILE, planId: 5, planName: 'Pase libre' }),
      'GET /api/payments/prices': () => json([{ id: 1, amountCents: 4_200_000, effectiveFrom: '2026-11-01' }]),
    });
    window.history.replaceState({}, '', '/students/1?tab=pagos');
    render(<App session={createSession()} />);
    expect(await screen.findByText('Tarifa general vigente')).toBeInTheDocument();
    expect(await screen.findByText('$ 42.000')).toBeInTheDocument();
    expect(screen.queryByText(/Pase libre/)).not.toBeInTheDocument();
  });

  it('shows the ledger with date and time, registrar and covered period pills', async () => {
    const audit = (registeredBy: string | null) => ({ actorId: 'person-9', createdAt: '2026-12-03T14:52:00Z', voidedBy: null, voidedAt: null, voidReason: null, registeredBy });
    profileApi({
      'GET /api/payments/students/1': () => json([
        { id: 2870, sequence: 2, amountCents: 4_200_000, paidOn: '2026-12-03', method: 1, extensionStart: '2026-12-01', coverageStart: '2026-12-01',
          coverageEndExclusive: '2027-01-01', isVoid: false, audit: audit('Ana Pérez') },
        { id: 2869, sequence: 1, amountCents: 4_200_000, paidOn: '2026-11-03', method: 2, extensionStart: '2026-11-03', coverageStart: '2026-11-03',
          coverageEndExclusive: '2026-12-03', isVoid: false, audit: audit(null) },
      ]),
      'GET /api/payments/prices': () => json([{ id: 1, amountCents: 4_200_000, effectiveFrom: '2026-11-01' }]),
    });
    window.history.replaceState({}, '', '/students/1?tab=pagos');
    render(<App session={createSession()} />);
    const latest = (await screen.findByRole('button', { name: 'Acciones del pago N° 2870' })).closest('tr')!;
    expect(screen.getByRole('columnheader', { name: 'Fecha de pago' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Registrado por' })).toBeInTheDocument();
    expect(within(latest).getByText(/^(Hoy|03\/12(\/2026)?) 11:52$/)).toBeInTheDocument();
    expect(within(latest).getByText('Dic 2026')).toBeInTheDocument();
    expect(within(latest).getByText('Ana Pérez')).toBeInTheDocument();
    const older = screen.getByRole('button', { name: 'Acciones del pago N° 2869' }).closest('tr')!;
    expect(within(older).getByText(/^03\/11 – 02\/12\/2026$/)).toBeInTheDocument();
    expect(within(older).getByText('—')).toBeInTheDocument();
    expect(screen.queryByText(/Del más reciente al más antiguo/)).not.toBeInTheDocument();
    expect(screen.queryByText('Valor vigente y último cobro.')).not.toBeInTheDocument();
    expect(screen.queryByText('Lo registraste vos')).not.toBeInTheDocument();
  });

  it('offers a retry when the general tariff cannot be loaded', async () => {
    let attempts = 0;
    profileApi({ 'GET /api/payments/prices': () => ++attempts === 1
      ? new Response(null, { status: 503 })
      : json([{ id: 1, amountCents: 4_200_000, effectiveFrom: '2026-11-01' }]) });
    window.history.replaceState({}, '', '/students/1?tab=pagos');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Probar de nuevo' }));
    expect(await screen.findByText('$ 42.000')).toBeInTheDocument();
    expect(attempts).toBe(2);
  });

  it('reassigns the trainer with CSRF-protected writes', async () => {
    const { calls } = profileApi({
      'PUT /api/students/1/trainer': () => empty(),
    });
    render(<App session={createSession()} />);
    const trainerRow = await screen.findByRole('region', { name: 'Entrenador' });
    await within(trainerRow).findByText('carla@example.com');
    await userEvent.click(within(trainerRow).getByRole('button', { name: 'Cambiar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cambiar el entrenador' });
    await userEvent.selectOptions(within(dialog).getByLabelText('Entrenador'), 'trainer-b');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Guardar' }));
    expect(await screen.findByText('Entrenador asignado')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT' && call.path === '/api/students/1/trainer')!;
    expect(put.body).toEqual({ trainerAccountId: 'trainer-b' });
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-admin');

  });

  it('clears the trainer assignment with DELETE', async () => {
    const { calls } = profileApi({ 'DELETE /api/students/1/trainer': () => empty() });
    render(<App session={createSession()} />);
    const trainerRow = await screen.findByRole('region', { name: 'Entrenador' });
    await within(trainerRow).findByText('carla@example.com');
    await userEvent.click(within(trainerRow).getByRole('button', { name: 'Quitar' }));
    expect(await screen.findByText('Entrenador quitado')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'DELETE' && call.path === '/api/students/1/trainer')).toBe(true);
  });

  it('tells a trainer when a ficha is not visible and skips admin-only reads', async () => {
    const { calls } = profileApi({ 'GET /api/students/1/profile': () => json({ title: 'Not found' }, 404) }, TRAINER);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'No podés ver esta ficha' })).toBeInTheDocument();
    expect(screen.getByText(/que la ficha sea de otro gimnasio o que tu acceso haya cambiado/)).toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/students/1/trainer') || call.path.startsWith('/api/students/1/plan'))).toBe(false);
  });
});

describe('ficha DNI', () => {
  it('maps a DNI conflict on «Nueva ficha» to the DNI field', async () => {
    studentsApi({ 'POST /api/students': () => new Response(JSON.stringify({ type: 'urn:static-x:student-dni-conflict', status: 409 }),
      { status: 409, headers: { 'Content-Type': 'application/problem+json' } }) });
    window.history.pushState({}, '', '/fichas');
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Nueva ficha' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nueva ficha' });
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Ana');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Gómez');
    await userEvent.type(within(dialog).getByLabelText('Email'), 'ana@gmail.com');
    await userEvent.type(within(dialog).getByLabelText('DNI'), '30123456');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));
    expect(await within(dialog).findByText('Ya hay una ficha con ese DNI en el gimnasio.')).toBeInTheDocument();
    expect(within(dialog).queryByText('Ya hay una ficha con ese email en tu gimnasio.')).not.toBeInTheDocument();
  });

  it('shows the DNI status in «Editar ficha» and loads it without sending it in the ficha update', async () => {
    let configured = false;
    const { calls } = studentsApi({
      'GET /api/students/1/dni': () => json(configured),
      'PUT /api/students/1/dni': () => { configured = true; return empty(204); },
    });
    render(<App session={createSession()} />);
    const row = await screen.findByRole('row', { name: /Julieta Paz/ });
    await userEvent.click(within(row).getByRole('button', { name: 'Más acciones para Julieta Paz' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Editar ficha' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar ficha' });
    expect(await within(dialog).findByText('Sin DNI')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cargar DNI' }));
    await userEvent.type(within(dialog).getByLabelText('DNI'), '123');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Guardar DNI' }));
    expect(within(dialog).getByText(/Ingresá un DNI válido/)).toBeInTheDocument();
    await userEvent.clear(within(dialog).getByLabelText('DNI'));
    await userEvent.type(within(dialog).getByLabelText('DNI'), '30.123.456');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Guardar DNI' }));
    expect(await within(dialog).findByText('DNI cargado')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Reemplazar DNI' })).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'PUT' && call.path === '/api/students/1/dni')?.body).toEqual({ dni: '30.123.456' });
    expect(within(dialog).queryByText('30.123.456')).not.toBeInTheDocument();
  });

  it('flags fichas without DNI only for the gym administrator, next to «Sin rutina»', async () => {
    const rows = [{ ...ROWS[0]!, hasDni: false, hasRoutine: false }, { ...ROWS[1]!, hasDni: true, hasRoutine: true }];
    studentsApi({ 'GET /api/students/roster': rosterHandler(rows) });
    const { unmount } = render(<App session={createSession()} />);
    const flagged = await screen.findByRole('row', { name: /Julieta Paz/ });
    expect(within(flagged).getByText('Sin DNI')).toBeInTheDocument();
    expect(within(flagged).getByText('Sin rutina')).toBeInTheDocument();
    expect(within(screen.getByRole('row', { name: /Bruno Ledesma/ })).queryByText('Sin DNI')).not.toBeInTheDocument();
    unmount();

    vi.unstubAllGlobals();
    studentsApi({ 'GET /api/students/roster': rosterHandler(rows) }, TRAINER);
    render(<App session={createSession()} />);
    const trainerRow = await screen.findByRole('row', { name: /Julieta Paz/ });
    expect(within(trainerRow).getByText('Sin rutina')).toBeInTheDocument();
    expect(within(trainerRow).queryByText('Sin DNI')).not.toBeInTheDocument();
  });
});
