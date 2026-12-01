import { lazy, Suspense } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import { SessionProvider, useSession } from '@/auth/provider';
import { isStaff, type Session } from '@/auth/session';
import { Shell } from '@/components/shell';
import { Brand } from '@/components/brand';
import { ErrorNotice, Loading } from '@/components/feedback';
import LoginPage from '@/pages/login';
import AccountPage from '@/pages/account';
import MembershipsPage from '@/pages/memberships';

const StudentsPage = lazy(() => import('@/pages/students'));
const GymsPage = lazy(() => import('@/pages/gyms'));

function SessionRoutes() {
  const { session, state } = useSession();
  if (state.status === 'pending') {
    return <div className="session-gate"><Brand /><Loading>Checking your session…</Loading></div>;
  }
  if (state.status === 'error') {
    return (
      <main className="session-gate">
        <Brand /><h1>Let’s reconnect.</h1>
        <ErrorNotice message={state.message} retry={() => { void session.restore(); }} />
      </main>
    );
  }
  if (state.status === 'anonymous') {
    return (
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<Navigate replace to="/login" />} />
      </Routes>
    );
  }
  if (state.busy) return <div className="session-gate"><Brand /><Loading>Updating your session…</Loading></div>;
  const home = state.account.isPlatformAdministrator ? '/gyms' : isStaff(state.account) ? '/students' : state.account.gymId === null ? '/memberships' : '/account';
  return (
    <Routes>
      <Route element={<Shell />}>
        <Route path="/students" element={isStaff(state.account) ? (
          <Suspense fallback={<Loading>Loading directory…</Loading>}><StudentsPage /></Suspense>
        ) : <Navigate replace to="/account" />} />
        <Route path="/account" element={<AccountPage />} />
        <Route path="/memberships" element={<MembershipsPage />} />
        <Route path="/gyms" element={state.account.isPlatformAdministrator ? <Suspense fallback={<Loading>Loading gyms…</Loading>}><GymsPage /></Suspense> : <Navigate replace to="/account" />} />
        <Route path="*" element={<Navigate replace to={home} />} />
      </Route>
    </Routes>
  );
}

export function App({ session }: { session: Session }) {
  return (
    <SessionProvider session={session}><SessionRoutes /></SessionProvider>
  );
}
