import { ConfirmDialog } from '@/components/ui';
import { fullName, type Student } from '../api';

interface StudentConfirmProps { student: Student | null; busy: boolean; error?: string | null; onCancel: () => void; onConfirm: () => void }

/** Confirms deactivating a ficha that never registered, listing its effects. */
export function DeactivateStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} tone="danger" busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Eliminar la ficha de ${fullName(student)}?` : ''} confirmLabel="Eliminar ficha" busyLabel="Eliminando…"
    effects={['La ficha dejará de aparecer en el listado.',
      'Se conserva su historial para auditoría.',
      'Si la ficha ya está asociada a una cuenta, no se podrá eliminar.']} />;
}

/** Confirms unenrolling a registered student, listing what changes and what is kept. */
export function UnenrollStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} tone="danger" busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Dar de baja a ${fullName(student)}?` : ''} confirmLabel="Dar de baja" busyLabel="Dando de baja…"
    effects={['Pierde el acceso a la app y su pase QR de ingreso deja de ser válido.',
      'Se conserva todo su historial: pagos, asistencias, rutinas y observaciones.',
      'Podés reactivarlo como alumno cuando quieras, con su cuenta de siempre.']} />;
}

/** Confirms reactivating an unenrolled student, listing what changes and what stays. */
export function ReactivateStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Reactivar a ${fullName(student)} como alumno?` : ''} confirmLabel="Reactivar alumno" busyLabel="Reactivando…"
    effects={['Va a poder volver a ingresar a la app con su cuenta de siempre.', 'No cambia su contraseña ni le enviamos una invitación nueva.']} />;
}
