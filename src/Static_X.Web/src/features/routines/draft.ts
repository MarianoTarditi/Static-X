import { LIMITS, secondsLabel, type PublishRoutine, type RoutineContent } from './api';

/** Editable text state of one exercise row; parsed into the API contract only on save. */
export interface DraftExercise { key: string; name: string; sets: string; target: string; rest: string; notes: string }
export interface DraftDay { key: string; name: string; instructions: string; exercises: DraftExercise[] }
export interface Draft { name: string; instructions: string; days: DraftDay[]; reviewOn?: string }

let sequence = 0;
const nextKey = () => `k${++sequence}`;

export const emptyExercise = (name = ''): DraftExercise => ({ key: nextKey(), name, sets: '', target: '', rest: '', notes: '' });

/** Fields that Tab auto-fills with a suggested value when left empty. */
export type DefaultField = 'sets' | 'target' | 'rest';
/** Base suggestions for a day's first exercise. */
export const BASE_DEFAULTS: Record<DefaultField, string> = { sets: '3', target: '10 reps', rest: '60 s' };

/** Suggested values for a row: the closest previous row's typed value in the same day, else the base default. */
export function rowDefaults(exercises: DraftExercise[], rowIndex: number): Record<DefaultField, string> {
  const result = { ...BASE_DEFAULTS };
  for (const field of Object.keys(result) as DefaultField[]) {
    for (let i = rowIndex - 1; i >= 0; i--) {
      const value = exercises[i]![field].trim();
      if (value) { result[field] = value; break; }
    }
  }
  return result;
}

/** Copy of an exercise with a new row key. */
export const cloneExercise = (row: DraftExercise): DraftExercise => ({ ...row, key: nextKey() });
/** Copy of a day and its exercises with new row keys. */
export const cloneDay = (day: DraftDay): DraftDay => ({ ...day, key: nextKey(), exercises: day.exercises.map(cloneExercise) });
export const emptyDay = (): DraftDay => ({ key: nextKey(), name: '', instructions: '', exercises: [emptyExercise()] });

/** Converts a published routine into editable text. A missing routine starts with one day and one row. */
export function toDraft(routine: RoutineContent | null): Draft {
  if (!routine) return { name: '', instructions: '', days: [emptyDay()] };
  return {
    name: routine.name,
    instructions: routine.instructions ?? '',
    reviewOn: routine.reviewOn,
    days: routine.days.map((day) => ({
      key: nextKey(), name: day.name ?? '', instructions: day.instructions ?? '',
      exercises: day.exercises.map((exercise) => ({
        key: nextKey(), name: exercise.name, sets: String(exercise.sets),
        target: exercise.repetitions !== null ? `${exercise.repetitions} reps` : exercise.durationSeconds !== null ? secondsLabel(exercise.durationSeconds) : '',
        rest: exercise.restSeconds !== null ? secondsLabel(exercise.restSeconds) : '', notes: exercise.notes ?? '',
      })),
    })),
  };
}

/** Comparable form of a draft (row keys excluded) to detect unsaved changes. */
export const fingerprint = (draft: Draft) => JSON.stringify({
  t: draft.name.trim(), i: draft.instructions.trim(), reviewOn: draft.reviewOn || null,
  d: draft.days.map((day) => [day.name.trim(), day.instructions.trim(), day.exercises.map((e) => [e.name.trim(), e.sets.trim(), e.target.trim().toLowerCase(), e.rest.trim().toLowerCase(), e.notes.trim()])]),
});

const MAX = 2_147_483_647;

/** Parses "90", "90 s", "90 seg", "2 min", "1:30" or "1:30 min" into seconds; null when invalid. */
export function parseSeconds(text: string): number | null {
  const value = text.trim().toLowerCase().replace(/\.$/, '');
  let match = /^(\d{1,7})\s*(s|seg|segs|segundos?)?$/.exec(value);
  if (match) return Number(match[1]);
  match = /^(\d{1,5})\s*(m|min|mins|minutos?)$/.exec(value);
  if (match) return Number(match[1]) * 60;
  match = /^(\d{1,5}):([0-5]\d)\s*(min)?$/.exec(value);
  if (match) return Number(match[1]) * 60 + Number(match[2]);
  return null;
}

