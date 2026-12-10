import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { ApiError, errorMessage } from '@/lib/http';
import { GUID } from '@/lib/keys';

/* Contracts from BLL/DTOs/Students: VideoResponse, VideoListResponse, CreateVideoRequest (see Docs/VideoLibrary.md). */

export type VideoCategory = 'exercise' | 'informational';
export interface LibraryVideo { id: string; revision: string; title: string; category: VideoCategory; description: string | null; length: number }

export const VIDEO_PATH = '/routines/videos';
export const MAX_VIDEO_BYTES = 100_000_000;
export const LIST_PAGE_SIZE = 100;
/** The catalog has no total count, so pages are read until a short page (bounded). */
const MAX_PAGES = 20;

export const CATEGORY_LABEL: Record<VideoCategory, string> = { exercise: 'Ejercicio', informational: 'Informativo' };

export const contentUrl = (video: Pick<LibraryVideo, 'id'>) => `/api${VIDEO_PATH}/${encodeURIComponent(video.id)}/content`;

export function parseVideo(value: unknown): LibraryVideo {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid video');
  const v = value as Record<string, unknown>;
  if (typeof v.id !== 'string' || !GUID.test(v.id) || typeof v.revision !== 'string' || !GUID.test(v.revision) ||
    typeof v.title !== 'string' || !v.title.trim() || v.title.length > 200 || (v.category !== 'exercise' && v.category !== 'informational') ||
    !(v.description === null || v.description === undefined || (typeof v.description === 'string' && v.description.length <= 2000)) ||
    !Number.isSafeInteger(v.length) || (v.length as number) <= 0 || (v.length as number) > MAX_VIDEO_BYTES) throw new Error('Invalid video');
  return { id: v.id, revision: v.revision, title: v.title, category: v.category, description: (v.description as string | null | undefined) ?? null, length: v.length as number };
}

export function parseVideoPage(value: unknown): LibraryVideo[] {
  if (!value || typeof value !== 'object' || !('items' in value) || !Array.isArray(value.items) || value.items.length > LIST_PAGE_SIZE) throw new Error('Invalid catalog');
  return value.items.map(parseVideo);
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** Whole gym catalog (Trainer, or Student with live coverage). */
export function useVideos(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['videos', ...identity],
    queryFn: async ({ signal }) => {
      const all: LibraryVideo[] = [];
      for (let page = 1; page <= MAX_PAGES; page += 1) {
        const items = parseVideoPage(await session.privateGet(`${VIDEO_PATH}?page=${page}&pageSize=${LIST_PAGE_SIZE}`, signal));
        all.push(...items);
        if (items.length < LIST_PAGE_SIZE) break;
      }
      const seen = new Set<string>();
      return all.filter((video) => (seen.has(video.id) ? false : (seen.add(video.id), true)));
    },
    enabled,
  });
}

export interface UploadInput { title: string; category: VideoCategory; description: string; file: File }

/** Client-side checks mirroring the API limits; the server still validates the MP4 content. */
export function validateFile(file: File | null): string | null {
  if (!file) return 'Elegí un archivo MP4.';
  if (file.size === 0) return 'El archivo está vacío. Elegí otro MP4.';
  if (file.size > MAX_VIDEO_BYTES) return 'El archivo pesa más de 100 MB. Elegí un MP4 más liviano.';
  if (!/\.mp4$/i.test(file.name) && file.type !== 'video/mp4') return 'Solo se pueden subir archivos MP4.';
  return null;
}

/** Upload (POST multipart), replace content (PUT multipart) and delete (DELETE with the current revision). */
export function useVideoMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['videos'] });
  const upload = useMutation({
    mutationFn: async ({ input, onProgress }: { input: UploadInput; onProgress?: (fraction: number) => void }) => {
      const form = new FormData();
      form.append('title', input.title.trim());
      form.append('category', input.category);
      if (input.description.trim()) form.append('description', input.description.trim());
      form.append('file', input.file, input.file.name);
      return parseVideo(await session.privateUpload(VIDEO_PATH, 'POST', form, onProgress));
    },
    onSettled: refresh,
  });
  const replace = useMutation({
    mutationFn: async ({ video, file, onProgress }: { video: LibraryVideo; file: File; onProgress?: (fraction: number) => void }) => {
      const form = new FormData();
      form.append('file', file, file.name);
      const path = `${VIDEO_PATH}/${encodeURIComponent(video.id)}/content?expectedRevision=${encodeURIComponent(video.revision)}`;
      return parseVideo(await session.privateUpload(path, 'PUT', form, onProgress));
    },
    onSettled: refresh,
  });
  const remove = useMutation({
    mutationFn: async (video: LibraryVideo) => {
      await session.privateDelete(`${VIDEO_PATH}/${encodeURIComponent(video.id)}?expectedRevision=${encodeURIComponent(video.revision)}`);
    },
    onSettled: refresh,
  });
  return { upload, replace, remove };
}

/** Safe Spanish copy for video failures. */
export function videoError(error: unknown): string {
  if (error instanceof ApiError) {
    switch (error.status) {
      case 400: return 'El archivo no es un MP4 válido o faltan datos. Revisalo y probá de nuevo.';
      case 402: return 'Los videos están disponibles con la cuota al día.';
      case 403: return 'Tu cuenta no tiene acceso a la biblioteca de este gimnasio.';
      case 404: return 'Ese video ya no está en la biblioteca.';
      case 409: return 'El video cambió mientras lo editabas. Actualizamos la lista: revisala y probá de nuevo.';
      case 413: return 'El archivo es demasiado grande. Elegí un MP4 de hasta 100 MB.';
      default: break;
    }
  }
  return errorMessage(error);
}
