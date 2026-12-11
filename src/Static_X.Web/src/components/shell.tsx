import { useEffect } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router-dom';
import { useSession } from '@/auth/provider';
import { isStaff, roleLabel } from '@/auth/session';
import { Brand } from './brand';
import { Button } from './ui/button';
import { ErrorNotice, Loading } from './feedback';
import { WorkspaceName } from './membership-selector';
import { canViewVideos } from '@/lib/video-library';

export function Shell() {
  const { session, state } = useSession();
  const { pathname } = useLocation();
  useEffect(() => { document.getElementById('main-content')?.focus(); }, [pathname]);
  if (state.status !== 'authenticated') return null;
  const { account } = state;
  return (
    <div className="app-layout">
      <a className="skip-link" href="#main-content">Ir al contenido</a>
      <aside className="sidebar">
        <Brand />
        <div className="workspace-label">
          <span className="workspace-dot" />
          <span><WorkspaceName /></span>
        </div>
        <nav aria-label="Navegación principal">
          <p className="nav-caption">ESPACIO DE TRABAJO</p>
          {account.isPlatformAdministrator ? <NavLink to="/gyms"><span aria-hidden="true">◈</span> Gimnasios</NavLink> : null}
          {isStaff(account) ? (
            <NavLink to="/students">
              <span aria-hidden="true">◫</span> Alumnos
              <span className="nav-arrow" aria-hidden="true">↗</span>
            </NavLink>
          ) : null}
          {canViewVideos(account) ? <NavLink to="/videos"><span aria-hidden="true">▷</span> Biblioteca de videos</NavLink> : null}
          {account.gymId !== null && account.role === 2 ? <NavLink to="/trainer/agenda">Mi agenda</NavLink> : null}
          {account.gymId !== null && account.role === 1 ? <NavLink to="/setup">Configuración inicial</NavLink> : null}
          <NavLink to="/account"><span aria-hidden="true">◎</span> Cuenta</NavLink>
          <NavLink to="/memberships"><span aria-hidden="true">⇄</span> Cambiar gimnasio</NavLink>
        </nav>
        <div className="sidebar-bottom">
          <span className="eyebrow">ENCUENTRE SU EQUILIBRIO.</span>
          <p>La constancia impulsa su progreso.</p>
        </div>
      </aside>
      <div className="workspace">
        <header className="topbar">
          <span className="topbar-label">SU GIMNASIO. EN PRIMER PLANO.</span>
          <div className="session-info">
            <div>
              <span className="session-email">{account.email}</span>
              <span className="session-role">{roleLabel(account.role)}{account.isPlatformAdministrator && account.gymId !== null ? ' · Administrador de la plataforma' : ''}</span>
            </div>
            <Button variant="outline" onClick={() => { void session.logout(); }} disabled={state.busy}>
              Cerrar sesión
            </Button>
          </div>
        </header>
        <main id="main-content" tabIndex={-1}>
          {state.message ? <ErrorNotice message={state.message} /> : null}
          {state.busy ? <Loading>Actualizando su sesión…</Loading> : <Outlet />}
        </main>
        <footer className="workspace-footer"><span>Static-X</span><span>CONCENTRE SU ENERGÍA EN PROGRESAR.</span></footer>
      </div>
    </div>
  );
}
