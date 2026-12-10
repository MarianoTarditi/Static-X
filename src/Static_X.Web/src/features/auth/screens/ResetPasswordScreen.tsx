import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { AuthLayout } from '@/components/layout/AuthLayout';
import form from '@/components/layout/AuthForm.module.css';
import { Button } from '@/components/ui';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { resetPassword } from '../api';
import { PasswordInput } from '../components/PasswordInput';
import { meetsPasswordPolicy } from '../password';
import { RESET_PREFIX, forgetFragmentToken, isResetToken, takeFragmentToken } from '../tokens';

/** Opens from the e-mailed `#reset-password=` link; the token is read once and scrubbed from the URL. */
export function ResetPasswordScreen() {
  usePageTitle('Contraseña nueva');
  const navigate = useNavigate();
  const [token, setToken] = useState<string | null>(() => takeFragmentToken(RESET_PREFIX, isResetToken));
  const [password, setPassword] = useState('');
  const [fieldError, setFieldError] = useState<string>();
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(false);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!token) return;
    if (!meetsPasswordPolicy(password)) { setFieldError('La contraseña todavía no cumple todos los requisitos.'); return; }
    setFieldError(undefined); setError(undefined); setBusy(true);
    try {
      await resetPassword(token, password);
      forgetFragmentToken(RESET_PREFIX); setToken(null); setPassword(''); setDone(true);
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 400) {
        forgetFragmentToken(RESET_PREFIX); setToken(null);
        setError('El enlace venció o ya se usó. Pedí uno nuevo para crear tu contraseña.');
      } else setError(errorMessage(failure, 'No pudimos guardar la contraseña. Probá de nuevo: el enlace sigue sirviendo.'));
    } finally { setBusy(false); }
  };

  let content;
  if (done) {
    content = (
      <>
        <h2 className={form.title}>Contraseña actualizada.</h2>
        <p className={form.notice} role="status">Ya podés iniciar sesión con tu contraseña nueva.</p>
        <Button variant="primary" className={form.full} onClick={() => navigate('/login')}>Ir a iniciar sesión</Button>
      </>
    );
  } else if (!token) {
    content = (
      <>
        <h2 className={form.title}>Este enlace ya no sirve.</h2>
        <p className={form.err} role="alert">{error ?? 'Abrí el enlace completo del correo o pedí uno nuevo. Los enlaces vencen a los 30 minutos.'}</p>
        <Button variant="primary" className={form.full} onClick={() => navigate('/forgot-password')}>Pedir un enlace nuevo</Button>
        <button type="button" className={`${form.link} ${form.back}`} onClick={() => navigate('/login')}>← Volver a iniciar sesión</button>
      </>
    );
  } else {
    content = (
      <form onSubmit={submit} noValidate aria-busy={busy}>
        <h2 className={form.title}>Creá una contraseña nueva.</h2>
        <p className={form.intro}>Elegí una contraseña segura para tu cuenta de Static-X.</p>
        <PasswordInput fieldClassName={form.field} label="Contraseña nueva" autoComplete="new-password" value={password}
          onChange={(event) => setPassword(event.target.value)} disabled={busy} showRules error={fieldError} />
        <Button type="submit" variant="primary" className={form.full} loading={busy}>{busy ? 'Guardando contraseña…' : 'Guardar contraseña'}</Button>
        {error ? <p className={form.err} role="alert">{error}</p> : null}
      </form>
    );
  }

  return (
    <AuthLayout headline="Cobrás en la puerta." accent="Entrenan adentro." lead="Creá tu contraseña nueva y volvé a entrar.">
      {content}
    </AuthLayout>
  );
}
