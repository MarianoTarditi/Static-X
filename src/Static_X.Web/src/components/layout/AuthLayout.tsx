import type { ReactNode } from 'react';
import styles from './AuthLayout.module.css';

/** Split brand surface: gradient brand panel (hidden on phones), with an optional story, and the form panel. */
export function AuthLayout({ story, children, wide }: {
  story?: { headline: string; accent: string; lead: string }; children: ReactNode; wide?: boolean;
}) {
  return (
    <div className={styles.screen}>
      <section className={styles.story} aria-label="Espacio de Static-X">
        <span className={styles.brandline}>
          <img src="/brand/static-x-mark.svg" alt="" className={styles.white} width={52} height={34} /><span>Static-X</span>
        </span>
        {story ? (
          <div className={styles.copy}>
            <h1>{story.headline}<br /><span>{story.accent}</span></h1>
            <p>{story.lead}</p>
          </div>
        ) : null}
        <img src="/brand/static-x-mark.svg" alt="" className={`${styles.hero} ${styles.white}`} />
      </section>
      <main className={styles.panel}>
        <span className={styles.mobileBrand}><img src="/brand/static-x-mark.svg" alt="" />Static-X</span>
        <div className={wide ? `${styles.wrap} ${styles.wide}` : styles.wrap}>{children}</div>
      </main>
    </div>
  );
}
