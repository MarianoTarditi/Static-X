import { ConfirmDialog } from '@/components/ui';
import { fullName, type Student } from '../api';

interface StudentConfirmProps { student: Student | null; busy: boolean; error?: string | null; onCancel: () => void; onConfirm: () => void }

/** Confirms deactivating a ficha, listing its effects. */
export function DeactivateStudentDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} tone="danger" busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Desactivar la ficha de ${fullName(student)}?` : ''} confirmLabel="Desactivar ficha" busyLabel="Desactivando…"
    effects={['La ficha pasa a Inactivas y deja de aparecer en el listado principal.',
      'Si tiene cuenta en la app, no va a poder ingresar mientras siga inactiva.',
      'Sus datos se conservan: podés reactivarla cuando quieras.']} />;
}

/** Confirms restoring an app access the gym suspended, listing what changes and what stays. */
export function RestoreAccessDialog({ student, busy, error, onCancel, onConfirm }: StudentConfirmProps) {
  return <ConfirmDialog open={student !== null} busy={busy} error={error} onCancel={onCancel} onConfirm={onConfirm}
    title={student ? `¿Reactivar el acceso de ${fullName(student)} a la app?` : ''} confirmLabel="Reactivar acceso" busyLabel="Reactivando…"
    effects={['Va a poder volver a ingresar a la app con su cuenta de siempre.', 'No cambia su contraseña ni le enviamos una invitación nueva.']} />;
}
