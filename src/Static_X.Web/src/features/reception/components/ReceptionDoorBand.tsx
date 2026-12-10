import { Link } from 'react-router-dom';
import { formatCount, formatMoney } from '@/lib/format';
import { useDevices, useReceptionSummary } from '../api';
import { deviceStatus } from './ReceptionCards';
import styles from './Reception.module.css';

/** DashboardScreen "La puerta, ahora": today's reception summary and tablet state (selected GymAdmin reads). */
export function ReceptionDoorBand() {
  const summary = useReceptionSummary();
  const devices = useDevices(1);
  const status = deviceStatus(devices.data);
  const s = summary.data;
  const denied = s ? s.coverageExpiredDenials + s.noPaymentDenials + s.coverageNotStartedDenials : 0;
  return (
    <section className={styles.door} aria-label="La puerta, ahora">
      <div className={styles.doorHead}>
        <h2>La puerta, ahora</h2>
        {status ? <span className={styles.doorLive}><i className={status.online ? undefined : styles.off} />{status.detail}</span> : null}
        <Link className={styles.doorLink} to="/recepcion">Abrir recepción</Link>
      </div>
      {summary.isError ? <p className={styles.doorNote} role="alert">No pudimos cargar el resumen de la puerta.</p> : (
        <div className={styles.figs}>
          <div className={styles.fig}><strong>{s ? formatCount(s.admittedAttempts) : '—'}</strong><span>entraron hoy</span></div>
          <div className={styles.fig}><strong>{s ? formatCount(s.currentOccupancy) : '—'}</strong><span>adentro ahora</span></div>
          <div className={styles.fig}><strong>{s ? formatCount(denied) : '—'}</strong><span>frenados por cuota</span></div>
          <div className={styles.fig}><strong>{s ? formatMoney(s.doorCollectedCents) : '—'}</strong><span>cobrados en la puerta</span></div>
        </div>
      )}
    </section>
  );
}
