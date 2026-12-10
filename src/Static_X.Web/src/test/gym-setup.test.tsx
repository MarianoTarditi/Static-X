import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app';
import { createSession } from '@/auth/session';

afterEach(() => vi.unstubAllGlobals());

it('resumes setup and confirms only after displaying the spreadsheet preview', async () => {
  const writes: string[] = [];
  const ready = { row: 2, firstName: 'Ana', lastName: 'Pérez', email: 'ana@example.test', status: 'Ready' };
  const json = (body: unknown) => new Response(JSON.stringify(body));
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit = {}) => {
    if (url.endsWith('/account/me')) return json({ id: 'admin', email: 'admin@example.test', gymId: 7, role: 1,
      membershipRevision: '194e4cc1-4bce-4d6a-ab21-2977b32a9167', isPlatformAdministrator: false });
    if (url.endsWith('/csrf')) return json({ token: 'csrf' });
    if (url.endsWith('/memberships')) return json([]);
    if (url.endsWith('/settings/setup') && !init.method) return json({ step: 'Review' });
    writes.push(url);
    expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('csrf');
    if (url.endsWith('/import/preview')) return json({ rows: [ready], previewToken: 'preview-token' });
    if (url.endsWith('/import/confirm')) {
      expect((init.body as FormData).get('previewToken')).toBe('preview-token');
      return json({ rows: [{ ...ready, status: 'Created' }], previewToken: null });
    }
    if (url.endsWith('/settings/setup') && init.method === 'PUT') return json(JSON.parse(init.body as string));
    return new Response(null, { status: 404 });
  }));
  render(<MemoryRouter initialEntries={['/setup']}><App session={createSession()} /></MemoryRouter>);
  expect(await screen.findByRole('heading', { name: 'Revisión final' })).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Importar filas válidas' })).not.toBeInTheDocument();
  fireEvent.change(screen.getByLabelText('Archivo de alumnos'), { target: { files: [new File(['data'], 'alumnos.xlsx')] } });
  fireEvent.click(screen.getByRole('button', { name: 'Generar vista previa' }));
  expect(await screen.findByText('Lista para importar')).toBeVisible();
  fireEvent.click(screen.getByRole('button', { name: 'Importar filas válidas' }));
  expect(await screen.findByText('Ficha creada')).toBeVisible();
  fireEvent.click(screen.getByRole('button', { name: 'Finalizar configuración' }));
  expect(await screen.findByRole('heading', { name: 'Configuración completada' })).toBeVisible();
  expect(writes).toEqual(['/api/students/import/preview', '/api/students/import/confirm', '/api/gym/settings/setup']);
});