/** Parses the "Reps o tiempo" cell: "10", "10 reps" → repetitions; "45 s", "1 min", "0:45" → duration. */
export function parseTarget(text: string): { repetitions: number | null; durationSeconds: number | null } | null {
  const value = text.trim().toLowerCase();
  const reps = /^(\d{1,7})\s*(r|rep|reps|repeticiones?)?$/.exec(value);
  if (reps) {
    const count = Number(reps[1]);
    return count >= 1 && count <= MAX ? { repetitions: count, durationSeconds: null } : null;
  }
  const seconds = parseSeconds(value);
  return seconds !== null && seconds >= 1 && seconds <= MAX ? { repetitions: null, durationSeconds: seconds } : null;
}

export type FieldName = 'name' | 'sets' | 'target' | 'rest' | 'notes';
export interface DraftIssue { day: number; row: number | null; field: FieldName | 'day' | 'routineName' | 'instructions'; message: string }

/** Validates the draft against the API rules and builds the PUT body; returns the first issues otherwise. */
export function toPublish(draft: Draft, expectedRevision: string | null): { body: PublishRoutine } | { issues: DraftIssue[] } {
  const issues: DraftIssue[] = [];
  const routineName = draft.name.trim();
  if (!routineName) issues.push({ day: -1, row: null, field: 'routineName', message: 'Escribí el nombre de la rutina. Por ejemplo: Fuerza – Día A.' });
  else if (routineName.length > LIMITS.routineName) issues.push({ day: -1, row: null, field: 'routineName', message: `El nombre de la rutina puede tener hasta ${LIMITS.routineName} caracteres.` });
  if (draft.instructions.trim().length > LIMITS.instructions) issues.push({ day: -1, row: null, field: 'instructions', message: `Las indicaciones pueden tener hasta ${LIMITS.instructions} caracteres.` });
  if (draft.days.length < 1 || draft.days.length > LIMITS.days) issues.push({ day: -1, row: null, field: 'day', message: `La rutina tiene que tener entre 1 y ${LIMITS.days} días.` });
  const days = draft.days.map((day, dayIndex) => {
    if (day.name.trim().length > LIMITS.name) issues.push({ day: dayIndex, row: null, field: 'day', message: `El nombre del día puede tener hasta ${LIMITS.name} caracteres.` });
    if (day.exercises.length < 1 || day.exercises.length > LIMITS.exercises) {
      issues.push({ day: dayIndex, row: null, field: 'day', message: `Cada día tiene que tener entre 1 y ${LIMITS.exercises} ejercicios.` });
    }
    const exercises = day.exercises.map((row, rowIndex) => {
      const add = (field: FieldName, message: string) => issues.push({ day: dayIndex, row: rowIndex, field, message });
      const name = row.name.trim();
      if (!name) add('name', 'Escribí el nombre del ejercicio.');
      else if (name.length > LIMITS.name) add('name', `El nombre puede tener hasta ${LIMITS.name} caracteres.`);
      const sets = /^\d{1,7}$/.test(row.sets.trim()) ? Number(row.sets.trim()) : NaN;
      if (!(sets >= 1)) add('sets', 'Las series tienen que ser un número mayor que cero. Por ejemplo: 3.');
      const target = parseTarget(row.target);
      if (!target) add('target', 'Escribí repeticiones o tiempo. Por ejemplo: 10 reps o 45 s.');
      const restText = row.rest.trim();
      const rest = restText ? parseSeconds(restText) : null;
      if (restText && (rest === null || rest > MAX)) add('rest', 'Escribí el descanso en segundos o minutos. Por ejemplo: 90 s o 2 min.');
      const notes = row.notes.trim();
      if (notes.length > LIMITS.notes) add('notes', `Las notas pueden tener hasta ${LIMITS.notes} caracteres.`);
      return {
        name, sets, repetitions: target?.repetitions ?? null, durationSeconds: target?.durationSeconds ?? null,
        restSeconds: rest, notes: notes || null,
      };
    });
    return { name: day.name.trim() || null, instructions: day.instructions.trim() || null, exercises };
  });
  if (issues.length > 0) return { issues };
  return { body: { expectedRevision, name: routineName, instructions: draft.instructions.trim() || null, days,
    ...(draft.reviewOn ? { reviewOn: draft.reviewOn } : {}) } };
}
