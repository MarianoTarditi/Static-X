import styles from './Spinner.module.css';

/** Inline loading indicator used inside buttons (decorative; the button text carries the state). */
export function Spinner() {
  return <span className={styles.spin} aria-hidden="true" />;
}
