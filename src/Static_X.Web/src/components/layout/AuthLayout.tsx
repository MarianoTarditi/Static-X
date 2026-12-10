import type { ReactNode } from 'react';
import styles from './AuthLayout.module.css';

/** Split brand surface: gradient story panel (hidden on phones) and the form panel. */
export function AuthLayout({ headline, accent, lead, children, wide }: {
  headline: string; accent: string; lead: ReactNode; children: ReactNode; wide?: boolean;
}) {
  return (
    <div className={styles.screen}>
      <section className={styles.story} aria-label="Espacio de Static-X">
        <span className={styles.brandline}>
          <img src="/brand/static-x-mark.svg" alt="" className={styles.white} width={52} height={34} /><span>Static-X</span>
        </span>
        <div className={styles.copy}>
          <h1>{headline}<br /><span>{accent}</span></h1>
          <p>{lead}</p>
        </div>
        <img src="/brand/static-x-mark.svg" alt="" className={`${styles.hero} ${styles.white}`} />
      </section>
      <main className={styles.panel}>
        <span className={styles.mobileBrand}><img src="/brand/static-x-mark.svg" alt="" />Static-X</span>
        <div className={wide ? `${styles.wrap} ${styles.wide}` : styles.wrap}>{children}</div>
      </main>
    </div>
  );
}
