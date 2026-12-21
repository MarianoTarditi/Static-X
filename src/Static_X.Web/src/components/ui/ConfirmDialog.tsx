import { useRef, type ReactNode } from 'react';
import { Button } from './Button';
import type { IconName } from './Icon';
import { Modal } from './Modal';
import styles from './ConfirmDialog.module.css';

export interface ConfirmDialogProps {
  open: boolean;
  /** The question, e.g. «¿Revocar la invitación de ana@gmail.com?». */
  title: string;
  /** One-line explanation under the title. */
  description?: ReactNode;
  /** Consequences, rendered as a bulleted list. */
  effects?: ReactNode[];
  /** Extra content below the effects. */
  children?: ReactNode;
  /** Verb of the action, e.g. «Revocar invitación». */
  confirmLabel: string;
  /** Label while the action runs, e.g. «Revocando…». */
  busyLabel?: string;
  cancelLabel?: string;
  /** `danger` paints the action red and focuses the safe option first. */
  tone?: 'default' | 'danger';
  confirmIcon?: IconName;
  busy?: boolean;
  confirmDisabled?: boolean;
  /** Failure of the last attempt, shown inline while the dialog stays open so the person can retry or cancel. */
  error?: ReactNode;
  onConfirm: () => void;
  onCancel: () => void;
  /** Esc, close button or backdrop; defaults to onCancel. Use when the secondary button is itself an action. */
  onDismiss?: () => void;
}

/** Single confirmation dialog for every destructive or state-changing action: secondary left, action right. */
export function ConfirmDialog({ open, title, description, effects, children, confirmLabel, busyLabel, cancelLabel = 'Cancelar', tone = 'default',
  confirmIcon, busy = false, confirmDisabled, error, onConfirm, onCancel, onDismiss }: ConfirmDialogProps) {
  const cancelRef = useRef<HTMLButtonElement>(null);
  const confirmRef = useRef<HTMLButtonElement>(null);
  return (
    <Modal open={open} onClose={onDismiss ?? onCancel} busy={busy} title={title} description={description} className={styles.dialog}
      bodyClassName={effects?.length || children || error ? styles.body : undefined}
      initialFocus={tone === 'danger' ? cancelRef : confirmRef}
      footer={<>
        <Button ref={cancelRef} variant="secondary" onClick={onCancel} disabled={busy}>{cancelLabel}</Button>
        <Button ref={confirmRef} variant={tone === 'danger' ? 'danger' : 'primary'} icon={confirmIcon} loading={busy}
          disabled={confirmDisabled} onClick={onConfirm}>{busy && busyLabel ? busyLabel : confirmLabel}</Button>
      </>}>
      {effects && effects.length > 0 ? <ul className={styles.effects}>{effects.map((effect, index) => <li key={index}>{effect}</li>)}</ul> : null}
      {children}
      {error ? <p className="sx-error-text" role="alert">{error}</p> : null}
    </Modal>
  );
}
