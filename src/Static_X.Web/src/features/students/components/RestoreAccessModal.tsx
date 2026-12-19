import { Button, Modal } from '@/components/ui';
import { fullName, type Student } from '../api';
import styles from './Students.module.css';

/** Confirms restoring an app access the gym suspended, listing what changes and what stays. */
export function RestoreAccessModal({ student, busy, onCancel, onConfirm }: {
  student: Student | null; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <Modal open={student !== null} onClose={onCancel} busy={busy} title={student ? `¿Reactivar el acceso de ${fullName(student)} a la app?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Cancelar</Button>
        <Button variant="primary" onClick={onConfirm} loading={busy}>{busy ? 'Reactivando…' : 'Reactivar acceso'}</Button>
      </>}>
      <ul className={styles.effects}>
        <li>Va a poder volver a ingresar a la app con su cuenta de siempre.</li>
        <li>No cambia su contraseña ni le enviamos una invitación nueva.</li>
      </ul>
    </Modal>
  );
}
