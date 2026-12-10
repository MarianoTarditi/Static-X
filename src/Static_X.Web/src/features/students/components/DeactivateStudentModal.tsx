import { Button, Modal } from '@/components/ui';
import { fullName, type Student } from '../api';
import styles from './Students.module.css';

/** Confirmation with the question, a short list of effects and the verb on the button. */
export function DeactivateStudentModal({ student, busy, onCancel, onConfirm }: {
  student: Student | null; busy: boolean; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <Modal open={student !== null} onClose={onCancel} busy={busy} title={student ? `¿Desactivar la ficha de ${fullName(student)}?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Cancelar</Button>
        <Button variant="danger" onClick={onConfirm} loading={busy}>{busy ? 'Desactivando…' : 'Desactivar ficha'}</Button>
      </>}>
      <ul className={styles.effects}>
        <li>La ficha pasa a Inactivas y deja de aparecer en el listado principal.</li>
        <li>Si tiene cuenta en la app, no va a poder ingresar mientras siga inactiva.</li>
        <li>Sus datos se conservan: podés reactivarla cuando quieras.</li>
      </ul>
    </Modal>
  );
}
