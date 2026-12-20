import type { BadgeTone } from '@/components/ui/Badge';
import type { IconName } from '@/components/ui/Icon';
import type { Administrator, SubscriptionOperation, SubscriptionStatus } from './api';

/** Spanish labels for the machine subscription statuses. */
export const STATUS: Record<SubscriptionStatus, { label: string; tone: BadgeTone }> = {
  Operational: { label: 'Operativo', tone: 'success' },
  Pending: { label: 'Pendiente', tone: 'info' },
  Suspended: { label: 'Suspendido', tone: 'danger' },
};

export const ENTRY: Record<string, { label: string; icon: IconName }> = {
  Payment: { label: 'Pago', icon: 'receipt' },
  Charge: { label: 'Cargo', icon: 'file' },
  Price: { label: 'Precio', icon: 'transfer' },
  Enable: { label: 'Habilitación', icon: 'checkBold' },
  Suspend: { label: 'Suspensión', icon: 'close' },
  Resume: { label: 'Reanudación', icon: 'play' },
};

export const ACTION_LABEL: Record<SubscriptionOperation['action'], string> = {
  Price: 'Cambio de precio', Enable: 'Habilitación', Suspend: 'Suspensión', Resume: 'Reanudación', Payment: 'Pago',
};

/** Two-letter gym mark: "Bulldog Box" → "BB". */
export function gymInitials(name: string) {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const letters = words.length >= 2 ? `${words[0]![0]}${words[1]![0]}` : name.trim().slice(0, 2);
  return letters.toLocaleUpperCase('es-AR') || '?';
}

/** Administrator membership state, from most to least blocking. */
export function adminState(admin: Administrator): { label: string; tone: BadgeTone } {
  if (admin.isBlocked) return { label: 'Bloqueado', tone: 'danger' };
  if (!admin.isAccepted) return { label: 'Pendiente de aceptación', tone: 'info' };
  if (!admin.isEnabled) return { label: 'Deshabilitado', tone: 'warning' };
  return { label: 'Aceptada', tone: 'success' };
}

/** Admitted, enabled, unblocked administrator with confirmed email: the Enable prerequisite. */
export const isReadyAdmin = (admin: Administrator) => admin.isAccepted && admin.isEnabled && !admin.isBlocked && admin.emailConfirmed;

/** Field error when a gym administrator email already belongs to a Static-X account. */
export const EMAIL_REGISTERED = 'Ese correo ya tiene una cuenta en Static-X. Usá otro.';
