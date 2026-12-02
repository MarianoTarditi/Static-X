import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app';
import { createSession } from '@/auth/session';

afterEach(() => vi.unstubAllGlobals());

it('presents the anonymous login form in Spanish without adding authority selectors', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response('{}', { status: 401 })));
  render(<MemoryRouter><App session={createSession()} /></MemoryRouter>);
  expect(await screen.findByRole('heading', { name: 'Bienvenido nuevamente.' })).toBeVisible();
  expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('name', 'email');
  expect(screen.getByLabelText('Contraseña')).toHaveAttribute('name', 'password');
  expect(screen.getByRole('button', { name: 'Iniciar sesión' })).toBeVisible();
  expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
});

it('presents Spanish workspace navigation and session actions while retaining private routes', async () => {
  mount();
  expect(await screen.findByRole('navigation', { name: 'Navegación principal' })).toBeVisible();
  expect(screen.getByRole('link', { name: /Alumnos/ })).toHaveAttribute('href', '/students');
  expect(screen.getByRole('link', { name: /Biblioteca de videos/ })).toHaveAttribute('href', '/videos');
  expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toBeVisible();
});

function mount(status = 200) {
  const video = { id: '194e4cc1-4bce-4d6a-ab21-2977b32a9167', revision: '294e4cc1-4bce-4d6a-ab21-2977b32a9167', title: 'English user title', description: 'English user description', category: 'exercise', length: 1234 };
  const fetcher = vi.fn(async (url: string) => {
    const body = url.endsWith('/me') ? { id: 'trainer', email: 'trainer@example.test', gymId: 7, role: 2, membershipRevision: video.revision, isPlatformAdministrator: false }
      : url.endsWith('/csrf') ? { token: 'csrf' } : url.endsWith('/memberships') ? [] : { items: [video] };
    return new Response(JSON.stringify(body), { status: url.startsWith('/api/routines/videos') ? status : 200 });
  });
  vi.stubGlobal('fetch', fetcher);
  render(<MemoryRouter initialEntries={['/videos']}><App session={createSession()} /></MemoryRouter>);
  return fetcher;
}

it('renders Spanish video headings labels and accessibility text while preserving user content and category values', async () => {
  const fetcher = mount();
  expect(await screen.findByRole('heading', { name: /^Biblioteca de videos\s*\.$/ })).toBeVisible();
  expect(await screen.findByRole('button', { name: 'Reproducir English user title' })).toBeVisible();
  expect(screen.getByText('English user description')).toBeVisible();
  expect(screen.getByText('1.234 bytes · MP4')).toBeVisible();
  expect(screen.getByLabelText('Categoría de carga')).toHaveValue('exercise');
  expect(screen.getByRole('option', { name: 'Ejercicio', selected: true })).toHaveValue('exercise');
  fireEvent.change(screen.getByLabelText('Filtrar por categoría'), { target: { value: 'informational' } });
  await screen.findByRole('button', { name: 'Reproducir English user title' });
  expect(fetcher.mock.calls.some(([url]) => url.includes('category=informational'))).toBe(true);
});

it('presents Spanish video access errors without provider details', async () => {
  mount(403);
  expect(await screen.findByRole('alert')).toHaveTextContent('El acceso no está disponible.');
  expect(screen.queryByText('English user title')).not.toBeInTheDocument();
});

it('requires Spanish delete confirmation before sending the unchanged machine operation', async () => {
  const fetcher = mount();
  fireEvent.click(await screen.findByRole('button', { name: 'Eliminar English user title' }));
  expect(screen.getByRole('heading', { name: '¿Eliminar el video?' })).toBeVisible();
  expect(screen.getByRole('button', { name: 'Confirmar eliminación' })).toBeVisible();
  fireEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
  expect(fetcher.mock.calls.filter(([url]) => url.includes('expectedRevision'))).toHaveLength(0);
});
