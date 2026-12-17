import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseSeconds, parseTarget, toDraft, toPublish } from '@/features/routines/draft';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const REVISION = '0b8f3a4e-1c2d-4e5f-8a9b-0c1d2e3f4a5b';
const NEXT_REVISION = '7d6c5b4a-3e2f-4a1b-9c8d-7e6f5a4b3c2d';
const SUGGESTION_ID = '05b689db-c453-4277-9676-6c36e26b1a1b';
const ROUTINE = {
  routine: {
    revision: REVISION, title: 'Hipertrofia, bloque 2', instructions: 'Entrada en calor de 10 minutos.',
    days: [{ name: 'Pecho y tríceps', instructions: null, exercises: [
      { name: 'Press de banca plano', sets: 4, repetitions: 10, durationSeconds: null, restSeconds: 90, notes: 'Bajar en 3 segundos' },
      { name: 'Plancha frontal', sets: 3, repetitions: null, durationSeconds: 45, restSeconds: 30, notes: null },
    ] }],
  },
};

function routineApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(TRAINER),
    'GET /api/account/csrf': () => json({ token: 'csrf-trainer' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 2 }]),
    'GET /api/payments/summary': () => json({ businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    'GET /api/students/31': () => json({ id: 31, nombre: 'Tomás', apellido: 'Aguirre', email: 'TOMAS@GMAIL.COM', activo: true }),
    'GET /api/students/31/routine': () => json(ROUTINE),
    'GET /api/routines/videos': () => json({ items: [{ id: '9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d', revision: REVISION, title: 'Fondos en paralelas', category: 'exercise', description: null, length: 18_400_000 }] }),
    'GET /api/students/roster': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0, businessDate: '2026-12-03' }),
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', '/students/31/rutina'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('routine draft rules', () => {
  it('loads revisionless content and sends the suggestion identifier only when present', () => {
    const draft = toDraft({ title: 'Plan sugerido', instructions: null, days: ROUTINE.routine.days });
    const result = toPublish(draft, REVISION, SUGGESTION_ID);
    expect('body' in result && result.body).toMatchObject({ expectedRevision: REVISION, aiSuggestionId: SUGGESTION_ID,
      title: 'Plan sugerido', days: ROUTINE.routine.days });
  });
  it('parses repetitions, durations and rest the way trainers type them', () => {
    expect(parseTarget('12')).toEqual({ repetitions: 12, durationSeconds: null });
    expect(parseTarget('10 reps')).toEqual({ repetitions: 10, durationSeconds: null });
    expect(parseTarget('45 s')).toEqual({ repetitions: null, durationSeconds: 45 });
    expect(parseTarget('1:30')).toEqual({ repetitions: null, durationSeconds: 90 });
    expect(parseTarget('0')).toBeNull();
    expect(parseSeconds('2 min')).toBe(120);
    expect(parseSeconds('mucho')).toBeNull();
  });

  it('round-trips a published routine and rejects incomplete rows before any request', () => {
    const draft = toDraft(ROUTINE.routine);
    const result = toPublish(draft, REVISION);
    expect('body' in result && result.body).toEqual({ expectedRevision: REVISION, title: 'Hipertrofia, bloque 2', instructions: 'Entrada en calor de 10 minutos.', days: ROUTINE.routine.days });
    draft.days[0]!.exercises[1]!.target = '';
    const invalid = toPublish(draft, REVISION);
    expect('issues' in invalid && invalid.issues[0]).toMatchObject({ day: 0, row: 1, field: 'target' });
  });
});

