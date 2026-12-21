import { useState } from 'react';
import { ConfirmDialog, Field, Icon } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { EMAIL_REGISTERED } from '../labels';
import styles from '../screens/Platform.module.css';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Changes the email of a pending gym administrator and sends a new invitation to it. */
export function ChangeAdminEmailModal({ currentEmail, busy, onCancel, onSubmit }: {
  currentEmail: string; busy: boolean; onCancel: () => void; onSubmit: (email: string) => Promise<void>;
}) {
  const [email, setEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  const submit = async () => {
    const mail = email.trim();
    if (!EMAIL.test(mail) || mail.length > 256) { setError('Ingresá un correo válido. Por ejemplo: agustina@fenixtraining.com.ar'); return; }
    try {
      await onSubmit(mail);
    } catch (failure) {
      if (isAbort(failure)) return;
      setError(failure instanceof ApiError && failure.code === 'email-registered' ? EMAIL_REGISTERED
        : failure instanceof ApiError && failure.status === 409 ? 'El administrador ya aceptó la invitación, así que no se puede cambiar el correo.'
          : failure instanceof ApiError && failure.status === 400 ? 'Ingresá un correo válido, sin nombre ni espacios.'
            : failure instanceof ApiError && failure.status === 503 ? 'El envío de invitaciones no está disponible en este momento.'
              : errorMessage(failure));
    }
  };
  return (
    <ConfirmDialog open title="Cambiar correo del administrador" busy={busy} busyLabel="Cambiando…" confirmLabel="Cambiar y reenviar" confirmIcon="mail"
      description={`La invitación enviada a ${displayEmail(currentEmail)} deja de funcionar y le mandamos una nueva al correo que ingreses.`}
      onCancel={onCancel} onConfirm={() => void submit()}>
      <form noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <Field label="Correo nuevo" type="email" autoComplete="off" value={email} maxLength={256} error={error ?? undefined}
          hint="Con este correo va a ingresar a Static-X." onChange={(event) => { setEmail(event.target.value); setError(null); }} />
      </form>
    </ConfirmDialog>
  );
}

/** Confirms the logical deletion of a suspended gym. */
export function DeleteGymModal({ open, gymName, busy, onCancel, onConfirm }: {
  open: boolean; gymName: string; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <ConfirmDialog open={open} title={`¿Eliminar ${gymName}?`} busy={busy} busyLabel="Eliminando…" onCancel={onCancel} onConfirm={onConfirm}
      confirmLabel="Eliminar gimnasio" confirmIcon="close" tone="danger">
      <ul className={styles.checks}>
        <li className={styles.bad}><Icon name="ban" /><span>El gimnasio deja de aparecer en la plataforma y no se puede reanudar desde acá.</span></li>
        <li className={styles.info}><Icon name="infoCircle" /><span>Sus datos quedan guardados, pero nadie de su equipo vuelve a entrar.</span></li>
      </ul>
    </ConfirmDialog>
  );
}
