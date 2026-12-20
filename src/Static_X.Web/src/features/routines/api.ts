import { useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { GUID } from '@/lib/keys';

/* Contracts from BLL/DTOs/Students: RoutineListResponse, RoutineSummaryResponse, RoutineResponse, RoutineDay*, RoutineExercise*, PublishRoutineRequest. */

export interface RoutineExercise {
  name: string; sets: number; repetitions: number | null; durationSeconds: number | null; restSeconds: number | null; notes: string | null;
}
export interface RoutineDay { name: string | null; instructions: string | null; exercises: RoutineExercise[] }
export interface Routine { id: number; name: string; revision: string; instructions: string | null; days: RoutineDay[]; reviewOn?: string }
export interface RoutineSummary { id: number; name: string; revision: string; dayCount: number; exerciseCount: number; reviewOn?: string }
export type RoutineContent = Omit<Routine, 'id' | 'revision'>;
export interface PublishRoutine { expectedRevision: string | null; name: string; instructions: string | null; days: RoutineDay[]; reviewOn?: string }

export const LIMITS = { routineName: 100, instructions: 2000, days: 31, exercises: 50, name: 200, notes: 2000 } as const;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const optionalText = (value: unknown) => {
  if (value === null || value === undefined) return null;
  if (typeof value !== 'string') throw new Error('Invalid text');
  return value;
};
const optionalCount = (value: unknown, min: number) => {
  if (value === null || value === undefined) return null;
  if (!Number.isSafeInteger(value) || (value as number) < min) throw new Error('Invalid number');
  return value as number;
};
const reviewDate = (value: unknown) => (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value) ? { reviewOn: value } : {});

function identity(r: Record<string, unknown>) {
  if (!Number.isSafeInteger(r.id) || (r.id as number) < 1 || typeof r.name !== 'string' || typeof r.revision !== 'string' || !GUID.test(r.revision))
    throw new Error('Invalid routine identity');
  return { id: r.id as number, name: r.name, revision: r.revision };
}

function parseExercise(value: unknown): RoutineExercise {
  const e = record(value);
  if (typeof e.name !== 'string' || !Number.isSafeInteger(e.sets) || (e.sets as number) < 1) throw new Error('Invalid exercise');
  return {
    name: e.name, sets: e.sets as number, repetitions: optionalCount(e.repetitions, 1), durationSeconds: optionalCount(e.durationSeconds, 1),
    restSeconds: optionalCount(e.restSeconds, 0), notes: optionalText(e.notes),
  };
}

/** Validates one RoutineResponse. */
export function parseRoutine(value: unknown): Routine {
  const r = record(value);
  if (!Array.isArray(r.days)) throw new Error('Invalid routine');
  return {
    ...identity(r), instructions: optionalText(r.instructions), ...reviewDate(r.reviewOn),
    days: r.days.map((item: unknown) => {
      const d = record(item);
      if (!Array.isArray(d.exercises)) throw new Error('Invalid day');
      return { name: optionalText(d.name), instructions: optionalText(d.instructions), exercises: d.exercises.map(parseExercise) };
    }),
  };
}

/** Validates RoutineListResponse; an empty list means the student has no routine yet. */
export function parseRoutineList(value: unknown): RoutineSummary[] {
  const list = record(value);
  if (!Array.isArray(list.routines)) throw new Error('Invalid routine list');
  return list.routines.map((item: unknown) => {
    const r = record(item);
    if (!Number.isSafeInteger(r.dayCount) || !Number.isSafeInteger(r.exerciseCount)) throw new Error('Invalid routine summary');
    return { ...identity(r), dayCount: r.dayCount as number, exerciseCount: r.exerciseCount as number, ...reviewDate(r.reviewOn) };
  });
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

const validId = (value: number) => Number.isSafeInteger(value) && value > 0;

/** Staff list of a student's routines (GET /api/students/{id}/routines). */
export function useStudentRoutines(studentId: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['routines', 'student', ...identity, studentId, 'list'],
    queryFn: async ({ signal }) => parseRoutineList(await session.privateGet(`/students/${studentId}/routines`, signal)),
    enabled: enabled && validId(studentId),
    staleTime: 0,
  });
}

/** Staff read of one routine (GET /api/students/{id}/routines/{routineId}). */
export function useStudentRoutine(studentId: number, routineId: number | null, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['routines', 'student', ...identity, studentId, routineId],
    queryFn: async ({ signal }) => parseRoutine(await session.privateGet(`/students/${studentId}/routines/${routineId}`, signal)),
    enabled: enabled && validId(studentId) && routineId !== null && validId(routineId),
    staleTime: 0,
  });
}

/** Student list of their own routines (GET /api/student/me/routines). */
export function useMyRoutines() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['routines', 'me', ...identity, 'list'],
    queryFn: async ({ signal }) => parseRoutineList(await session.privateGet('/student/me/routines', signal)),
  });
}

/** Student read of one of their routines (GET /api/student/me/routines/{routineId}). */
export function useMyRoutine(routineId: number | null) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['routines', 'me', ...identity, routineId],
    queryFn: async ({ signal }) => parseRoutine(await session.privateGet(`/student/me/routines/${routineId}`, signal)),
    enabled: routineId !== null && validId(routineId),
  });
}