describe('RoutineBuilderScreen', () => {
  it('moves keyboard focus between editor and student-preview days without tabbing through every day', async () => {
    routineApi({
      'GET /api/students/31/routine': () => json({ routine: { ...ROUTINE.routine,
        days: [ROUTINE.routine.days[0], { ...ROUTINE.routine.days[0], name: 'Piernas' }],
      } }),
    });
    render(<App session={createSession()} />);
    const editorTabs = await screen.findByRole('tablist', { name: 'Días de la rutina' });
    const first = within(editorTabs).getByRole('tab', { name: /Día 1/ });
    const second = within(editorTabs).getByRole('tab', { name: /Día 2/ });
    expect(second).toHaveAttribute('tabindex', '-1');
    first.focus();
    fireEvent.keyDown(first, { key: 'ArrowRight' });
    expect(second).toHaveFocus();
    expect(second).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('textbox', { name: 'Nombre del Día 2' })).toHaveValue('Piernas');

    await userEvent.click(screen.getByRole('button', { name: 'Vista del alumno' }));
    const preview = screen.getByRole('dialog', { name: 'Vista del alumno' });
    const previewSecond = within(preview).getByRole('tab', { name: 'Día 2' });
    expect(previewSecond).toHaveAttribute('aria-selected', 'true');
    previewSecond.focus();
    fireEvent.keyDown(previewSecond, { key: 'Home' });
    expect(within(preview).getByRole('tab', { name: 'Día 1' })).toHaveFocus();
    expect(within(preview).getByRole('heading', { name: 'Pecho y tríceps' })).toBeInTheDocument();
  });

  it('reports a closed suggestion without claiming another trainer changed the routine', async () => {
    const response = new Response(JSON.stringify({ type: 'urn:static-x:routine-ai-suggestion-closed' }),
      { status: 409, headers: { 'Content-Type': 'application/problem+json' } });
    routineApi({
      'POST /api/students/31/routine/ai-suggestions': () => json({ id: SUGGESTION_ID, state: 1, generator: 'template',
        notice: 'Borrador creado con una plantilla. Revisalo antes de publicar.',
        draft: { title: 'Rutina sugerida', instructions: null, days: ROUTINE.routine.days } }, 201),
      'PUT /api/students/31/routine': () => response.clone(),
    });
    render(<App session={createSession()} />);
    await screen.findByRole('textbox', { name: 'Ejercicio 1' });
    await userEvent.click(screen.getByRole('button', { name: 'Generar borrador con IA' }));
    await userEvent.click(within(screen.getByRole('dialog', { name: 'Generar borrador con IA' })).getByRole('button', { name: 'Generar borrador' }));
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText(/Este borrador ya se aplicó o descartó/)).toBeInTheDocument();
    expect(screen.queryByText(/Otro entrenador guardó cambios/)).not.toBeInTheDocument();
  });

  it('generates a draft, asks before replacing edits, then publishes reviewed content with CSRF', async () => {
    const { calls } = routineApi({
      'POST /api/students/31/routine/ai-suggestions': () => json({ id: SUGGESTION_ID, state: 1, generator: 'template',
        notice: 'Borrador creado con una plantilla. Revisalo y ajustalo antes de publicar.',
        draft: { title: 'Rutina sugerida', instructions: null, days: ROUTINE.routine.days } }, 201),
      'PUT /api/students/31/routine': (call) => json({ routine: { ...(call.body as object), revision: NEXT_REVISION } }),
    });
    render(<App session={createSession()} />);
    const name = await screen.findByRole('textbox', { name: 'Ejercicio 1' });
    await userEvent.clear(name);
    await userEvent.type(name, 'Edición previa');
    await userEvent.click(screen.getByRole('button', { name: 'Generar borrador con IA' }));
    const modal = screen.getByRole('dialog', { name: 'Generar borrador con IA' });
    await userEvent.type(within(modal).getByRole('textbox', { name: 'Indicaciones adicionales para la revisión' }), 'Observación local');
    await userEvent.click(within(modal).getByRole('button', { name: 'Generar borrador' }));
    const confirmation = await screen.findByRole('dialog', { name: '¿Reemplazar los cambios sin guardar?' });
    expect(name).toHaveValue('Edición previa');
    await userEvent.click(within(confirmation).getByRole('button', { name: 'Cargar borrador' }));
    expect(screen.getByText(/Borrador creado con una plantilla/)).toBeInTheDocument();
    const newName = screen.getByRole('textbox', { name: 'Ejercicio 1' });
    await userEvent.clear(newName);
    await userEvent.type(newName, 'Revisado por el profesor');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Rutina publicada')).toBeInTheDocument();
    const post = calls.find(call => call.method === 'POST' && call.path.includes('ai-suggestions'))!;
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-trainer');
    expect(JSON.stringify(post.body)).not.toContain('Edición previa');
    expect(JSON.stringify(post.body)).not.toContain('Observación local');
    const put = calls.find(call => call.method === 'PUT')!;
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-trainer');
    expect(put.body).toMatchObject({ expectedRevision: REVISION, aiSuggestionId: SUGGESTION_ID, instructions: 'Observación local' });
    expect((put.body as { days: Array<{ exercises: Array<{ name: string }> }> }).days[0]!.exercises[0]!.name)
      .toBe('Revisado por el profesor');
  });
  it('loads and publishes a changed review date with the current revision', async () => {
    const { calls } = routineApi({
      'GET /api/students/31/routine': () => json({ routine: { ...ROUTINE.routine, reviewOn: '2026-12-05' } }),
      'PUT /api/students/31/routine': (call) => json({ routine: { ...(call.body as object), revision: NEXT_REVISION } }),
    });
    render(<App session={createSession()} />);
    const date = await screen.findByLabelText('Fecha de revisión (opcional)');
    expect(date).toHaveValue('2026-12-05');
    fireEvent.change(date, { target: { value: '2026-12-20' } });
    expect(screen.getByText('Cambios sin guardar')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Rutina publicada')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'PUT')?.body).toMatchObject({ expectedRevision: REVISION, reviewOn: '2026-12-20' });
  });

  it('publishes the edited routine with the expected revision and CSRF token', async () => {
    const { calls } = routineApi({
      'PUT /api/students/31/routine': (call) => json({ routine: { ...(call.body as object), revision: NEXT_REVISION } }),
    });
    render(<App session={createSession()} />);
    const name = await screen.findByRole('textbox', { name: 'Ejercicio 1' });
    expect(name).toHaveValue('Press de banca plano');
    expect(screen.getByRole('heading', { level: 1, name: 'Hipertrofia, bloque 2' })).toBeInTheDocument();
    await userEvent.clear(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }));
    await userEvent.type(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }), '8 reps');
    expect(screen.getByText('Cambios sin guardar')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Agregar Fondos en paralelas' }));
    await userEvent.type(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 3' }), '12');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Rutina publicada')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-trainer');
    expect(put.body).toMatchObject({
      expectedRevision: REVISION,
      days: [{ name: 'Pecho y tríceps', exercises: [
        { name: 'Press de banca plano', sets: 4, repetitions: 8, durationSeconds: null, restSeconds: 90 },
        { name: 'Plancha frontal', durationSeconds: 45, repetitions: null },
        { name: 'Fondos en paralelas', sets: 3, repetitions: 12, durationSeconds: null, restSeconds: null, notes: null },
      ] }],
    });
    expect(screen.queryByText('Cambios sin guardar')).not.toBeInTheDocument();
  });

  it('does not send invalid rows and points at the cell to fix', async () => {
    const { calls } = routineApi();
    render(<App session={createSession()} />);
    const sets = await screen.findByRole('textbox', { name: 'Series del ejercicio 2' });
    await userEvent.clear(sets);
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText(/ejercicio 2 \(Series\): Las series tienen que ser un número mayor que cero/)).toBeInTheDocument();
    expect(sets).toHaveAttribute('aria-invalid', 'true');
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
  });

  it('warns about a newer revision instead of overwriting it', async () => {
    routineApi({ 'PUT /api/students/31/routine': () => json({}, 409) });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByRole('textbox', { name: 'Notas del ejercicio 2' }), 'Codos pegados');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText(/Otro entrenador guardó cambios en esta rutina/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cargar la versión guardada' })).toBeInTheDocument();
  });

  it('asks before leaving with unsaved changes and discards only when told to', async () => {
    const { calls } = routineApi();
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByRole('textbox', { name: 'Notas del ejercicio 2' }), 'Codos pegados');
    await userEvent.click(within(screen.getByRole('navigation', { name: 'Ubicación' })).getByRole('link', { name: 'Alumnos' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Salir sin publicar la rutina?' });
    expect(window.location.pathname).toBe('/students/31/rutina');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Descartar cambios' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Alumnos' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/students');
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
  });

  it('saves and then leaves from the unsaved-changes dialog', async () => {
    const { calls } = routineApi({
      'PUT /api/students/31/routine': (call) => json({ routine: { ...(call.body as object), revision: NEXT_REVISION } }),
    });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByRole('textbox', { name: 'Notas del ejercicio 2' }), 'Codos pegados');
    await userEvent.click(within(screen.getByRole('navigation', { name: 'Ubicación' })).getByRole('link', { name: 'Alumnos' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Salir sin publicar la rutina?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Publicar y salir' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Alumnos' })).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect((put.body as { days: Array<{ exercises: Array<{ notes: string | null }> }> }).days[0]!.exercises[1]!.notes).toBe('Codos pegados');
  });
});

it('requests due routines from the trainer roster and resets pagination', async () => {
  window.history.replaceState({}, '', '/students?page=2');
  const { calls } = routineApi();
  render(<App session={createSession()} />);
  const filter = await screen.findByRole('button', { name: 'Rutinas por revisar' });
  await userEvent.click(filter);
  expect(filter).toHaveAttribute('aria-pressed', 'true');
  expect(window.location.search).toBe('?rutinas=por-revisar');
  await waitFor(() => expect(calls.some(({ path }) => {
    const url = new URL(path, window.location.origin);
    return url.pathname === '/api/students/roster' && url.searchParams.get('routineReviewDue') === 'true' && url.searchParams.get('page') === '1';
  })).toBe(true));
});
