import { usePageTitle } from '@/lib/usePageTitle';
import styles from './NotFound.module.css';

/** Branded fallback for unexpected render errors; never shows technical details to the user. */
export function RouteErrorScreen() {
  usePageTitle('Algo salió mal');
  return (
    <div className={`sx ${styles.nf}`} data-theme="dark">
      <div className={styles.xm} aria-hidden="true"><i /><i /></div>
      <header className={`${styles.in} ${styles.top}`}>
        <a className={styles.brand} href="/"><img src="/brand/static-x-mark.svg" alt="" />Static-X</a>
      </header>
      <main className={`${styles.in} ${styles.main}`}>
        <div role="alert">
          <h1 className={styles.title}>Algo salió mal</h1>
          <p className={styles.lead}>No pudimos mostrar esta pantalla. Tus datos y los de tu gimnasio están bien. Recargá la página para seguir.</p>
          <div className={styles.ctas}>
            <button type="button" className={`sx-btn sx-btn--primary ${styles.big}`} onClick={() => window.location.reload()}>Recargar la página</button>
            <a className={`sx-btn sx-btn--secondary ${styles.big}`} href="/">Ir al inicio</a>
          </div>
        </div>
      </main>
    </div>
  );
}
