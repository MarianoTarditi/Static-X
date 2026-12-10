import { Link, useLocation } from 'react-router-dom';
import { Icon } from '@/components/ui';
import { useSession } from '@/app/SessionProvider';
import { usePageTitle } from '@/lib/usePageTitle';
import styles from './NotFound.module.css';

/** Branded 404 with shortcuts that exist today and the requested address for support. */
export function NotFoundScreen() {
  usePageTitle('Página no encontrada');
  const { state } = useSession();
  const location = useLocation();
  const signedIn = state.status === 'authenticated';
  return (
    <div className={`sx ${styles.nf}`} data-theme="dark">
      <div className={styles.xm} aria-hidden="true"><i /><i /></div>
      <header className={`${styles.in} ${styles.top}`}>
        <Link className={styles.brand} to="/"><img src="/brand/static-x-mark.svg" alt="" />Static-X</Link>
        <Link className="sx-btn sx-btn--secondary" to={signedIn ? '/' : '/login'}>{signedIn ? 'Ir al inicio' : 'Ingresar'}</Link>
      </header>
      <main className={`${styles.in} ${styles.main}`}>
        <div>
          <span className={styles.code} aria-hidden="true">404</span>
          <h1 className={styles.title}>Esta página no existe</h1>
          <p className={styles.lead}>Puede que el link esté mal escrito o que la página ya no esté. Tus datos y los de tu gimnasio están bien.</p>
          <div className={styles.ctas}>
            <Link className={`sx-btn sx-btn--primary ${styles.big}`} to="/">Ir al inicio</Link>
            {signedIn ? null : <Link className={`sx-btn sx-btn--secondary ${styles.big}`} to="/login">Ingresar a mi gimnasio</Link>}
          </div>
          <p className={styles.ref}>Dirección pedida: {window.location.host}{location.pathname}</p>
        </div>
        <nav className={styles.help} aria-label="Qué buscabas">
          <h2>¿Qué buscabas?</h2>
          <Link to={signedIn ? '/account' : '/login'}>
            <span className={styles.ic}><Icon name="user" /></span>
            <span><strong>{signedIn ? 'Mi cuenta' : 'Ingresar a Static-X'}</strong><small>{signedIn ? 'Tu correo, tu contraseña y tus gimnasios.' : 'Entrá con el correo que cargó tu gimnasio.'}</small></span>
            <Icon name="chevronRight" className={styles.go} />
          </Link>
          <Link to="/forgot-password">
            <span className={styles.ic}><Icon name="lock" /></span>
            <span><strong>Recuperar mi contraseña</strong><small>Te mandamos un enlace por correo. Vence a los 30 minutos.</small></span>
            <Icon name="chevronRight" className={styles.go} />
          </Link>
          <Link to="/activate">
            <span className={styles.ic}><Icon name="mail" /></span>
            <span><strong>Activar mi cuenta</strong><small>Abrí el enlace completo de la invitación. Vence a las 24 horas.</small></span>
            <Icon name="chevronRight" className={styles.go} />
          </Link>
        </nav>
      </main>
    </div>
  );
}
