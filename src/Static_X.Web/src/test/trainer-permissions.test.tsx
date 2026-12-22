import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { json } from './api-mock';
import { GROUPS, trainerResponse } from './trainer-endpoints';

/** Installs an API that answers like the real one for a trainer with those permissions and records what it refused. */
function trainerApi(granted: string[]) {
  const refused: string[] = [];
  const requested: string[] = [];
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const url = new URL(String(input), 'https://localhost');
    const method = (init.method ?? 'GET').toUpperCase();
    requested.push(`${method} ${url.pathname}${url.search}`);
    const { status, body } = trainerResponse(granted, method, url);
    if (status === 403) refused.push(`${method} ${url.pathname}${url.search}`);
    return json(body, status);
  }));
  return { refused, requested };
}

async function open(path: string) {
  cleanup();
  window.history.pushState({}, '', path);
  render(<App session={createSession()} />);
  const main = await screen.findByRole('main');
  await waitFor(() => expect(main.querySelector('h1') ?? within(main).queryByText('No tenés permiso para entrar acá')).toBeTruthy());
  // Let the screen's own requests start and settle.
  await waitFor(() => expect(main.querySelector('[aria-busy="true"], .sx-skeleton')).toBeNull(), { timeout: 3000 }).catch(() => null);
  return main;
}
const nav = () => [...screen.getByRole('navigation', { name: 'Navegación principal' }).querySelectorAll('.sx-nav-item')].map((link) => link.getAttribute('href'));

afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.localStorage.clear(); });

/** Every address of the staff shell a trainer can type. */
const ROUTES = ['/dashboard', '/students', '/fichas', '/students/31', '/students/31?tab=pagos', '/students/31?tab=rutina', '/students/31/rutina/nueva', '/students/31/rutina/5',
  '/payments', '/recepcion', '/recepcion/modo', '/invitaciones', '/auditoria', '/auditoria/alumnos/31'];

const EXPECTED: Record<keyof typeof GROUPS, { nav: string[]; denied: string[] }> = {
  'Recepción Total': { nav: ['/dashboard', '/recepcion', '/students', '/fichas'],
    denied: ['/students/31/rutina/nueva', '/students/31/rutina/5', '/payments', '/invitaciones', '/auditoria', '/auditoria/alumnos/31'] },
  'Rutinas Consultar': { nav: ['/dashboard', '/students', '/fichas'],
    denied: ['/students/31/rutina/nueva', '/students/31/rutina/5', '/payments', '/recepcion', '/recepcion/modo', '/invitaciones', '/auditoria', '/auditoria/alumnos/31'] },
  'Invitaciones Consultar': { nav: ['/dashboard', '/students', '/fichas', '/invitaciones'],
    denied: ['/students/31/rutina/nueva', '/students/31/rutina/5', '/payments', '/recepcion', '/recepcion/modo', '/auditoria', '/auditoria/alumnos/31'] },
  'Cobros Consultar': { nav: ['/dashboard', '/payments'],
    denied: ROUTES.filter((route) => route !== '/dashboard' && route !== '/payments') },
  Recepcionistas: { nav: ['/dashboard', '/payments', '/students', '/fichas', '/invitaciones'],
    denied: ['/students/31/rutina/nueva', '/students/31/rutina/5', '/recepcion', '/recepcion/modo', '/auditoria', '/auditoria/alumnos/31'] },
  'Alumnos Consultar': { nav: ['/dashboard', '/students', '/fichas'],
    denied: ['/students/31/rutina/nueva', '/students/31/rutina/5', '/payments', '/recepcion', '/recepcion/modo', '/invitaciones', '/auditoria', '/auditoria/alumnos/31'] },
};

describe.each(Object.keys(GROUPS) as Array<keyof typeof GROUPS>)('trainer with the group «%s»', (group) => {
  it('sees only its sections, gets an explanation elsewhere and never requests what the API would refuse', async () => {
    const { refused } = trainerApi(GROUPS[group]);
    const denied: string[] = [];
    for (const route of ROUTES) {
      await open(route);
      if (screen.queryByRole('heading', { name: 'No tenés permiso para entrar acá' })) denied.push(route);
      expect(screen.queryByText(/^No pudimos/), route).not.toBeInTheDocument();
    }
    expect(nav()).toEqual(EXPECTED[group].nav);
    expect(denied).toEqual(EXPECTED[group].denied);
    expect(refused).toEqual([]);
  }, 30_000);
});

