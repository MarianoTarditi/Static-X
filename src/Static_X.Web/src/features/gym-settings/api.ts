import { useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { parsePrice, type PassPrice } from '@/features/payments/api';
import { ApiError, errorMessage } from '@/lib/http';

/*
 * Contracts from BLL/DTOs/Gyms (GymProfileSettings*, GymPlan*, ScheduleGymPlanPriceRequest, StudentPaymentSettings,
 * GymSetup*) and BLL/DTOs/Students (StudentImport*). See Docs/GymProfileSettings.md, GymLogo.md, GymPlans.md, GymSetup.md.
 */

export interface GymProfile {
  displayName: string | null; effectiveDisplayName: string; address: string | null; phone: string | null; contactEmail: string | null;
}
export type GymProfileInput = Omit<GymProfile, 'effectiveDisplayName'>;
export interface GymPlan { id: number; name: string; description: string | null; archivedAt: string | null; weeklyBookingLimit?: number }
interface PlanInput { name: string; description: string | null; weeklyBookingLimit?: number | null }
export interface StudentPaymentSettings { enrollmentFeeCents: number; cashDiscountBasisPoints: number }

/** Setup cursor values, in order (machine contract, English). */
export const SETUP_STEPS = ['Profile', 'Plans', 'Payments', 'Review', 'Completed'] as const;
export type SetupStep = (typeof SETUP_STEPS)[number];
export interface GymSetup { step: SetupStep; updatedAt: string | null }

/** StudentImportResult.Status values (machine contract). */
export const IMPORT_STATUSES = ['Ready', 'Created', 'AlreadyExists', 'DuplicateInFile', 'InvalidName', 'InvalidEmail'] as const;
export type ImportStatus = (typeof IMPORT_STATUSES)[number];
export interface ImportRow { row: number; firstName: string | null; lastName: string | null; email: string | null; status: ImportStatus; studentId: number | null }
export interface ImportResponse { rows: ImportRow[]; previewToken: string | null }

export const PROFILE_PATH = '/gym/settings/profile';
export const LOGO_PATH = '/gym/settings/profile/logo';
export const PLANS_PATH = '/gym/settings/plans';
export const STUDENT_PAYMENTS_PATH = '/gym/settings/student-payments';
export const SETUP_PATH = '/gym/settings/setup';
export const IMPORT_PATH = '/students/import';

/** Server limits mirrored for early, friendly validation; the API still decides. */
export const LIMITS = {
  displayName: 120, address: 240, phone: 40, contactEmail: 254, planName: 100, planDescription: 500,
  logoBytes: 1_048_576, importBytes: 1_048_576, maxPriceCents: 10_000_000_000, maxEnrollmentFeeCents: 10_000_000_000,
  maxCashDiscountBasisPoints: 9_999,
} as const;
const PAGE_SIZE = 50;
const MAX_PAGES = 20;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const optionalText = (value: unknown, max: number) => {
  if (value === null || value === undefined) return null;
  if (typeof value !== 'string' || value.length > max) throw new Error('Invalid text');
  return value;
};
const timestamp = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};
const optionalTimestamp = (value: unknown) => (value === null || value === undefined ? null : timestamp(value));

export function parseProfile(value: unknown): GymProfile {
  const p = record(value);
  if (typeof p.effectiveDisplayName !== 'string' || !p.effectiveDisplayName.trim()) throw new Error('Invalid profile');
  return {
    displayName: optionalText(p.displayName, LIMITS.displayName), effectiveDisplayName: p.effectiveDisplayName,
    address: optionalText(p.address, LIMITS.address), phone: optionalText(p.phone, LIMITS.phone),
    contactEmail: optionalText(p.contactEmail, LIMITS.contactEmail),
  };
}

export function parsePlan(value: unknown): GymPlan {
  const p = record(value);
  if (!Number.isSafeInteger(p.id) || (p.id as number) <= 0 || typeof p.name !== 'string' || !p.name.trim() || p.name.length > LIMITS.planName) {
    throw new Error('Invalid plan');
  }
  const limit = p.weeklyBookingLimit;
  if (limit != null && (typeof limit !== 'number' || !Number.isInteger(limit) || limit < 1 || limit > 2_147_483_647)) throw new Error('Invalid booking limit');
  return { id: p.id as number, name: p.name, description: optionalText(p.description, LIMITS.planDescription), archivedAt: optionalTimestamp(p.archivedAt),
    ...(limit == null ? {} : { weeklyBookingLimit: limit }) };
}

