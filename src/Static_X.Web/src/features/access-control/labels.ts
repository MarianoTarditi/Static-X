/** Spanish, user-facing labels for the permission catalog. */
export const MODULE_LABEL: Record<number, string> = {
  1: 'Alumnos', 2: 'Cobros', 3: 'Recepción', 4: 'Rutinas', 5: 'Invitaciones', 6: 'Auditoría',
};
export const MODULE_HINT: Record<number, string> = {
  1: 'Ver fichas y perfiles de alumnos.',
  2: 'Ver cuotas y registrar cobros.',
  3: 'Registrar ingresos en recepción.',
  4: 'Ver, crear, editar y eliminar rutinas.',
  5: 'Ver, enviar y cancelar invitaciones de alumnos.',
  6: 'Consultar la auditoría de cobros y de sesiones.',
};
export const ACTION_LABEL: Record<number, string> = {
  1: 'Consultar', 2: 'Alta', 3: 'Modificación', 4: 'Baja', 5: 'Total',
};
export const ACTIONS = [1, 2, 3, 4, 5] as const;