describe('controls follow the exact action', () => {
  const button = (name: string | RegExp) => screen.queryByRole('button', { name });

  it('gives Recepción Total the history, the rules and a working student search, without charging', async () => {
    const { refused, requested } = trainerApi(GROUPS['Recepción Total']);
    await open('/recepcion');
    expect(await screen.findByText('Julieta Paz')).toBeInTheDocument();
    expect(button('Abrir modo recepción')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Guardar reglas' })).toBeInTheDocument();
    await userEvent.click(button('Ingreso manual')!);
    const dialog = await screen.findByRole('dialog', { name: 'Ingreso manual' });
    await userEvent.type(within(dialog).getByRole('searchbox', { name: 'Buscar alumno' }), 'Tomás');
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Registrar el ingreso de Tomás Aguirre' }));
    expect(await within(dialog).findByText('No pasa')).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Cobrar cuota' })).not.toBeInTheDocument();
    expect(requested.some((call) => call.startsWith('GET /api/payments'))).toBe(false);
    expect(refused).toEqual([]);
  });

  it('shows Recepción Consultar as read-only', async () => {
    trainerApi(['1:1', '3:1']);
    await open('/recepcion');
    expect(await screen.findByText('Julieta Paz')).toBeInTheDocument();
    expect(await screen.findByText('2 días')).toBeInTheDocument();
    for (const name of ['Ingreso manual', 'Abrir modo recepción', 'Guardar reglas', '2 días']) expect(button(name)).not.toBeInTheDocument();
  });

  it('keeps routine buttons to their own action', async () => {
    trainerApi(GROUPS['Rutinas Consultar']);
    await open('/students/31?tab=rutina');
    expect(await screen.findByText('Press de banca plano')).toBeInTheDocument();
    expect(screen.getAllByRole('tab').map((tab) => tab.textContent)).toEqual(['Resumen', 'Rutina']);
    expect(screen.queryByRole('link', { name: 'Editar Fuerza' })).not.toBeInTheDocument();
    expect(button('Eliminar Fuerza')).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Nueva rutina/ })).not.toBeInTheDocument();
    expect(button('Registrar pago')).not.toBeInTheDocument();
    cleanup();
    trainerApi(['1:1', '4:1', '4:3', '4:4']);
    await open('/students/31?tab=rutina');
    expect(await screen.findByRole('link', { name: 'Editar Fuerza' })).toBeInTheDocument();
    expect(button('Eliminar Fuerza')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Nueva rutina/ })).not.toBeInTheDocument();
  });

  it('loads only student invitations and offers sending and revoking by permission', async () => {
    const { requested, refused } = trainerApi(GROUPS['Invitaciones Consultar']);
    await open('/invitaciones');
    expect(await screen.findByText('Bruno Ledesma')).toBeInTheDocument();
    expect(requested.filter((call) => call.includes('/invitations')).every((call) => call.includes('role=3'))).toBe(true);
    expect(requested.some((call) => call.includes('/api/trainers'))).toBe(false);
    expect(screen.queryByRole('group', { name: 'Filtrar por rol' })).not.toBeInTheDocument();
    expect(button('Invitar alumno')).not.toBeInTheDocument();
    expect(button(/Más acciones/)).not.toBeInTheDocument();
    expect(refused).toEqual([]);
    cleanup();
    trainerApi(['1:1', '5:1', '5:2']);
    await open('/invitaciones');
    await userEvent.click(await screen.findByRole('button', { name: /bruno@example.com/ }));
    expect(screen.getAllByRole('menuitem').map((item) => item.textContent).join()).toMatch(/Reenviar/);
    expect(screen.queryByRole('menuitem', { name: /Revocar/ })).not.toBeInTheDocument();
    expect(button('Invitar alumno')).toBeInTheDocument();
  });

  it('shows fees without registering to Cobros Consultar, and registers with Alta', async () => {
    trainerApi(GROUPS['Cobros Consultar']);
    await open('/payments');
    expect(await screen.findByText('Tomás Aguirre')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Ver la ficha de Tomás Aguirre' })).not.toBeInTheDocument();
    expect(button(/Registrar pago/)).not.toBeInTheDocument();
    expect(screen.queryByPlaceholderText('Buscá un alumno por nombre o email')).not.toBeInTheDocument();
    cleanup();
    trainerApi(['2:1', '2:2']);
    await open('/payments');
    expect(await screen.findByRole('button', { name: 'Registrar pago de Tomás Aguirre' })).toBeInTheDocument();
  });

  it('names the sections the trainer has in the panel, or asks for an administrator when there are none', async () => {
    trainerApi(GROUPS['Cobros Consultar']);
    const main = await open('/dashboard');
    expect((await within(main).findAllByRole('link')).map((link) => link.getAttribute('href'))).toEqual(['/payments']);
    cleanup();
    const { requested } = trainerApi([]);
    await open('/dashboard');
    expect(await screen.findByRole('heading', { name: 'Todavía no tenés secciones habilitadas' })).toBeInTheDocument();
    expect(requested.every((call) => call.includes('/api/account/'))).toBe(true);
  });
});
