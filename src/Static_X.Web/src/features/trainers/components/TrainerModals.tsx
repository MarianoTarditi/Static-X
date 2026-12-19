import { useState, type FormEvent } from 'react';
import { Button, ConfirmDialog, Field, Modal, useToast } from '@/components/ui';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { displayEmail } from '@/features/students/api';
import { trainerName, useRenameTrainer, type Invitation, type Trainer } from '../api';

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

/** Spanish message for a failed trainer rename; 409 means the person also belongs to another gym. */
export function renameTrainerError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 400) return `Completá nombre y apellido, de hasta ${NAME_MAX} caracteres cada uno.`;
    if (error.status === 404) return 'No encontramos a este entrenador. Actualizá la lista y probá de nuevo.';
    if (error.status === 409) return 'La persona pertenece a otro gimnasio, así que no podés editar su nombre. Pedile que lo cambie desde Mi cuenta.';
  }
  return errorMessage(error);
}

const NAME_MAX = 100;

/** Form dialog to set or correct a Trainer's first and last name. */
export function RenameTrainerModal({ trainer, onClose }: { trainer: Trainer; onClose: () => void }) {
  const toast = useToast();
  const rename = useRenameTrainer();
  const [firstName, setFirstName] = useState(trainer.firstName);
  const [lastName, setLastName] = useState(trainer.lastName);
  const [error, setError] = useState<string>();
  const first = firstName.trim();
  const last = lastName.trim();
  const dirty = first !== trainer.firstName || last !== trainer.lastName;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!first || !last || first.length > NAME_MAX || last.length > NAME_MAX) {
      setError(`Completá nombre y apellido, de hasta ${NAME_MAX} caracteres cada uno.`);
      return;
    }
    setError(undefined);
    try {
      await rename.mutateAsync({ accountId: trainer.accountId, firstName: first, lastName: last });
      toast({ tone: 'success', title: 'Nombre actualizado', description: `Ahora se muestra como ${first} ${last}.` });
      onClose();
    } catch (failure) {
      if (!isAbort(failure)) setError(renameTrainerError(failure));
    }
  };

  return (
    <Modal open onClose={onClose} busy={rename.isPending} title="Editar nombre"
      description={`Cuenta de ${displayEmail(trainer.email)}. El cambio se ve en todo el gimnasio.`}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={rename.isPending}>Cancelar</Button>
        <Button variant="primary" type="submit" form="rename-trainer-form" disabled={!dirty} loading={rename.isPending}>
          {rename.isPending ? 'Guardando…' : 'Guardar nombre'}</Button>
      </>}>
      <form id="rename-trainer-form" onSubmit={(event) => void submit(event)} noValidate>
        <Field label="Nombre" value={firstName} maxLength={NAME_MAX} required autoComplete="off" disabled={rename.isPending}
          onChange={(event) => { setFirstName(event.target.value); setError(undefined); }} />
        <Field label="Apellido" value={lastName} maxLength={NAME_MAX} required autoComplete="off" disabled={rename.isPending}
          onChange={(event) => { setLastName(event.target.value); setError(undefined); }} error={error} />
      </form>
    </Modal>
  );
}
