import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { studentListPath } from '@/features/students/api';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

const STUDENTS = [
  { id: 1, nombre: 'Julieta', apellido: 'Paz', email: 'JULIPAZ@GMAIL.COM', activo: true },
  { id: 2, nombre: 'Bruno', apellido: 'Ledesma', email: 'bruno@hotmail.com', activo: true },
];

function studentsApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/students': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      if (params.get('pageSize') === '1') return json({ items: [], page: 1, pageSize: 1, totalCount: params.get('activo') === 'true' ? 214 : 23 });
      const search = params.get('search');
      const items = search ? STUDENTS.filter((student) => student.nombre.toLowerCase().includes(search.toLowerCase())) : STUDENTS;
      return json({ items, page: 1, pageSize: 20, totalCount: items.length });
    },
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', '/students'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('StudentsScreen', () => {
  it('builds the English query contract', () => {
    expect(studentListPath({ page: 2, search: ' ana ', filter: 'inactive' })).toBe('/students?page=2&pageSize=20&search=ana&activo=false');
    expect(studentListPath({ page: 1, filter: 'all' })).toBe('/students?page=1&pageSize=20');
  });

  it('lists active fichas with Spanish counts and links to each profile', async () => {
    studentsApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('link', { name: 'Ver la ficha de Julieta Paz' })).toHaveAttribute('href', '/students/1');
    expect(screen.getByText('julipaz@gmail.com')).toBeInTheDocument();
    expect(await screen.findByText('214 fichas activas y 23 inactivas en Fénix Training Club.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Activas 214' })).toHaveAttribute('aria-pressed', 'true');
    expect(document.title).toBe('Alumnos, Static-X');
  });

  it('searches through the API', async () => {
    const { calls } = studentsApi();
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.type(within(screen.getByRole('main')).getByRole('searchbox', { name: 'Buscar alumnos' }), 'bru');
    await waitFor(() => expect(screen.queryByText('Julieta Paz')).not.toBeInTheDocument());
    expect(screen.getByText('Bruno Ledesma')).toBeInTheDocument();
    expect(calls.some((call) => call.path.includes('search=bru') && call.path.includes('activo=true'))).toBe(true);
  });

  it('creates a ficha with the CSRF header and shows a Spanish confirmation', async () => {
    const { calls } = studentsApi({
      'POST /api/students': (call) => json({ id: 3, ...(call.body as object), activo: true }, 201),
    });
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Nueva ficha' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nueva ficha' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));
    expect(within(dialog).getByText('Ingresá el nombre. Por ejemplo: Lucía')).toBeInTheDocument();

    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Lucía');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Fernández');
    await userEvent.type(within(dialog).getByLabelText('Email'), 'lucia@gmail.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));

    expect(await screen.findByText('Ficha creada')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/students')!;
    expect(post.body).toEqual({ nombre: 'Lucía', apellido: 'Fernández', email: 'lucia@gmail.com' });
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('maps a duplicate email conflict to a field error', async () => {
    studentsApi({ 'POST /api/students': () => json({ title: 'Conflict' }, 409) });
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Nueva ficha' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nueva ficha' });
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Julieta');
    await userEvent.type(within(dialog).getByLabelText('Apellido'), 'Paz');
    await userEvent.type(within(dialog).getByLabelText('Email'), 'julipaz@gmail.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear ficha' }));
    expect(await within(dialog).findByText('Ya hay una ficha con ese email en tu gimnasio.')).toBeInTheDocument();
  });

  it('deactivates after confirmation using the PATCH contract', async () => {
    const { calls } = studentsApi({
      'PATCH /api/students/1/deactivate': () => json({ ...STUDENTS[0], activo: false }),
    });
    render(<App session={createSession()} />);
    await screen.findByText('Julieta Paz');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Julieta Paz' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Desactivar ficha' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Desactivar la ficha de Julieta Paz?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Desactivar ficha' }));
    expect(await screen.findByText('Ficha desactivada')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Deshacer' })).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'PATCH' && call.path === '/api/students/1/deactivate')).toBe(true);
  });

  it('shows a Spanish error state when the list fails', async () => {
    mockApi({
      'GET /api/account/me': () => json(ADMIN),
      'GET /api/account/csrf': () => json({ token: 't' }),
      'GET /api/account/memberships': () => json([]),
      'GET /api/students': () => json({ title: 'Server exploded' }, 500),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'No pudimos cargar los alumnos' })).toBeInTheDocument();
    expect(screen.queryByText(/Server exploded/)).not.toBeInTheDocument();
  });
});
