import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';

/** StudentResponse contract (API property names are Spanish domain terms kept as-is). */
export interface Student { id: number; nombre: string; apellido: string; email: string; activo: boolean }
export interface StudentPage { items: Student[]; page: number; pageSize: number; totalCount: number }
export interface StudentInput { nombre: string; apellido: string; email: string }
export type StudentFilter = 'active' | 'inactive' | 'all';

export const STUDENT_PAGE_SIZE = 20;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}

export function parseStudent(value: unknown): Student {
  const s = record(value);
  if (!Number.isSafeInteger(s.id) || (s.id as number) <= 0 || typeof s.nombre !== 'string' || typeof s.apellido !== 'string' ||
    typeof s.email !== 'string' || typeof s.activo !== 'boolean') throw new Error('Invalid student');
  return { id: s.id as number, nombre: s.nombre, apellido: s.apellido, email: s.email, activo: s.activo };
}

export function parseStudentPage(value: unknown): StudentPage {
  const p = record(value);
  if (!Array.isArray(p.items) || !Number.isSafeInteger(p.page) || !Number.isSafeInteger(p.pageSize) || !Number.isSafeInteger(p.totalCount) ||
    (p.pageSize as number) < 1 || (p.totalCount as number) < 0) throw new Error('Invalid page');
  return { items: p.items.map(parseStudent), page: p.page as number, pageSize: p.pageSize as number, totalCount: p.totalCount as number };
}

/** Emails are stored normalized (upper case); show them in lower case for readability. */
export const displayEmail = (email: string) => email.toLocaleLowerCase('es-AR');

export const fullName = (student: Pick<Student, 'nombre' | 'apellido'>) => `${student.nombre} ${student.apellido}`.trim();

/** Builds the GET /api/students query string (page, pageSize, search, activo). */
export function studentListPath(options: { page: number; pageSize?: number; search?: string; filter: StudentFilter }) {
  const params = new URLSearchParams({ page: String(options.page), pageSize: String(options.pageSize ?? STUDENT_PAGE_SIZE) });
  const search = options.search?.trim();
  if (search) params.set('search', search);
  if (options.filter !== 'all') params.set('activo', String(options.filter === 'active'));
  return `/students?${params.toString()}`;
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

export function useStudents(options: { page: number; search: string; filter: StudentFilter }) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'list', ...identity, options.filter, options.search.trim(), options.page],
    queryFn: async ({ signal }) => parseStudentPage(await session.privateGet(studentListPath(options), signal)),
    placeholderData: keepPreviousData,
  });
}

/** Total count for a state filter (pageSize=1), used by the segmented control. */
export function useStudentCount(filter: Exclude<StudentFilter, 'all'>) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'count', ...identity, filter],
    queryFn: async ({ signal }) => parseStudentPage(await session.privateGet(studentListPath({ page: 1, pageSize: 1, filter }), signal)).totalCount,
  });
}

export function useStudent(id: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'detail', ...identity, id],
    queryFn: async ({ signal }) => parseStudent(await session.privateGet(`/students/${id}`, signal)),
    enabled: Number.isSafeInteger(id) && id > 0,
  });
}

/** Create, update, deactivate and reactivate; every success refreshes all student queries. */
export function useStudentMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['students'] });
  const create = useMutation({
    mutationFn: async (input: StudentInput) => parseStudent(await session.privatePost('/students', input)),
    onSuccess: refresh,
  });
  const update = useMutation({
    mutationFn: async ({ id, input }: { id: number; input: StudentInput }) => parseStudent(await session.privatePut(`/students/${id}`, input)),
    onSuccess: refresh,
  });
  const deactivate = useMutation({
    mutationFn: async (id: number) => parseStudent(await session.privatePatch(`/students/${id}/deactivate`)),
    onSuccess: refresh,
  });
  const reactivate = useMutation({
    mutationFn: async (id: number) => parseStudent(await session.privatePatch(`/students/${id}/reactivate`)),
    onSuccess: refresh,
  });
  return { create, update, deactivate, reactivate };
}
