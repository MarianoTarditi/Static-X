import { useState, type FormEvent } from 'react';
import { Button, Modal } from '@/components/ui';
import { useSession } from '@/app/SessionProvider';
import { PasswordInput } from '@/features/auth/components/PasswordInput';
import { meetsPasswordPolicy } from '@/features/auth/password';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import styles from '../screens/Account.module.css';

/** Changes the password; the API then ends every session of the person, including this one. */
export function ChangePasswordModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { session } = useSession();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [repeat, setRepeat] = useState('');
  const [errors, setErrors] = useState<{ current?: string; next?: string; repeat?: string }>({});
  const [failure, setFailure] = useState<string>();
  const [busy, setBusy] = useState(false);

  const close = () => { setCurrent(''); setNext(''); setRepeat(''); setErrors({}); setFailure(undefined); onClose(); };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const found: typeof errors = {};
    if (!current) found.current = 'Ingresá tu contraseña actual.';
    if (!meetsPasswordPolicy(next)) found.next = 'La contraseña nueva todavía no cumple todos los requisitos.';
    if (repeat !== next) found.repeat = 'Las contraseñas no coinciden. Escribila de nuevo.';
    setErrors(found);
    if (found.current || found.next || found.repeat) return;
    setBusy(true); setFailure(undefined);
    try {
      await session.changePassword({ currentPassword: current, newPassword: next });
    } catch (error) {
      if (isAbort(error)) return;
      setFailure(error instanceof ApiError && error.status === 400
        ? 'La contraseña actual no es correcta o la nueva no cumple los requisitos.'
        : errorMessage(error));
      setBusy(false);
    }
  };

  return (
    <Modal open={open} onClose={close} busy={busy} title="Cambiar contraseña"
      description="Al guardarla se cierran tus sesiones en todos los dispositivos y volvés a entrar con la nueva."
      footer={<>
        <Button variant="secondary" onClick={close} disabled={busy}>Cancelar</Button>
        <Button variant="primary" type="submit" form="change-password-form" loading={busy}>{busy ? 'Cambiando contraseña…' : 'Cambiar contraseña'}</Button>
      </>}>
      <form id="change-password-form" className={styles.formStack} onSubmit={submit} noValidate>
        <PasswordInput label="Contraseña actual" autoComplete="current-password" value={current}
          onChange={(event) => setCurrent(event.target.value)} disabled={busy} error={errors.current} />
        <PasswordInput label="Contraseña nueva" autoComplete="new-password" value={next}
          onChange={(event) => setNext(event.target.value)} disabled={busy} showRules error={errors.next} />
        <PasswordInput label="Repetí la contraseña nueva" autoComplete="new-password" value={repeat}
          onChange={(event) => setRepeat(event.target.value)} disabled={busy} error={errors.repeat}
          matches={repeat.length > 0 && repeat === next} />
        {failure ? <p className={styles.err} role="alert">{failure}</p> : null}
      </form>
    </Modal>
  );
}
