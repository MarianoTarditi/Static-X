import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { emptyExercise, parseSeconds, parseTarget, rowDefaults, toDraft, toPublish } from '@/features/routines/draft';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, ALL_PERMISSIONS, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const REVISION = '0b8f3a4e-1c2d-4e5f-8a9b-0c1d2e3f4a5b';
const NEXT_REVISION = '7d6c5b4a-3e2f-4a1b-9c8d-7e6f5a4b3c2d';
const ROUTINE = {
  id: 5, name: 'Hipertrofia, bloque 2', revision: REVISION, instructions: 'Entrada en calor de 10 minutos.',
  days: [{ name: 'Pecho y tríceps', instructions: null, exercises: [
    { name: 'Press de banca plano', sets: 4, repetitions: 10, durationSeconds: null, restSeconds: 90, notes: 'Bajar en 3 segundos' },
    { name: 'Plancha frontal', sets: 3, repetitions: null, durationSeconds: 45, restSeconds: 30, notes: null },
  ] }],
};
const SUMMARY = { id: 5, name: ROUTINE.name, revision: REVISION, dayCount: 1, exerciseCount: 2 };

function routineApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(TRAINER),
    'GET /api/account/permissions': () => json(ALL_PERMISSIONS),
    'GET /api/account/csrf': () => json({ token: 'csrf-trainer' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 2 }]),
    'GET /api/payments/summary': () => json({ businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    'GET /api/students/31': () => json({ id: 31, nombre: 'Tomás', apellido: 'Aguirre', email: 'TOMAS@GMAIL.COM', activo: true }),
    'GET /api/students/31/profile': () => json({ student: { id: 31, nombre: 'Tomás', apellido: 'Aguirre', email: 'TOMAS@GMAIL.COM', activo: true, paymentStatus: 'Current', paidThrough: '2026-12-20', lastPaidOn: '2026-11-21', lastPaymentMethod: 'Cash', appAccessState: 'Active' }, businessDate: '2026-12-03' }),
    'GET /api/students/31/routines': () => json({ routines: [SUMMARY] }),
    'GET /api/students/31/routines/5': () => json(ROUTINE),
    'GET /api/students/roster': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0, businessDate: '2026-12-03' }),
    ...extra,
  });
}

/** Focuses a cell with the mouse and leaves it with Tab, as a trainer does when accepting the suggestion. */
async function tabOut(name: string) {
  await userEvent.click(screen.getByRole('textbox', { name }));
  await userEvent.tab();
}

