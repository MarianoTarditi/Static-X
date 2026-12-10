/** Numeric AccountRole values as serialized by the API (machine contract). */
export const Role = { GymAdmin: 1, Trainer: 2, Student: 3, SuperAdmin: 4 } as const;
export type TenantRole = 1 | 2 | 3;
export type RoleValue = TenantRole | 4;

/** Spanish, user-facing role labels. */
export function roleLabel(role: RoleValue | null): string {
  switch (role) {
    case Role.GymAdmin: return 'Administrador';
    case Role.Trainer: return 'Entrenador';
    case Role.Student: return 'Alumno';
    case Role.SuperAdmin: return 'Administrador de la plataforma';
    default: return 'Cuenta personal';
  }
}
