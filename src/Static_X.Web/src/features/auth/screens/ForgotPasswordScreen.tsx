import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { AuthLayout } from '@/components/layout/AuthLayout';
import form from '@/components/layout/AuthForm.module.css';
import { Button, Field } from '@/components/ui';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { requestPasswordReset } from '../api';

/** Asks for a recovery link. The confirmation never reveals whether the account exists. */
export function ForgotPasswordScreen() {
  usePageTitle('Recuperar contraseña');
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [fieldError, setFieldError] = useState<string>();
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const trimmed = email.trim();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmed)) { setFieldError('Ingresá un correo válido. Por ejemplo: usuario@ejemplo.com'); return; }
    setFieldError(undefined); setError(undefined); setBusy(true);
    try {
      await requestPasswordReset(trimmed);
      setSent(true);
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 400
        ? 'Revisá el correo e intentá de nuevo.'
        : errorMessage(failure, 'No pudimos enviar el enlace. Probá de nuevo en un momento.'));
    } finally { setBusy(false); }
  };

  const back = <button type="button" className={`${form.link} ${form.back}`} onClick={() => navigate('/login')}>← Volver a iniciar sesión</button>;

  return (
    <AuthLayout headline="Cobrás en la puerta." accent="Entrenan adentro." lead="Te mandamos un enlace para que vuelvas a entrar.">
      {sent ? (
        <>
          <h2 className={form.title}>Revisá tu correo.</h2>
          <p className={form.notice} role="status">Si hay una cuenta con ese correo, te van a llegar las instrucciones para restablecer la contraseña. El enlace vence en 30 minutos.</p>
          {back}
        </>
      ) : (
        <form onSubmit={submit} noValidate aria-busy={busy}>
          <h2 className={form.title}>¿Olvidaste tu contraseña?</h2>
          <p className={form.intro}>Ingresá el correo de tu cuenta y te mandamos un enlace para crear una contraseña nueva.</p>
          <Field className={form.field} label="Correo electrónico" type="email" autoComplete="username" placeholder="usuario@ejemplo.com"
            value={email} onChange={(event) => setEmail(event.target.value)} disabled={busy} error={fieldError} />
          <Button type="submit" variant="primary" className={form.full} loading={busy}>{busy ? 'Enviando enlace…' : 'Enviar enlace'}</Button>
          {error ? <p className={form.err} role="alert">{error}</p> : null}
          {back}
        </form>
      )}
    </AuthLayout>
  );
}
