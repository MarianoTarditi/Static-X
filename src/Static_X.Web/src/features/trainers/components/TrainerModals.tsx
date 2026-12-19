import { ConfirmDialog } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { trainerName, type Invitation, type Trainer } from '../api';

/** Confirmation before pausing a Trainer's access. */
export function DeactivateTrainerModal({ trainer, busy, error, onCancel, onConfirm }: {
  trainer: Trainer | null; busy: boolean; error?: string | null; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <ConfirmDialog open={trainer !== null} onCancel={onCancel} onConfirm={onConfirm} busy={busy} tone="danger" error={error}
      title={trainer ? `¿Desactivar el acceso de ${trainerName(trainer) || displayEmail(trainer.email)}?` : ''}
      confirmLabel="Desactivar acceso" busyLabel="Desactivando…"
      effects={['Se cierra su sesión en todos los dispositivos y no puede volver a ingresar a este gimnasio.',
        'Si tenía una invitación pendiente, queda en pausa hasta que lo reactives.',
        'Su cuenta, sus datos y su acceso a otros gimnasios no cambian. Podés reactivarlo cuando quieras.']} />
  );
}

/** Confirmation before revoking a pending invitation link. */
export function CancelInvitationModal({ invitation, busy, error, onCancel, onConfirm }: {
  invitation: Invitation | null; busy: boolean; error?: string | null; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <ConfirmDialog open={invitation !== null} onCancel={onCancel} onConfirm={onConfirm} busy={busy} tone="danger" cancelLabel="Volver" error={error}
      title={invitation ? `¿Revocar la invitación de ${displayEmail(invitation.email)}?` : ''}
      confirmLabel="Revocar invitación" busyLabel="Revocando…"
      effects={['El link que le enviamos deja de funcionar enseguida.',
        'No se borra la cuenta: podés invitarla de nuevo una hora después del último envío.',
        'Si el email ya le llegó, igual no va a poder activar la cuenta con ese link.']} />
  );
}