beforeEach(() => { window.history.pushState({}, '', '/students/31/rutina/5'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('routine draft rules', () => {
  it('loads revisionless content into a publication body with the expected revision', () => {
    const draft = toDraft({ name: 'Plan manual', instructions: null, days: ROUTINE.days });
    const result = toPublish(draft, REVISION);
    expect('body' in result && result.body).toEqual({ expectedRevision: REVISION, name: 'Plan manual', instructions: null,
      days: ROUTINE.days });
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
    const draft = toDraft(ROUTINE);
    const result = toPublish(draft, REVISION);
    expect('body' in result && result.body).toEqual({ expectedRevision: REVISION, name: 'Hipertrofia, bloque 2', instructions: 'Entrada en calor de 10 minutos.', days: ROUTINE.days });
    draft.days[0]!.exercises[1]!.target = '';
    const invalid = toPublish(draft, REVISION);
    expect('issues' in invalid && invalid.issues[0]).toMatchObject({ day: 0, row: 1, field: 'target' });
  });
});

describe('RoutineBuilderScreen', () => {
  it('moves keyboard focus between editor and student-preview days without tabbing through every day', async () => {
    routineApi({
      'GET /api/students/31/routines/5': () => json({ ...ROUTINE,
        days: [ROUTINE.days[0], { ...ROUTINE.days[0], name: 'Piernas' }],
      }),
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
  it('loads and publishes a changed review date with the current revision', async () => {
    const { calls } = routineApi({
      'GET /api/students/31/routines/5': () => json({ ...ROUTINE, reviewOn: '2026-12-05' }),
      'PUT /api/students/31/routines/5': (call) => json({ ...(call.body as object), id: 5, revision: NEXT_REVISION }),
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
      'PUT /api/students/31/routines/5': (call) => json({ ...(call.body as object), id: 5, revision: NEXT_REVISION }),
    });
    render(<App session={createSession()} />);
    const name = await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    expect(name).toHaveValue('Press de banca plano');
    expect(screen.getByRole('heading', { level: 1, name: 'Hipertrofia, bloque 2' })).toBeInTheDocument();
    await userEvent.clear(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }));
    await userEvent.type(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }), '8 reps');
    expect(screen.getByText('Cambios sin guardar')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Agregar ejercicio' }));
    await userEvent.type(screen.getByRole('combobox', { name: 'Ejercicio 3' }), 'Fondos en paralelas');
    await tabOut('Series del ejercicio 3');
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
    routineApi({ 'PUT /api/students/31/routines/5': () => json({}, 409) });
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
    await userEvent.click(screen.getByRole('link', { name: 'Regresar' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Salir sin publicar la rutina?' });
    expect(window.location.pathname).toBe('/students/31/rutina/5');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Descartar cambios' }));
    await waitFor(() => expect(window.location.pathname).toBe('/students/31'));
    expect(window.location.search).toBe('?tab=rutina');
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
  });

  it('saves and then leaves from the unsaved-changes dialog', async () => {
    const { calls } = routineApi({
      'PUT /api/students/31/routines/5': (call) => json({ ...(call.body as object), id: 5, revision: NEXT_REVISION }),
    });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByRole('textbox', { name: 'Notas del ejercicio 2' }), 'Codos pegados');
    await userEvent.click(screen.getByRole('link', { name: 'Regresar' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Salir sin publicar la rutina?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Publicar y salir' }));
    await waitFor(() => expect(window.location.pathname).toBe('/students/31'));
    const put = calls.find((call) => call.method === 'PUT')!;
    expect((put.body as { days: Array<{ exercises: Array<{ notes: string | null }> }> }).days[0]!.exercises[1]!.notes).toBe('Codos pegados');
  });

  it('lets the gym administrator open the builder and publish a routine', async () => {
    const { calls } = routineApi({
      'GET /api/account/me': () => json(ADMIN),
      'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
      'PUT /api/students/31/routines/5': (call) => json({ ...(call.body as object), id: 5, revision: NEXT_REVISION }),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('combobox', { name: 'Ejercicio 1' })).toHaveValue('Press de banca plano');
    await userEvent.clear(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }));
    await userEvent.type(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }), '6 reps');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Rutina publicada')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(put.body).toMatchObject({ expectedRevision: REVISION });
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

describe('Ficha Rutina tab', () => {
  const SECOND = {
    id: 6, name: 'Fuerza – Día B', revision: NEXT_REVISION, instructions: null,
    days: [{ name: 'Espalda', instructions: null, exercises: [{ name: 'Remo con barra', sets: 4, repetitions: 8, durationSeconds: null, restSeconds: 90, notes: null }] }],
  };

  it('goes straight to the builder in create mode from «Armar rutina» and publishes with POST', async () => {
    window.history.replaceState({}, '', '/students/31?tab=rutina');
    const { calls } = routineApi({
      'GET /api/students/31/routines': () => json({ routines: [] }),
      'POST /api/students/31/routines': (call) => json({ ...(call.body as object), id: 9, revision: NEXT_REVISION }, 201),
      'GET /api/students/31/routines/9': () => json({ ...ROUTINE, id: 9, name: 'Fuerza – Día A', revision: NEXT_REVISION }),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('link', { name: 'Armar rutina' }));
    expect(window.location.pathname).toBe('/students/31/rutina/nueva');
    // The editor opens directly: no second «Armar rutina» step.
    const exercise = await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    expect(screen.queryByRole('button', { name: 'Armar rutina' })).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Nueva rutina' })).toBeInTheDocument();

    await userEvent.type(exercise, 'Sentadilla');
    await tabOut('Series del ejercicio 1');
    await userEvent.type(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }), '10');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText(/Escribí el nombre de la rutina/)).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'POST' && call.path.includes('/routines'))).toBe(false);

    await userEvent.type(screen.getByRole('textbox', { name: 'Nombre de la rutina' }), 'Fuerza – Día A');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Rutina publicada')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/students/31/routines')!;
    expect(post.body).toMatchObject({ expectedRevision: null, name: 'Fuerza – Día A', days: [{ exercises: [{ name: 'Sentadilla', repetitions: 10 }] }] });
    await waitFor(() => expect(window.location.pathname).toBe('/students/31/rutina/9'));
  });

  it('shows the name conflict next to the routine name instead of overwriting', async () => {
    window.history.replaceState({}, '', '/students/31/rutina/nueva');
    routineApi({ 'POST /api/students/31/routines': () => new Response(JSON.stringify({ type: 'urn:static-x:routine-name-taken', status: 409 }),
      { status: 409, headers: { 'Content-Type': 'application/problem+json' } }) });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByRole('combobox', { name: 'Ejercicio 1' }), 'Remo');
    await tabOut('Series del ejercicio 1');
    await userEvent.type(screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 1' }), '8');
    await userEvent.type(screen.getByRole('textbox', { name: 'Nombre de la rutina' }), 'Hipertrofia, bloque 2');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Este alumno ya tiene otra rutina con ese nombre. Elegí uno distinto.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Nombre de la rutina' })).toHaveAttribute('aria-invalid', 'true');
  });

  it('switches the displayed routine with the selector and edits or deletes the selected one', async () => {
    window.history.replaceState({}, '', '/students/31?tab=rutina');
    const { calls } = routineApi({
      'GET /api/students/31/routines': () => json({ routines: [SUMMARY, { id: 6, name: SECOND.name, revision: NEXT_REVISION, dayCount: 1, exerciseCount: 1 }] }),
      'GET /api/students/31/routines/6': () => json(SECOND),
      'DELETE /api/students/31/routines/6': () => new Response(null, { status: 204 }),
    });
    render(<App session={createSession()} />);
    const selector = await screen.findByRole('combobox', { name: '2 rutinas asignadas' });
    expect(await screen.findByText('Press de banca plano')).toBeInTheDocument();
    expect(within(selector).getAllByRole('option').map((option) => option.textContent)).toEqual(['Hipertrofia, bloque 2', 'Fuerza – Día B']);

    await userEvent.selectOptions(selector, '6');
    expect(await screen.findByText('Remo con barra')).toBeInTheDocument();
    expect(screen.queryByText('Press de banca plano')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Editar Fuerza – Día B' })).toHaveAttribute('href', '/students/31/rutina/6');
    expect(screen.getByRole('link', { name: 'Nueva rutina' })).toHaveAttribute('href', '/students/31/rutina/nueva');

    await userEvent.click(screen.getByRole('button', { name: 'Eliminar Fuerza – Día B' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Eliminar la rutina «Fuerza – Día B»?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Eliminar rutina' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'DELETE' && call.path === '/api/students/31/routines/6')).toBe(true));
    expect(calls.find((call) => call.method === 'DELETE')!.headers.get(CSRF_HEADER)).toBe('csrf-trainer');
  });
});

describe('Routine builder shortcuts', () => {
  it('suggests the previous row values, falling back to the base defaults', () => {
    const first = { ...emptyExercise('A'), sets: '4', target: '45 s', rest: '' };
    expect(rowDefaults([first], 0)).toEqual({ sets: '3', target: '10 reps', rest: '60 s' });
    expect(rowDefaults([first, emptyExercise()], 1)).toEqual({ sets: '4', target: '45 s', rest: '60 s' });
  });

  it('fills empty sets, reps and rest on Tab without overwriting typed values or filling on mouse blur or Shift+Tab', async () => {
    routineApi();
    render(<App session={createSession()} />);
    await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    await userEvent.click(screen.getByRole('button', { name: 'Agregar ejercicio' }));
    const sets = screen.getByRole('textbox', { name: 'Series del ejercicio 3' });
    const target = screen.getByRole('textbox', { name: 'Repeticiones o tiempo del ejercicio 3' });
    const rest = screen.getByRole('textbox', { name: 'Descanso del ejercicio 3' });
    // Row 2 (Plancha frontal: 3 x 45 s, 30 s rest) is the suggestion source.
    expect(sets).toHaveAttribute('placeholder', '3');
    expect(target).toHaveAttribute('placeholder', '45 s');
    await userEvent.click(sets);
    await userEvent.tab();
    expect(sets).toHaveValue('3');
    expect(target).toHaveFocus();
    await userEvent.type(target, '12');
    await userEvent.tab();
    expect(target).toHaveValue('12');
    await userEvent.tab({ shift: true });
    await userEvent.tab({ shift: true });
    expect(rest).toHaveValue('');
    await userEvent.click(rest);
    await userEvent.click(screen.getByRole('textbox', { name: 'Notas del ejercicio 3' }));
    expect(rest).toHaveValue('');
    await userEvent.click(rest);
    await userEvent.tab();
    expect(rest).toHaveValue('30 s');
    expect(screen.getByText('Cambios sin guardar')).toBeInTheDocument();
  });

  it('duplicates an exercise right below the original', async () => {
    routineApi();
    render(<App session={createSession()} />);
    await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    await userEvent.click(screen.getByRole('button', { name: 'Duplicar ejercicio 1' }));
    expect(screen.getByRole('combobox', { name: 'Ejercicio 2' })).toHaveValue('Press de banca plano');
    expect(screen.getByRole('textbox', { name: 'Notas del ejercicio 2' })).toHaveValue('Bajar en 3 segundos');
    expect(screen.getByRole('combobox', { name: 'Ejercicio 3' })).toHaveValue('Plancha frontal');
  });

  it('moves to the next exercise with Enter and adds one after the last named row', async () => {
    routineApi();
    render(<App session={createSession()} />);
    const first = await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    await userEvent.type(first, '{Enter}');
    expect(screen.getByRole('combobox', { name: 'Ejercicio 2' })).toHaveFocus();
    await userEvent.keyboard('{Enter}');
    const third = await screen.findByRole('combobox', { name: 'Ejercicio 3' });
    await waitFor(() => expect(third).toHaveFocus());
    await userEvent.keyboard('{Enter}');
    expect(screen.queryByRole('combobox', { name: 'Ejercicio 4' })).not.toBeInTheDocument();
  });

  it('duplicates the current day after it and publishes both', async () => {
    const { calls } = routineApi({
      'PUT /api/students/31/routines/5': (call) => json({ ...(call.body as object), id: 5, revision: NEXT_REVISION }),
    });
    render(<App session={createSession()} />);
    await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    await userEvent.click(screen.getByRole('button', { name: 'Duplicar Día 1' }));
    expect(screen.getByRole('tab', { name: /Día 2/ })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('combobox', { name: 'Ejercicio 1' })).toHaveValue('Press de banca plano');
    await userEvent.click(screen.getByRole('button', { name: 'Publicar rutina' }));
    expect(await screen.findByText('Rutina publicada')).toBeInTheDocument();
    const body = calls.find((call) => call.method === 'PUT')!.body as { days: Array<{ name: string; exercises: unknown[] }> };
    expect(body.days).toHaveLength(2);
    expect(body.days[1]).toEqual(body.days[0]);
  });
});

describe('Routine builder name suggestions and reorder buttons', () => {
  it('suggests names used before, picks with the keyboard and keeps Enter-to-next-row without a highlight', async () => {
    routineApi();
    render(<App session={createSession()} />);
    await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    await userEvent.click(screen.getByRole('button', { name: 'Agregar ejercicio' }));
    const name = screen.getByRole('combobox', { name: 'Ejercicio 3' });
    await userEvent.type(name, 'pla');
    const list = screen.getByRole('listbox', { name: 'Ejercicios usados antes para Ejercicio 3' });
    expect(within(list).getAllByRole('option').map((option) => option.textContent)).toEqual(['Plancha frontal', 'Press de banca plano']);
    expect(name).toHaveAttribute('aria-expanded', 'true');
    await userEvent.keyboard('{ArrowDown}');
    expect(within(list).getByRole('option', { name: 'Plancha frontal' })).toHaveAttribute('aria-selected', 'true');
    await userEvent.keyboard('{Enter}');
    expect(name).toHaveValue('Plancha frontal');
    expect(name).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByRole('combobox', { name: 'Ejercicio 4' })).not.toBeInTheDocument();

    await userEvent.clear(name);
    await userEvent.type(name, 'pre');
    expect(name).toHaveAttribute('aria-expanded', 'true');
    await userEvent.keyboard('{Escape}');
    expect(name).toHaveAttribute('aria-expanded', 'false');
    await userEvent.keyboard('{Enter}');
    await waitFor(() => expect(screen.getByRole('combobox', { name: 'Ejercicio 4' })).toHaveFocus());
  });

  it('moves rows with the visible up and down buttons and keeps focus on the moved row', async () => {
    routineApi();
    render(<App session={createSession()} />);
    await screen.findByRole('combobox', { name: 'Ejercicio 1' });
    expect(screen.getByRole('button', { name: 'Subir ejercicio 1' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Bajar ejercicio 2' })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Bajar ejercicio 1' }));
    expect(screen.getByRole('combobox', { name: 'Ejercicio 1' })).toHaveValue('Plancha frontal');
    expect(screen.getByRole('combobox', { name: 'Ejercicio 2' })).toHaveValue('Press de banca plano');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Subir ejercicio 2' })).toHaveFocus());
    expect(screen.getByText('Cambios sin guardar')).toBeInTheDocument();
  });
});
