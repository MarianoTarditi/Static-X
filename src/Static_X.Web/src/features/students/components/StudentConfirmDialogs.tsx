import { ConfirmDialog } from '@/components/ui';
import { fullName, type Student } from '../api';

interface StudentConfirmProps { student: Student | null; busy: boolean; error?: string | null; onCancel: () => void; onConfirm: () => void }

/** Confirms deactivating a ficha that never registered, listing its effects. */
export function DeactivateStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} tone="danger" busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Desactivar la ficha de ${fullName(student)}?` : ''} confirmLabel="Desactivar ficha" busyLabel="Desactivando…"
    effects={['La ficha pasa a Inactivas y sale del listado de activas.',
      'No se le pueden registrar pagos ni ingresos en la recepción.',
      'Se conservan sus pagos y su historial. Podés reactivarla cuando quieras.']} />;
}

/** Confirms the logical deletion of an account-free ficha, listing its effects. */
export function DeleteStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} tone="danger" busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Eliminar la ficha de ${fullName(student)}?` : ''} confirmLabel="Eliminar ficha" busyLabel="Eliminando…"
    effects={['La ficha desaparece de todos los listados y no se puede reactivar.',
      'Sus pagos registrados se conservan en el historial.',
      'Usalo para fichas cargadas por error. Si solo dejó de venir, desactivala.']} />;
}

/** Confirms unenrolling a registered student, listing what changes and what is kept. */
export function UnenrollStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} tone="danger" busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Dar de baja a ${fullName(student)}?` : ''} confirmLabel="Dar de baja" busyLabel="Dando de baja…"
    effects={[student ? `${fullName(student)} ya no va a poder entrar a la app y su ficha queda inactiva.` : '',
      'No se le pueden registrar pagos ni ingresos en la recepción mientras esté dado de baja.',
      'Se conserva todo su historial: pagos, asistencias, rutinas y observaciones.',
      'Podés reactivarlo como alumno cuando quieras, con su cuenta de siempre.']} />;
}

/** Confirms reactivating an unenrolled student, listing what changes and what stays. */
export function ReactivateStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Reactivar a ${fullName(student)} como alumno?` : ''} confirmLabel="Reactivar alumno" busyLabel="Reactivando…"
    effects={['Va a poder volver a ingresar a la app con su cuenta de siempre.', 'Su ficha vuelve a estar activa.', 'No cambia su contraseña ni le enviamos una invitación nueva.']} />;
}
