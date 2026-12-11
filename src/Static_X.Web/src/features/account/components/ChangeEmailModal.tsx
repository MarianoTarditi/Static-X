import { useState, type FormEvent } from 'react';
import { Button, Field, Modal } from '@/components/ui';
import { useAccount, useSession } from '@/app/SessionProvider';
import { PasswordInput } from '@/features/auth/components/PasswordInput';
import { isAbort } from '@/lib/http';
import { confirmEmailError, EMAIL_MAX, requestEmailError, useRequestLoginEmailChange } from '../api';
import styles from '../screens/Account.module.css';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
/** The code is pasted from the new mailbox; bounded so an accidental paste of the whole email is rejected locally. */
const CODE_MAX = 128;

type Step = 'request' | 'confirm';

/**
 * Verified sign-in email change: request a code with the new address and the current password, then confirm it.
 * Confirmation revokes every earlier session, so the person signs in again with the new address.
 */
export function ChangeEmailModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const account = useAccount();
  const { session } = useSession();
  const request = useRequestLoginEmailChange();
  const [step, setStep] = useState<Step>('request');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  const [errors, setErrors] = useState<{ email?: string; password?: string; code?: string }>({});
  const [failure, setFailure] = useState<string>();
  const [confirming, setConfirming] = useState(false);
  const busy = request.isPending || confirming;
  const target = email.trim().toLocaleLowerCase('es-AR');

  const close = () => {
    setStep('request'); setEmail(''); setPassword(''); setCode(''); setErrors({}); setFailure(undefined); request.reset();
    onClose();
  };

  const sendCode = async (event?: FormEvent) => {
    event?.preventDefault();
    const found: typeof errors = {};
    if (!EMAIL.test(email.trim()) || email.trim().length > EMAIL_MAX) found.email = 'Ingresá un email válido. Por ejemplo: carla@gmail.com';
    else if (target === account.email.toLocaleLowerCase('es-AR')) found.email = 'Ese ya es tu correo de inicio de sesión.';
    if (!password) found.password = 'Ingresá tu contraseña actual.';
    setErrors(found);
    if (found.email || found.password) return;
    setFailure(undefined);
    try {
      await request.mutateAsync({ newEmail: email.trim(), currentPassword: password });
      setPassword('');
      setCode('');
      setStep('confirm');
    } catch (error) {
      if (!isAbort(error)) setFailure(requestEmailError(error));
    }
  };

  const confirm = async (event: FormEvent) => {
    event.preventDefault();
    const value = code.trim();
    if (!value || value.length > CODE_MAX) { setErrors({ code: 'Pegá el código que te mandamos al correo nuevo.' }); return; }
    setErrors({});
    setFailure(undefined);
    setConfirming(true);
    try {
      // On success the session ends here and the router shows the sign-in screen with a notice.
      await session.confirmLoginEmail(value, target);
    } catch (error) {
      if (!isAbort(error)) setFailure(confirmEmailError(error));
      setConfirming(false);
    }
  };

  const backToRequest = () => { setStep('request'); setCode(''); setErrors({}); setFailure(undefined); request.reset(); };

  return (
    <Modal open={open} onClose={close} busy={busy} title="Cambiar el correo de inicio de sesión"
      description={step === 'request'
        ? 'Te mandamos un código al correo nuevo. Hasta que lo confirmes, seguís entrando con el actual.'
        : `Pegá el código que te mandamos a ${target}. Vence en 30 minutos.`}
      footer={step === 'request' ? <>
        <Button variant="secondary" onClick={close} disabled={busy}>Cancelar</Button>
        <Button variant="primary" type="submit" form="login-email-request" loading={request.isPending}>{request.isPending ? 'Enviando código…' : 'Enviar código'}</Button>
      </> : <>
        <Button variant="secondary" onClick={backToRequest} disabled={busy}>Pedir otro código</Button>
        <Button variant="primary" type="submit" form="login-email-confirm" loading={confirming}>{confirming ? 'Confirmando…' : 'Confirmar correo'}</Button>
      </>}>
      {step === 'request' ? (
        <form id="login-email-request" className={styles.formStack} onSubmit={(event) => void sendCode(event)} noValidate>
          <Field label="Correo nuevo" type="email" autoComplete="email" inputMode="email" value={email} maxLength={EMAIL_MAX}
            disabled={busy} error={errors.email} onChange={(event) => setEmail(event.target.value)} />
          <PasswordInput label="Contraseña actual" autoComplete="current-password" value={password}
            onChange={(event) => setPassword(event.target.value)} disabled={busy} error={errors.password} />
          {failure ? <p className={styles.err} role="alert">{failure}</p> : null}
        </form>
      ) : (
        <form id="login-email-confirm" className={styles.formStack} onSubmit={(event) => void confirm(event)} noValidate>
          <Field label="Código" autoComplete="one-time-code" value={code} maxLength={CODE_MAX} disabled={busy} error={errors.code}
            spellCheck={false} onChange={(event) => setCode(event.target.value)}
            hint="Al confirmarlo se cierran tus sesiones en todos los dispositivos y volvés a entrar con el correo nuevo." />
          {failure ? <p className={styles.err} role="alert">{failure}</p> : null}
        </form>
      )}
    </Modal>
  );
}