export function parseStudentPayments(value: unknown): StudentPaymentSettings {
  const s = record(value);
  if (!Number.isSafeInteger(s.enrollmentFeeCents) || (s.enrollmentFeeCents as number) < 0 || (s.enrollmentFeeCents as number) > LIMITS.maxEnrollmentFeeCents ||
    !Number.isSafeInteger(s.cashDiscountBasisPoints) || (s.cashDiscountBasisPoints as number) < 0 ||
    (s.cashDiscountBasisPoints as number) > LIMITS.maxCashDiscountBasisPoints) throw new Error('Invalid settings');
  return { enrollmentFeeCents: s.enrollmentFeeCents as number, cashDiscountBasisPoints: s.cashDiscountBasisPoints as number };
}

export function parseSetup(value: unknown): GymSetup {
  const s = record(value);
  if (!(SETUP_STEPS as readonly unknown[]).includes(s.step)) throw new Error('Invalid setup');
  return { step: s.step as SetupStep, updatedAt: optionalTimestamp(s.updatedAt) };
}

export function parseImport(value: unknown, expectToken: boolean): ImportResponse {
  const r = record(value);
  if (!Array.isArray(r.rows) || r.rows.length === 0 || r.rows.length > 200) throw new Error('Invalid import');
  const rows = r.rows.map((item: unknown): ImportRow => {
    const row = record(item);
    if (!Number.isSafeInteger(row.row) || (row.row as number) < 2 || !(IMPORT_STATUSES as readonly unknown[]).includes(row.status)) throw new Error('Invalid import row');
    const studentId = row.studentId === null || row.studentId === undefined ? null : row.studentId;
    if (studentId !== null && (!Number.isSafeInteger(studentId) || (studentId as number) <= 0)) throw new Error('Invalid import row');
    return {
      row: row.row as number, firstName: optionalText(row.firstName, 320), lastName: optionalText(row.lastName, 320),
      email: optionalText(row.email, 320), status: row.status as ImportStatus, studentId: studentId as number | null,
    };
  });
  const token = r.previewToken === null || r.previewToken === undefined ? null : r.previewToken;
  if (expectToken ? typeof token !== 'string' || !token : token !== null) throw new Error('Invalid import token');
  return { rows, previewToken: token as string | null };
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

export const settingsKey = ['gym-settings'] as const;
export const PROFILE_MUTATION = ['gym-settings', 'save-profile'] as const;
export const STUDENT_PAYMENTS_MUTATION = ['gym-settings', 'save-student-payments'] as const;

export function useGymProfile() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: [...settingsKey, 'profile', ...identity],
    queryFn: async ({ signal }) => parseProfile(await session.privateGet(PROFILE_PATH, signal)),
  });
}

export function useStudentPaymentSettings() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: [...settingsKey, 'student-payments', ...identity],
    queryFn: async ({ signal }) => parseStudentPayments(await session.privateGet(STUDENT_PAYMENTS_PATH, signal)),
  });
}

export function useGymSetup() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: [...settingsKey, 'setup', ...identity],
    queryFn: async ({ signal }) => parseSetup(await session.privateGet(SETUP_PATH, signal)),
  });
}

/** Whole plan catalog (keyset pages of 50 by id, bounded), optionally including archived plans. */
export function usePlans(includeArchived: boolean) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: [...settingsKey, 'plans', ...identity, includeArchived],
    queryFn: async ({ signal }) => {
      const all: GymPlan[] = [];
      let afterId = 0;
      for (let page = 0; page < MAX_PAGES; page += 1) {
        const value = await session.privateGet(`${PLANS_PATH}?afterId=${afterId}${includeArchived ? '&includeArchived=true' : ''}`, signal);
        if (!Array.isArray(value) || value.length > PAGE_SIZE) throw new Error('Invalid plans');
        const items = value.map(parsePlan);
        all.push(...items);
        if (items.length < PAGE_SIZE) break;
        afterId = items[items.length - 1]!.id;
      }
      return all;
    },
  });
}

async function readPlanPrices(session: ReturnType<typeof useSession>['session'], planId: number, signal: AbortSignal) {
  const all: PassPrice[] = [];
  let after: string | null = null;
  for (let page = 0; page < MAX_PAGES; page += 1) {
    const value = await session.privateGet(`${PLANS_PATH}/${planId}/prices${after ? `?after=${after}` : ''}`, signal);
    if (!Array.isArray(value) || value.length > PAGE_SIZE) throw new Error('Invalid plan prices');
    const items = value.map(parsePrice);
    all.push(...items);
    if (items.length < PAGE_SIZE) break;
    after = items[items.length - 1]!.effectiveFrom;
  }
  return all.sort((a, b) => a.effectiveFrom.localeCompare(b.effectiveFrom));
}

/** Price history of every listed plan, oldest first (one query per plan). */
export function usePlanPrices(planIds: number[]) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({
    queries: planIds.map((planId) => ({
      queryKey: [...settingsKey, 'plan-prices', ...identity, planId],
      queryFn: ({ signal }: { signal: AbortSignal }) => readPlanPrices(session, planId, signal),
    })),
  });
}

