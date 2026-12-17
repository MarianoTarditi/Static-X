import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { GUID } from '@/lib/keys';

/* Contracts from BLL/DTOs/Students: RoutineEnvelopeResponse, RoutineResponse, RoutineDay*, RoutineExercise*, PublishRoutineRequest. */

export interface RoutineExercise {
  videoId?: string;
  name: string; sets: number; repetitions: number | null; durationSeconds: number | null; restSeconds: number | null; notes: string | null;
}
export interface RoutineDay { name: string | null; instructions: string | null; exercises: RoutineExercise[] }
export interface Routine { revision: string; title: string | null; instructions: string | null; days: RoutineDay[]; reviewOn?: string }
export type RoutineContent = Omit<Routine, 'revision'>;
export interface PublishRoutine { expectedRevision: string | null; aiSuggestionId?: string; title: string | null; instructions: string | null; days: RoutineDay[]; reviewOn?: string }
export interface RoutineAiBrief { goal: string; level: string; daysPerWeek: number; minutesPerSession: number; equipment: string[]; restrictions: string[] }
export interface RoutineSuggestion { id: string; state: number; draft: RoutineContent; generator: string; notice: string }

export const LIMITS = { title: 200, instructions: 2000, days: 31, exercises: 50, name: 200, notes: 2000 } as const;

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

function parseExercise(value: unknown): RoutineExercise {
  const e = record(value);
  if (typeof e.name !== 'string' || !Number.isSafeInteger(e.sets) || (e.sets as number) < 1) throw new Error('Invalid exercise');
  return {
    name: e.name, sets: e.sets as number, repetitions: optionalCount(e.repetitions, 1), durationSeconds: optionalCount(e.durationSeconds, 1),
    restSeconds: optionalCount(e.restSeconds, 0), notes: optionalText(e.notes),
    ...(typeof e.videoId === 'string' && /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(e.videoId) ? { videoId: e.videoId } : {}),
  };
}

/** Validates RoutineEnvelopeResponse; `null` means the student has no published routine yet. */
export function parseRoutineEnvelope(value: unknown): Routine | null {
  const envelope = record(value);
  if (envelope.routine === null || envelope.routine === undefined) return null;
  const r = record(envelope.routine);
  if (typeof r.revision !== 'string' || !GUID.test(r.revision) || !Array.isArray(r.days)) throw new Error('Invalid routine');
  return { revision: r.revision, ...parseRoutineContent(r) };
}

/** Parses revisionless suggestion content with the same day and exercise contract. */
function parseRoutineContent(value: unknown): RoutineContent {
  const r = record(value);
  if (!Array.isArray(r.days)) throw new Error('Invalid routine content');
  return {
    title: optionalText(r.title), instructions: optionalText(r.instructions),
    ...(typeof r.reviewOn === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(r.reviewOn) ? { reviewOn: r.reviewOn } : {}),
    days: r.days.map((item: unknown) => {
      const d = record(item);
      if (!Array.isArray(d.exercises)) throw new Error('Invalid day');
      return { name: optionalText(d.name), instructions: optionalText(d.instructions), exercises: d.exercises.map(parseExercise) };
    }),
  };
}

export function parseSuggestion(value: unknown): RoutineSuggestion {
  const data = record(value);
  if (typeof data.id !== 'string' || !GUID.test(data.id) || data.state !== 1 ||
      (data.generator !== 'gemini' && data.generator !== 'template') || typeof data.notice !== 'string')
    throw new Error('Invalid suggestion');
  return { id: data.id, state: data.state, generator: data.generator, notice: data.notice, draft: parseRoutineContent(data.draft) };
}

export function useGenerateRoutineSuggestion(studentId: number) {
  const { session } = useSession();
  return useMutation({ mutationFn: async (brief: RoutineAiBrief) =>
    parseSuggestion(await session.privatePost(`/students/${studentId}/routine/ai-suggestions`, brief)) });
}

export function useDiscardRoutineSuggestion(studentId: number) {
  const { session } = useSession();
  return useMutation({ mutationFn: async (id: string) => {
    if (!GUID.test(id)) throw new Error('Invalid suggestion identifier');
    await session.privatePost(`/students/${studentId}/routine/ai-suggestions/${id}/discard`, undefined);
  } });
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** Trainer read of a student's published routine (GET /api/students/{id}/routine). */
export function useStudentRoutine(studentId: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['routines', 'student', ...identity, studentId],
    queryFn: async ({ signal }) => parseRoutineEnvelope(await session.privateGet(`/students/${studentId}/routine`, signal)),
    enabled: enabled && Number.isSafeInteger(studentId) && studentId > 0,
    staleTime: 0,
  });
}

/** Student read of their own routine (GET /api/student/me/routine). */
export function useMyRoutine() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['routines', 'me', ...identity],
    queryFn: async ({ signal }) => parseRoutineEnvelope(await session.privateGet('/student/me/routine', signal)),
  });
}

export function useRoutineProgress(revision: string) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const queryClient = useQueryClient();
  const queryKey = ['routines', 'progress', ...identity, revision];
  const path = `/student/me/routine/${revision}/progress`;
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

/** Publishes the whole routine with the expected revision (PUT); a stale revision returns 409 and nothing is overwritten. */
export function usePublishRoutine(studentId: number) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const identity = useIdentityKey();
  return useMutation({
    mutationFn: async (body: PublishRoutine) => {
      const routine = parseRoutineEnvelope(await session.privatePut(`/students/${studentId}/routine`, body));
      if (!routine) throw new Error('Missing routine');
      return routine;
    },
    onSuccess: (routine) => {
      queryClient.setQueryData(['routines', 'student', ...identity, studentId], routine);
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
