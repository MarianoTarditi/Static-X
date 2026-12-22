import { useState, type FormEvent, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { AuthLayout } from '@/components/layout/AuthLayout';
import form from '@/components/layout/AuthForm.module.css';
import { Button, Icon } from '@/components/ui';
import { useSession } from '@/app/SessionProvider';
import { homePath } from '@/app/routing';
import { membershipsKey } from '@/features/memberships/api';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { activateAccount } from '../api';
import { PasswordInput } from '../components/PasswordInput';
import { meetsPasswordPolicy } from '../password';
import { ACTIVATION_PREFIX, forgetFragmentToken, isActivationToken, takeFragmentToken } from '../tokens';
import { SessionErrorScreen, SessionPendingScreen } from './SessionStatusScreens';
import styles from './Activation.module.css';

type Phase = 'form' | 'done' | 'invalid' | 'accepted';

function Notice({ tone, children }: { tone: 'ok' | 'warn' | 'bad'; children: ReactNode }) {
  const icon = tone === 'ok' ? 'success' : tone === 'warn' ? 'triangle' : 'alert';
  const className = tone === 'ok' ? styles.notice : `${styles.notice} ${tone === 'warn' ? styles.warn : styles.bad}`;
  return <div className={className} role={tone === 'bad' ? 'alert' : 'status'}><Icon name={icon} /><p>{children}</p></div>;
}

/**
 * Invitation landing (`/activate#activation=<token>`): new people create their password; people who already
 * have an account sign in and accept. Activation never signs anyone in.
 */
export function ActivationScreen() {
  usePageTitle('Activá tu cuenta');
  const { session, state } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [token, setToken] = useState<string | null>(() => takeFragmentToken(ACTIVATION_PREFIX, isActivationToken));
  const [phase, setPhase] = useState<Phase>(() => (token ? 'form' : 'invalid'));
  const [password, setPassword] = useState('');
  const [repeat, setRepeat] = useState('');
  const [errors, setErrors] = useState<{ password?: string; repeat?: string }>({});
  const [failure, setFailure] = useState<string>();
  const [busy, setBusy] = useState(false);

  if (state.status === 'pending') return <SessionPendingScreen />;
  if (state.status === 'error') return <SessionErrorScreen message={state.message} />;

  const invalidate = () => { forgetFragmentToken(ACTIVATION_PREFIX); setToken(null); setPhase('invalid'); };

  const activate = async (event: FormEvent) => {
    event.preventDefault();
    if (!token) return;
    const next: typeof errors = {};
    if (!meetsPasswordPolicy(password)) next.password = 'La contraseña todavía no cumple todos los requisitos.';
    if (repeat !== password) next.repeat = 'Las contraseñas no coinciden. Escribila de nuevo.';
    setErrors(next);
    if (next.password || next.repeat) return;
    setBusy(true); setFailure(undefined);
    try {
      await activateAccount(token, password);
      forgetFragmentToken(ACTIVATION_PREFIX); setToken(null); setPassword(''); setRepeat(''); setPhase('done');
    } catch (error) {
      if (error instanceof ApiError && error.code === 'password-rejected') setErrors({ password: 'La contraseña no cumple los requisitos.' });
      else if (error instanceof ApiError && error.status === 400) invalidate();
      else setFailure('No pudimos activar tu cuenta. Revisá tu conexión y probá de nuevo: el enlace sigue sirviendo.');
    } finally { setBusy(false); }
  };

  const accept = async () => {
    if (!token) return;
    setBusy(true); setFailure(undefined);
    try {
      await session.privatePost('/account/activation/accept', { token });
      forgetFragmentToken(ACTIVATION_PREFIX); setToken(null);
      await queryClient.invalidateQueries({ queryKey: membershipsKey });
      setPhase('accepted');
    } catch (error) {
      if (error instanceof ApiError && error.status === 400) invalidate();
      else setFailure(errorMessage(error, 'No pudimos aceptar la invitación. Probá de nuevo: el enlace sigue sirviendo.'));
    } finally { setBusy(false); }
  };

  const loginTarget = { from: '/activate' };
  const signedIn = state.status === 'authenticated' ? state.account : null;
  let content: ReactNode;

  if (phase === 'done') {
    content = (
      <>
        <span className={styles.done} aria-hidden="true"><Icon name="check" /></span>
        <h2 className={form.title}>Cuenta activada.</h2>
        <p className={styles.intro}>Ya sos parte del equipo. Iniciá sesión con el correo de la invitación y tu contraseña nueva.</p>
        <Button variant="primary" className={styles.full} onClick={() => navigate('/login')}>Ir a iniciar sesión</Button>
      </>
    );
  } else if (phase === 'accepted' && signedIn) {
    content = (
      <>
        <span className={styles.done} aria-hidden="true"><Icon name="check" /></span>
        <h2 className={form.title}>Invitación aceptada.</h2>
        <p className={styles.intro}>Ya podés entrar a tu nuevo gimnasio. Elegilo cuando quieras desde el menú, en Cambiar de gimnasio.</p>
        <Button variant="primary" className={styles.full} onClick={() => navigate('/memberships')}>Elegir gimnasio</Button>
      </>
    );
  } else if (phase === 'invalid' || !token) {
    content = (
      <>
        <h2 className={form.title}>Este enlace ya no sirve.</h2>
        <Notice tone="warn">Puede que haya vencido (dura 24 horas) o que ya lo hayas usado. Si ya activaste tu cuenta, iniciá sesión. Si no, pedile a tu gimnasio que te reenvíe la invitación.</Notice>
        <Button variant="secondary" className={styles.full} onClick={() => navigate(signedIn ? homePath(signedIn) : '/login')}>
          {signedIn ? 'Ir al inicio' : 'Ir a iniciar sesión'}
        </Button>
      </>
    );
  } else if (signedIn) {
    content = (
      <>
        <h2 className={form.title}>Sumate a tu nuevo gimnasio.</h2>
        <p className={styles.intro}>Ya tenés cuenta en Static-X, así que no hace falta otra contraseña. Vas a poder cambiar de gimnasio desde el menú.</p>
        {failure ? <Notice tone="bad">{failure}</Notice> : null}
        <div className={styles.row2}>
          <Button variant="ghost" onClick={() => navigate(homePath(signedIn))} disabled={busy}>Ahora no</Button>
          <Button variant="primary" onClick={() => void accept()} loading={busy}>{busy ? 'Aceptando invitación…' : 'Aceptar invitación'}</Button>
        </div>
        <p className={styles.small}>
          Entraste como {signedIn.email}. ¿No sos vos?{' '}
          <button type="button" className={styles.linkButton} onClick={() => void session.logout()}>Cerrar sesión</button>
        </p>
      </>
    );
  } else {
    content = (
      <form onSubmit={activate} noValidate aria-busy={busy}>
        <h2 className={form.title}>Activá tu cuenta.</h2>
        <p className={styles.intro}>Creá una contraseña para aceptar la invitación.</p>
        {failure ? <Notice tone="bad">{failure}</Notice> : null}
        <PasswordInput fieldClassName={styles.field} label="Contraseña" autoComplete="new-password" value={password}
          onChange={(event) => setPassword(event.target.value)} disabled={busy} showRules error={errors.password} />
        <PasswordInput fieldClassName={styles.field} label="Repetí la contraseña" autoComplete="new-password" value={repeat}
          onChange={(event) => setRepeat(event.target.value)} disabled={busy} error={errors.repeat}
          matches={repeat.length > 0 && repeat === password} />
        <Button type="submit" variant="primary" className={styles.full} loading={busy}>
          {busy ? 'Activando tu cuenta…' : failure ? 'Probar de nuevo' : 'Activar cuenta'}
        </Button>
        <p className={styles.help}>
          El enlace sirve una sola vez y vence 24 horas después de enviado.<br />
          ¿Ya tenés cuenta en Static-X? <Link to="/login" state={loginTarget}>Iniciá sesión para aceptar</Link>
        </p>
      </form>
    );
  }

  return (
    <AuthLayout wide story={{ headline: 'Tu primer día', accent: 'empieza acá.', lead: 'Elegí tu contraseña y en un minuto estás adentro de tu gimnasio.' }}>
      {content}
    </AuthLayout>
  );
}
