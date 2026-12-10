import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { AuthLayout } from '@/components/layout/AuthLayout';
import { useSession } from '@/app/SessionProvider';
import { homePath, safeNext } from '@/app/routing';
import { usePageTitle } from '@/lib/usePageTitle';
import { LoginForm } from '../components/LoginForm';
import { SessionErrorScreen, SessionPendingScreen } from './SessionStatusScreens';

/** Sign-in container: drives the session and returns the person to where they were going. */
export function LoginScreen() {
  usePageTitle('Ingresar');
  const { session, state } = useSession();
  const location = useLocation();
  const navigate = useNavigate();
  const from = safeNext((location.state as { from?: unknown } | null)?.from);

  if (state.status === 'pending') return <SessionPendingScreen />;
  if (state.status === 'error') return <SessionErrorScreen message={state.message} />;
  if (state.status === 'authenticated') return <Navigate to={from ?? homePath(state.account)} replace />;

  return (
    <AuthLayout headline="Cobrás en la puerta." accent="Entrenan adentro."
      lead={<>Entrá para ver quién vino hoy, quién debe<br />y qué clase se está llenando.</>}>
      <LoginForm busy={state.busy} error={state.message} notice={state.notice}
        onSubmit={(input) => void session.login(input)} onForgot={() => navigate('/forgot-password')} />
    </AuthLayout>
  );
}
