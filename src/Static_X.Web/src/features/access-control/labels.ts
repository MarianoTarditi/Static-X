/** Spanish, user-facing labels for the permission catalog. */
export const MODULE_LABEL: Record<number, string> = {
  1: 'Alumnos', 2: 'Cobros', 3: 'Recepción', 4: 'Rutinas', 5: 'Invitaciones', 6: 'Auditoría',
};
export const MODULE_HINT: Record<number, string> = {
  1: 'Ver alumnos, fichas y perfiles. Crear o editar fichas es solo de administradores.',
  2: 'Consultar muestra cuotas y recibos; Alta registra pagos. Caja, tarifas, anulaciones y recaudación son solo de administradores.',
  3: 'Consultar muestra los ingresos y horarios de hoy; Alta registra ingresos; Modificación cambia el aviso de vencimiento.',
  4: 'Ver, crear, editar y eliminar rutinas desde la ficha del alumno.',
  5: 'Consultar muestra las invitaciones de alumnos; Alta las envía y reenvía; Baja las revoca.',
  6: 'Consultar la auditoría de cobros y de sesiones.',
};
export const ACTION_LABEL: Record<number, string> = {
  1: 'Consultar', 2: 'Alta', 3: 'Modificación', 4: 'Baja', 5: 'Total',
};
export const ACTIONS = [1, 2, 3, 4, 5] as const;
