import type { ReactNode } from 'react';
import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { useSession } from './SessionProvider';
import type { Account } from './session';
import { homePath } from './routing';
import { SessionPendingScreen, SessionErrorScreen } from '@/features/auth/screens/SessionStatusScreens';

/** Shows private routes only for a confirmed identity; anonymous visitors go to /login. */
export function RequireSession({ children }: { children?: ReactNode }) {
  const { state } = useSession();
  const location = useLocation();
  if (state.status === 'pending') return <SessionPendingScreen />;
  if (state.status === 'error') return <SessionErrorScreen message={state.message} />;
  if (state.status === 'anonymous') {
    return <Navigate to="/login" replace state={{ from: `${location.pathname}${location.search}` }} />;
  }
  return children ?? <Outlet />;
}

/** Restricts a route to accounts matching `allow`; others are sent to their landing route. */
export function RequireAccess({ allow, children }: { allow: (account: Account) => boolean; children?: ReactNode }) {
  const { state } = useSession();
  if (state.status !== 'authenticated') return null;
  if (!allow(state.account)) return <Navigate to={homePath(state.account)} replace />;
  return children ?? <Outlet />;
}

/** Public-only routes (login, recovery): a signed-in person goes to their landing route. */
export function RequireAnonymous({ children }: { children?: ReactNode }) {
  const { state } = useSession();
  if (state.status === 'pending') return <SessionPendingScreen />;
  if (state.status === 'error') return <SessionErrorScreen message={state.message} />;
  if (state.status === 'authenticated') return <Navigate to={homePath(state.account)} replace />;
  return children ?? <Outlet />;
}

/** Redirects "/" to the right landing route. */
export function HomeRedirect() {
  const { state } = useSession();
  if (state.status === 'authenticated') return <Navigate to={homePath(state.account)} replace />;
  if (state.status === 'anonymous') return <Navigate to="/login" replace />;
  if (state.status === 'error') return <SessionErrorScreen message={state.message} />;
  return <SessionPendingScreen />;
}
