import { useState } from 'react';
import { Button, Field, Modal } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import type { Invitation, Trainer } from '../api';
import styles from '../screens/Trainers.module.css';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

function newKey() {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
}

/** Invites a Trainer by email. One opaque request key per modal keeps retries idempotent. */
export function InviteTrainerModal({ onClose, onInvite }: { onClose: () => void; onInvite: (key: string, email: string) => Promise<void> }) {
  const [key] = useState(newKey);
  const [email, setEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async () => {
    const value = email.trim();
    if (!EMAIL.test(value) || value.length > 256) { setError('Ingresá un email válido. Por ejemplo: carla@gmail.com'); return; }
    setBusy(true);
    setFormError(null);
    try {
      await onInvite(key, value);
    } catch (caught) {
      if (isAbort(caught)) return;
      setFormError(caught instanceof ApiError && caught.status === 409
        ? 'Ese email ya tiene una cuenta o una invitación reciente. Si es una invitación pendiente, reenviala desde la lista cuando pase una hora.'
        : caught instanceof ApiError && caught.status === 400 ? 'Revisá el email: tiene que ser una dirección válida, sin nombre ni espacios.' : errorMessage(caught));
    } finally { setBusy(false); }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title="Invitar entrenador"
      description="Le llega un email con un link para crear su contraseña. Si no lo usa a tiempo, lo podés reenviar desde la lista."
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="mail" onClick={() => void submit()} loading={busy}>{busy ? 'Enviando…' : 'Enviar invitación'}</Button>
      </>}>
      <form className={styles.stack} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <Field label="Email" type="email" autoComplete="off" maxLength={256} value={email} error={error ?? undefined}
          hint="El email con el que va a ingresar a Static-X." onChange={(event) => { setEmail(event.target.value); setError(null); }} />
        {formError ? <p className={styles.err} role="alert">{formError}</p> : null}
      </form>
    </Modal>
  );
}

/** Confirmation before pausing a Trainer's access. */
export function DeactivateTrainerModal({ trainer, busy, onCancel, onConfirm }: {
  trainer: Trainer | null; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <Modal open={trainer !== null} onClose={onCancel} busy={busy} title={trainer ? `¿Desactivar el acceso de ${displayEmail(trainer.email)}?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Cancelar</Button>
        <Button variant="danger" onClick={onConfirm} loading={busy}>{busy ? 'Desactivando…' : 'Desactivar acceso'}</Button>
      </>}>
      <ul className={styles.effects}>
        <li>Se cierra su sesión en todos los dispositivos y no puede volver a ingresar a este gimnasio.</li>
        <li>Si tenía una invitación pendiente, queda en pausa hasta que lo reactives.</li>
        <li>Su cuenta, sus datos y su acceso a otros gimnasios no cambian. Podés reactivarlo cuando quieras.</li>
      </ul>
    </Modal>
  );
}

/** Confirmation before revoking a pending invitation link. */
export function CancelInvitationModal({ invitation, busy, onCancel, onConfirm }: {
  invitation: Invitation | null; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <Modal open={invitation !== null} onClose={onCancel} busy={busy} title={invitation ? `¿Cancelar la invitación de ${displayEmail(invitation.email)}?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Volver</Button>
        <Button variant="danger" onClick={onConfirm} loading={busy}>{busy ? 'Cancelando…' : 'Cancelar invitación'}</Button>
      </>}>
      <ul className={styles.effects}>
        <li>El link que le enviamos deja de funcionar enseguida.</li>
        <li>No se borra la cuenta: podés invitarla de nuevo una hora después del último envío.</li>
        <li>Si el email ya le llegó, igual no va a poder activar la cuenta con ese link.</li>
      </ul>
    </Modal>
  );
}