export function useRoutineProgress(routineId: number, revision: string) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const queryClient = useQueryClient();
  const queryKey = ['routines', 'progress', ...identity, routineId, revision];
  const path = `/student/me/routines/${routineId}/${revision}/progress`;
  const progress = useQuery({
    queryKey,
    queryFn: async ({ signal }) => {
      const value = record(await session.privateGet(path, signal));
      const completedByDay = record(value.completedByDay);
      if (typeof value.businessDate !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value.businessDate)) throw new Error('Invalid progress date');
      const marks = Object.entries(completedByDay).flatMap(([day, exercises]) => {
        if (!/^\d+$/.test(day) || !Array.isArray(exercises) || exercises.some((position) => !Number.isSafeInteger(position) || position < 0))
          throw new Error('Invalid exercise marks');
        return exercises.map((position: number) => `${day}-${position}`);
      });
      return { businessDate: value.businessDate, marks: new Set(marks) };
    },
    staleTime: 0,
    refetchOnWindowFocus: true,
    refetchInterval: 60_000,
  });
  const setCompletion = useMutation({
    mutationFn: async ({ day, exercise, businessDate, completed }: { day: number; exercise: number; businessDate: string; completed: boolean }) => {
      await session.privatePut(`${path}/${day}/${exercise}`, { businessDate, completed });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey, exact: true }),
  });
  return { progress, setCompletion };
}

/**
 * Creates (POST, routineId null) or replaces (PUT with the expected revision) one routine.
 * A stale revision or a name already used by another routine of the student returns 409 and nothing is overwritten.
 */
export function useSaveRoutine(studentId: number, routineId: number | null) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const identity = useIdentityKey();
  return useMutation({
    mutationFn: async (body: PublishRoutine) => parseRoutine(routineId === null
      ? await session.privatePost(`/students/${studentId}/routines`, body)
      : await session.privatePut(`/students/${studentId}/routines/${routineId}`, body)),
    onSuccess: (routine) => {
      queryClient.setQueryData(['routines', 'student', ...identity, studentId, routine.id], routine);
      void queryClient.invalidateQueries({ queryKey: ['routines', 'student', ...identity, studentId, 'list'] });
      void queryClient.invalidateQueries({ queryKey: ['students', 'roster'] });
    },
  });
}

/** Deletes one routine with its progress (DELETE /api/students/{id}/routines/{routineId}). */
export function useDeleteRoutine(studentId: number) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const identity = useIdentityKey();
  return useMutation({
    mutationFn: async (routineId: number) => { await session.privateDelete(`/students/${studentId}/routines/${routineId}`); return routineId; },
    onSuccess: (routineId) => {
      queryClient.removeQueries({ queryKey: ['routines', 'student', ...identity, studentId, routineId] });
      void queryClient.invalidateQueries({ queryKey: ['routines', 'student', ...identity, studentId, 'list'] });
      void queryClient.invalidateQueries({ queryKey: ['students', 'roster'] });
    },
  });
}

/* Display helpers shared by the builder, the ficha tab and the student app. */

/** "10 reps" or "45 s". */
export function targetLabel(exercise: Pick<RoutineExercise, 'repetitions' | 'durationSeconds'>): string {
  if (exercise.repetitions !== null) return `${exercise.repetitions} reps`;
  if (exercise.durationSeconds !== null) return secondsLabel(exercise.durationSeconds);
  return '';
}

/** "90 s", or "2 min" for whole minutes from two minutes up, or "1:30 min". */
export function secondsLabel(seconds: number): string {
  if (seconds >= 120 && seconds % 60 === 0) return `${seconds / 60} min`;
  if (seconds > 90 && seconds % 60 !== 0) return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')} min`;
  return `${seconds} s`;
}

/** "4 × 10, descanso 90 s". */
export function exerciseSummary(exercise: RoutineExercise): string {
  const target = exercise.repetitions !== null ? `${exercise.sets} × ${exercise.repetitions}` : `${exercise.sets} × ${targetLabel(exercise)}`;
  return exercise.restSeconds !== null && exercise.restSeconds > 0 ? `${target}, descanso ${secondsLabel(exercise.restSeconds)}` : target;
}

export const dayTitle = (day: Pick<RoutineDay, 'name'>, index: number) => day.name?.trim() || `Día ${index + 1}`;
export const countLabel = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;
export const totalExercises = (routine: Pick<Routine, 'days'>) => routine.days.reduce((sum, day) => sum + day.exercises.length, 0);

/** Builder path: `nueva` opens the editor in create mode; a routine ID edits that routine. */
export const routineEditorPath = (studentId: number, routineId: number | 'nueva') => `/students/${studentId}/rutina/${routineId}`;

/**
 * Exercise names used before, for the builder's autocomplete: the student's other routines (at most 10 fetched)
 * plus any routine of this account already in the query cache, which is scoped to the selected gym identity.
 */
export function useExerciseNameOptions(studentId: number): string[] {
  const { session } = useSession();
  const identity = useIdentityKey();
  const queryClient = useQueryClient();
  const list = useStudentRoutines(studentId);
  const routines = useQueries({
    queries: (list.data ?? []).slice(0, 10).map((summary) => ({
      queryKey: ['routines', 'student', ...identity, studentId, summary.id],
      queryFn: async ({ signal }: { signal: AbortSignal }) => parseRoutine(await session.privateGet(`/students/${studentId}/routines/${summary.id}`, signal)),
      staleTime: 60_000,
    })),
  });
  const names = new Map<string, string>();
  const add = (routine: unknown) => {
    const days = (routine as Partial<Routine> | undefined)?.days;
    if (!Array.isArray(days)) return;
    for (const day of days) for (const exercise of day.exercises ?? []) {
      const name = exercise.name?.trim();
      if (name && !names.has(name.toLowerCase())) names.set(name.toLowerCase(), name);
    }
  };
  routines.forEach((query) => add(query.data));
  queryClient.getQueriesData({ queryKey: ['routines', 'student', ...identity] }).forEach(([, data]) => add(data));
  return [...names.values()].sort((a, b) => a.localeCompare(b, 'es'));
}
