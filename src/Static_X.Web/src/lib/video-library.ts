import type { Account } from '@/auth/session';
import { ApiError, safeError } from '@/lib/api';

export const VIDEO_PAGE_SIZE = 20;
export const VIDEO_PATH = '/routines/videos';
export const canViewVideos = (account: Account) => account.gymId !== null && (account.role === 2 || account.role === 3);
export type VideoCategory = 'exercise' | 'informational';
export interface LibraryVideo { id: string; revision: string; title: string; category: VideoCategory; description: string | null; length: number }
export type VideoWrite = { kind: 'upload'; body: FormData } | { kind: 'replace'; video: LibraryVideo; body: FormData } | { kind: 'delete'; video: LibraryVideo };
const guid = /^(?!00000000-0000-0000-0000-000000000000)[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function parseVideo(value: unknown): LibraryVideo {
  if (!value || typeof value !== 'object') throw new Error('Invalid video');
  const v = value as Record<string, unknown>;
  if (typeof v.id !== 'string' || !guid.test(v.id) || typeof v.revision !== 'string' || !guid.test(v.revision) ||
    typeof v.title !== 'string' || !v.title.trim() || v.title.length > 200 || !['exercise', 'informational'].includes(v.category as string) ||
    !(v.description === null || typeof v.description === 'string' && v.description.length <= 2000) ||
    !Number.isSafeInteger(v.length) || (v.length as number) <= 0 || (v.length as number) > 100000000) throw new Error('Invalid video');
  return { id: v.id, revision: v.revision, title: v.title, category: v.category as VideoCategory, description: v.description, length: v.length as number };
}

export function parseVideos(value: unknown): LibraryVideo[] {
  if (!value || typeof value !== 'object' || !('items' in value) || !Array.isArray(value.items) || value.items.length > VIDEO_PAGE_SIZE) throw new Error('Invalid catalog');
  const items = value.items.map(parseVideo);
  if (new Set(items.map((item) => item.id)).size !== items.length) throw new Error('Invalid catalog');
  return items;
}

export function validateVideoWrite(write: VideoWrite) {
  if (write.kind === 'delete') return;
  const file = write.body.get('file');
  if (!(file instanceof File) || file.size === 0) throw new Error('Seleccione un archivo MP4 que no esté vacío.');
  if (file.size > 100000000) throw new Error('Seleccione un archivo MP4 de hasta 100 MB (100.000.000 bytes).');
  if (write.kind === 'upload') {
    const title = write.body.get('title');
    const description = write.body.get('description');
    if (typeof title !== 'string' || !title.trim() || title.length > 200 ||
      !['exercise', 'informational'].includes(String(write.body.get('category'))) ||
      typeof description !== 'string' || description.length > 2000) throw new Error('Revise el título, la categoría y la descripción.');
  }
}

export function videoError(error: unknown, fallback: string) {
  if (error instanceof ApiError) {
    if (error.status === 403) return 'El acceso no está disponible. Actualice su sesión y consulte con la administración de su gimnasio sobre su membresía o la cobertura de pagos del alumno.';
    if (error.status === 400) return 'Revise los datos y seleccione un archivo MP4 válido. El servidor valida el contenido del archivo.';
    if (error.status === 404) return 'Este video ya no está disponible. Se actualizó el catálogo.';
    if (error.status === 409) return 'Este video cambió o se produjo un conflicto durante la carga. Revise el catálogo actualizado antes de intentar nuevamente.';
    if (error.status === 413) return 'El archivo es demasiado grande. Seleccione un MP4 de hasta 100 MB; el servidor intermediario puede aplicar un límite menor.';
  }
  return safeError(error, fallback);
}
