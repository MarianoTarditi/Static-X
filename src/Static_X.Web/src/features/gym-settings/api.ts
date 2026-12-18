import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { ApiError, errorMessage } from '@/lib/http';

/*
 * Contracts from BLL/DTOs/Gyms (GymProfileSettings*, GymPlan*); GymPlan parsing is shared with the student roster.
 * See Docs/GymProfileSettings.md, GymLogo.md.
 */

export interface GymProfile {
  displayName: string | null; effectiveDisplayName: string; address: string | null; phone: string | null; contactEmail: string | null;
}
export type GymProfileInput = Omit<GymProfile, 'effectiveDisplayName'>;
export interface GymPlan { id: number; name: string; description: string | null; archivedAt: string | null; weeklyBookingLimit?: number }

export const PROFILE_PATH = '/gym/settings/profile';
export const LOGO_PATH = '/gym/settings/profile/logo';

/** Server limits mirrored for early, friendly validation; the API still decides. */
export const LIMITS = {
  displayName: 120, address: 240, phone: 40, contactEmail: 254, planName: 100, planDescription: 500,
  logoBytes: 1_048_576,
} as const;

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

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

export const settingsKey = ['gym-settings'] as const;
export const PROFILE_MUTATION = ['gym-settings', 'save-profile'] as const;

export function useGymProfile() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: [...settingsKey, 'profile', ...identity],
    queryFn: async ({ signal }) => parseProfile(await session.privateGet(PROFILE_PATH, signal)),
  });
}

/** Profile and logo writes (CSRF). */
export function useSettingsMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: settingsKey });
  const saveProfile = useMutation({
    mutationKey: PROFILE_MUTATION,
    mutationFn: async (input: GymProfileInput) => parseProfile(await session.privatePut(PROFILE_PATH, input)),
    onSuccess: refresh,
  });
  const uploadLogo = useMutation({
    mutationFn: async ({ file, onProgress }: { file: Blob; onProgress?: (fraction: number) => void }) => {
      await session.privateUpload(LOGO_PATH, 'PUT', file, onProgress);
    },
  });
  const removeLogo = useMutation({ mutationFn: async () => { await session.privateDelete(LOGO_PATH); } });
  return { saveProfile, uploadLogo, removeLogo };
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
