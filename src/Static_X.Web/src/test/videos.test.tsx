import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const STUDENT = { ...ADMIN, id: 'person-3', email: 'martu@example.com', role: 3 };
const VIDEO = { id: '9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d', revision: '0b8f3a4e-1c2d-4e5f-8a9b-0c1d2e3f4a5b', title: 'Press de banca plano', category: 'exercise', description: null as string | null, length: 18_400_000 };
const UPLOADED = { id: '1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d', revision: '7d6c5b4a-3e2f-4a1b-9c8d-7e6f5a4b3c2d', title: 'Sentadilla búlgara', category: 'exercise', description: 'Rodilla alineada', length: 22_700_000 };

/** Minimal XMLHttpRequest double: records the multipart upload and lets the test drive progress and the response. */
class FakeXhr {
  static sent: FakeXhr[] = [];
  static respond: (xhr: FakeXhr) => void = () => {};
  method = ''; url = ''; headers: Record<string, string> = {}; body: FormData | null = null;
  status = 0; responseText = '';
  upload: { onprogress: ((event: { lengthComputable: boolean; loaded: number; total: number }) => void) | null } = { onprogress: null };
  onload: (() => void) | null = null; onerror: (() => void) | null = null; onabort: (() => void) | null = null;
  open(method: string, url: string) { this.method = method; this.url = url; }
  setRequestHeader(name: string, value: string) { this.headers[name] = value; }
  send(body: FormData) { this.body = body; FakeXhr.sent.push(this); FakeXhr.respond(this); }
  abort() { this.onabort?.(); }
}

function videoApi(account: object, extra: Record<string, (call: RecordedCall) => Response> = {}) {
  let items = [VIDEO];
  const api = mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/csrf': () => json({ token: 'csrf-video' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: (account as { role: number }).role }]),
    'GET /api/payments/summary': () => json({ businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    'GET /api/routines/videos': () => json({ items }),
    ...extra,
  });
  return { ...api, setItems: (next: typeof items) => { items = next; } };
}

beforeEach(() => {
  window.history.pushState({}, '', '/videos');
  FakeXhr.sent = [];
  vi.stubGlobal('XMLHttpRequest', FakeXhr);
});
afterEach(() => { vi.unstubAllGlobals(); });

describe('VideoLibraryScreen', () => {
  it('uploads an MP4 as multipart with CSRF, shows progress and refreshes the catalog', async () => {
    const api = videoApi(TRAINER);
    let finish: () => void = () => {};
    FakeXhr.respond = (xhr) => {
      xhr.upload.onprogress?.({ lengthComputable: true, loaded: 64, total: 100 });
      finish = () => { xhr.status = 201; xhr.responseText = JSON.stringify(UPLOADED); api.setItems([UPLOADED, VIDEO]); xhr.onload?.(); };
    };
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Press de banca plano' })).toBeInTheDocument();
    expect(screen.getByText('18,4 MB usados, MP4 hasta 100 MB por archivo')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Subir video' }));
    const dialog = await screen.findByRole('dialog', { name: 'Subir video' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Subir video' }));
    expect(within(dialog).getByText('Elegí un archivo MP4.')).toBeInTheDocument();
    const file = new File([new Uint8Array(1024)], 'Sentadilla búlgara.mp4', { type: 'video/mp4' });
    await userEvent.upload(within(dialog).getByLabelText('Archivo de video MP4'), file);
    expect(within(dialog).getByLabelText('Título')).toHaveValue('Sentadilla búlgara');
    await userEvent.type(within(dialog).getByLabelText('Descripción (opcional)'), 'Rodilla alineada');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Subir video' }));

    expect(await screen.findByText('Subiendo… 64%')).toBeInTheDocument();
    expect(screen.getByRole('progressbar', { name: 'Progreso de la carga' })).toHaveAttribute('aria-valuenow', '64');
    const xhr = FakeXhr.sent[0]!;
    expect(xhr.method).toBe('POST');
    expect(xhr.url).toBe('/api/routines/videos');
    expect(xhr.headers[CSRF_HEADER]).toBe('csrf-video');
    expect(xhr.body!.get('title')).toBe('Sentadilla búlgara');
    expect(xhr.body!.get('category')).toBe('exercise');
    expect(xhr.body!.get('description')).toBe('Rodilla alineada');
    expect((xhr.body!.get('file') as File).name).toBe('Sentadilla búlgara.mp4');

    finish();
    expect(await screen.findByText('Video subido')).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Sentadilla búlgara' })).toBeInTheDocument();
    expect(api.calls.filter((call) => call.path.startsWith('/api/routines/videos?')).length).toBeGreaterThan(1);
  });

  it('keeps a failed upload on screen with a safe message and a retry', async () => {
    videoApi(TRAINER);
    FakeXhr.respond = (xhr) => { xhr.status = 413; xhr.responseText = 'Request Entity Too Large'; xhr.onload?.(); };
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Subir video' }));
    const dialog = await screen.findByRole('dialog', { name: 'Subir video' });
    await userEvent.upload(within(dialog).getByLabelText('Archivo de video MP4'), new File([new Uint8Array(10)], 'clip.mp4', { type: 'video/mp4' }));
    await userEvent.click(within(dialog).getByRole('button', { name: 'Subir video' }));
    expect(await screen.findByText('El archivo es demasiado grande. Elegí un MP4 de hasta 100 MB.')).toBeInTheDocument();
    expect(screen.queryByText(/Request Entity/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Probar de nuevo' })).toBeInTheDocument();
  });

  it('deletes only after confirmation, with the current revision', async () => {
    const { calls } = videoApi(TRAINER, { 'DELETE /api/routines/videos/9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d': () => empty(204) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Opciones de Press de banca plano' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Eliminar video' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Eliminar Press de banca plano?' });
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Eliminar video' }));
    expect(await screen.findByText('Video eliminado')).toBeInTheDocument();
    const del = calls.find((call) => call.method === 'DELETE')!;
    expect(del.path).toBe(`/api/routines/videos/${VIDEO.id}?expectedRevision=${VIDEO.revision}`);
    expect(del.headers.get(CSRF_HEADER)).toBe('csrf-video');
  });

  it('lets Students watch without write controls', async () => {
    videoApi(STUDENT);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Press de banca plano' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Subir video' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Opciones de Press de banca plano' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Reproducir Press de banca plano' }));
    const dialog = await screen.findByRole('dialog', { name: 'Press de banca plano' });
    expect(within(dialog).getByLabelText('Video: Press de banca plano')).toHaveAttribute('src', `/api/routines/videos/${VIDEO.id}/content`);
  });
});
