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
import { canViewVideos } from '@/lib/video-library';

const StudentsPage = lazy(() => import('@/pages/students'));
const GymsPage = lazy(() => import('@/pages/gyms'));
const VideoLibraryPage = lazy(() => import('@/pages/video-library'));
const GymSetupPage = lazy(() => import('@/pages/gym-setup'));
const TrainerAgendaPage = lazy(() => import('@/pages/trainer-agenda'));

function SessionRoutes() {
  const { session, state } = useSession();
  if (state.status === 'pending') {
    return <div className="session-gate"><Brand /><Loading>Verificando su sesión…</Loading></div>;
  }
  if (state.status === 'error') {
    return (
      <main className="session-gate">
        <Brand /><h1>Restablezcamos la conexión.</h1>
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
  if (state.busy) return <div className="session-gate"><Brand /><Loading>Actualizando su sesión…</Loading></div>;
  const home = state.account.isPlatformAdministrator ? '/gyms' : isStaff(state.account) ? '/students' : state.account.gymId === null ? '/memberships' : '/account';
  return (
    <Routes>
      <Route element={<Shell />}>
        <Route path="/students" element={isStaff(state.account) ? (
          <Suspense fallback={<Loading>Cargando directorio…</Loading>}><StudentsPage /></Suspense>
        ) : <Navigate replace to="/account" />} />
        <Route path="/account" element={<AccountPage />} />
        <Route path="/trainer/agenda" element={state.account.gymId !== null && state.account.role === 2
          ? <Suspense fallback={<Loading>Cargando agenda…</Loading>}><TrainerAgendaPage /></Suspense>
          : <Navigate replace to="/account" />} />
        <Route path="/setup" element={state.account.gymId !== null && state.account.role === 1
          ? <Suspense fallback={<Loading>Cargando configuración…</Loading>}><GymSetupPage /></Suspense>
          : <Navigate replace to="/account" />} />
        <Route path="/videos" element={canViewVideos(state.account) ? <Suspense fallback={<Loading>Cargando biblioteca de videos…</Loading>}><VideoLibraryPage /></Suspense> : <Navigate replace to="/account" />} />
        <Route path="/memberships" element={<MembershipsPage />} />
        <Route path="/gyms" element={state.account.isPlatformAdministrator ? <Suspense fallback={<Loading>Cargando gimnasios…</Loading>}><GymsPage /></Suspense> : <Navigate replace to="/account" />} />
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