/** Profile, payment adjustments, plan catalog, plan prices, setup cursor and logo writes (CSRF). */
export function useSettingsMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: settingsKey });
  const saveProfile = useMutation({
    mutationKey: PROFILE_MUTATION,
    mutationFn: async (input: GymProfileInput) => parseProfile(await session.privatePut(PROFILE_PATH, input)),
    onSuccess: refresh,
  });
  const saveStudentPayments = useMutation({
    mutationKey: STUDENT_PAYMENTS_MUTATION,
    mutationFn: async (input: StudentPaymentSettings) => parseStudentPayments(await session.privatePut(STUDENT_PAYMENTS_PATH, input)),
    onSuccess: () => {
      void refresh();
      void queryClient.invalidateQueries({ queryKey: ['payments'] });
    },
  });
  const createPlan = useMutation({
    mutationFn: async (input: PlanInput) => parsePlan(await session.privatePost(PLANS_PATH, input)),
    onSuccess: refresh,
  });
  const updatePlan = useMutation({
    mutationFn: async ({ planId, input }: { planId: number; input: PlanInput }) =>
      parsePlan(await session.privatePut(`${PLANS_PATH}/${planId}`, input)),
    onSuccess: refresh,
  });
  const archivePlan = useMutation({
    mutationFn: async (planId: number) => { await session.privateDelete(`${PLANS_PATH}/${planId}`); },
    onSuccess: refresh,
  });
  const schedulePrice = useMutation({
    mutationFn: async ({ planId, amountCents, effectiveFrom }: { planId: number; amountCents: number; effectiveFrom: string }) => {
      await session.privatePost(`${PLANS_PATH}/${planId}/prices`, { amountCents, effectiveFrom });
    },
    onSettled: refresh,
  });
  const saveSetup = useMutation({
    mutationFn: async (step: SetupStep) => parseSetup(await session.privatePut(SETUP_PATH, { step })),
    onSuccess: (setup) => { queryClient.setQueriesData({ queryKey: [...settingsKey, 'setup'] }, setup); },
  });
  const uploadLogo = useMutation({
    mutationFn: async ({ file, onProgress }: { file: Blob; onProgress?: (fraction: number) => void }) => {
      await session.privateUpload(LOGO_PATH, 'PUT', file, onProgress);
    },
  });
  const removeLogo = useMutation({ mutationFn: async () => { await session.privateDelete(LOGO_PATH); } });
  return { saveProfile, saveStudentPayments, createPlan, updatePlan, archivePlan, schedulePrice, saveSetup, uploadLogo, removeLogo };
}

/** Excel import: preview (no writes, returns the token) and confirm with the same workbook bytes and token. */
export function useStudentImport() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const preview = useMutation({
    mutationFn: async ({ file, onProgress }: { file: File; onProgress?: (fraction: number) => void }) => {
      const form = new FormData();
      form.append('file', file, file.name);
      return parseImport(await session.privateUpload(`${IMPORT_PATH}/preview`, 'POST', form, onProgress), true);
    },
  });
  const confirm = useMutation({
    mutationFn: async ({ file, previewToken }: { file: File; previewToken: string }) => {
      const form = new FormData();
      form.append('file', file, file.name);
      form.append('previewToken', previewToken);
      return parseImport(await session.privateUpload(`${IMPORT_PATH}/confirm`, 'POST', form), false);
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: ['students'] });
      void queryClient.invalidateQueries({ queryKey: ['payments'] });
      void queryClient.invalidateQueries({ queryKey: ['dashboard'] });
    },
  });
  return { preview, confirm };
}

/** Safe Spanish copy for settings failures. */
export function settingsError(error: unknown, fallback?: string): string {
  if (error instanceof ApiError && error.status === 403) return 'Solo la administración del gimnasio puede cambiar la configuración.';
  return errorMessage(error, fallback);
}

export function logoError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 400) return 'El logo tiene que ser una imagen PNG, JPEG o WebP válida de hasta 1024 × 1024 píxeles.';
    if (error.status === 413) return 'El logo pesa más de 1 MB. Elegí una imagen más liviana.';
  }
  return settingsError(error);
}

export function importError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 400) return 'No pudimos leer el archivo. Usá la primera hoja con las columnas Nombre, Apellido y Correo electrónico y hasta 200 filas.';
    if (error.status === 409) return 'El archivo no coincide con la vista previa. Lo revisamos de nuevo: confirmá otra vez.';
    if (error.status === 413) return 'El archivo pesa más de 1 MB. Dividilo en archivos más chicos.';
  }
  return settingsError(error);
}
