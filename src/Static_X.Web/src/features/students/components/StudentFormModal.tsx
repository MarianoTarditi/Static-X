import { useState, type ChangeEvent, type FormEvent } from 'react';
import { Button, Field, Modal } from '@/components/ui';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import type { StudentInput } from '../api';
import styles from './Students.module.css';

type Errors = Partial<Record<keyof StudentInput, string>>;
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Validates ficha fields with Spanish, actionable messages. */
export function validateStudent(input: StudentInput): Errors {
  const errors: Errors = {};
  if (!input.nombre.trim()) errors.nombre = 'Ingresá el nombre. Por ejemplo: Lucía';
  if (!input.apellido.trim()) errors.apellido = 'Ingresá el apellido. Por ejemplo: Fernández';
  if (!EMAIL.test(input.email.trim())) errors.email = 'Ingresá un email válido. Por ejemplo: lucia@gmail.com';
  else if (input.email.trim().length > 320) errors.email = 'El email puede tener hasta 320 caracteres.';
  return errors;
}

export interface StudentFormModalProps {
  open: boolean;
  mode: 'create' | 'edit';
  initial?: StudentInput;
  onClose: () => void;
  onSubmit: (input: StudentInput) => Promise<unknown>;
}

/** Create or edit a ficha (nombre, apellido, email). */
export function StudentFormModal({ open, mode, initial, onClose, onSubmit }: StudentFormModalProps) {
  const [values, setValues] = useState<StudentInput>(initial ?? { nombre: '', apellido: '', email: '' });
  const [errors, setErrors] = useState<Errors>({});
  const [failure, setFailure] = useState<string>();
  const [busy, setBusy] = useState(false);
  const set = (key: keyof StudentInput) => (event: ChangeEvent<HTMLInputElement>) => setValues((current) => ({ ...current, [key]: event.target.value }));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const input = { nombre: values.nombre.trim(), apellido: values.apellido.trim(), email: values.email.trim() };
    const found = validateStudent(input);
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    setBusy(true); setFailure(undefined);
    try {
      await onSubmit(input);
    } catch (error) {
      if (isAbort(error)) return;
      if (error instanceof ApiError && error.status === 409) setErrors({ email: 'Ya hay una ficha con ese email en tu gimnasio.' });
      else setFailure(errorMessage(error, 'No pudimos guardar la ficha. Probá de nuevo.'));
    } finally { setBusy(false); }
  };

  const verb = mode === 'create' ? 'Crear ficha' : 'Guardar cambios';
  return (
    <Modal open={open} onClose={onClose} busy={busy} title={mode === 'create' ? 'Nueva ficha' : 'Editar ficha'}
      description={mode === 'create' ? 'Cargá los datos del alumno. Podés invitarlo a la app más adelante.' : 'Revisá los datos antes de guardar.'}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" type="submit" form="student-form" loading={busy}>{busy ? 'Guardando…' : verb}</Button>
      </>}>
      <form id="student-form" className={styles.form} onSubmit={submit} noValidate>
        <Field label="Nombre" autoComplete="off" value={values.nombre} onChange={set('nombre')} error={errors.nombre} disabled={busy} />
        <Field label="Apellido" autoComplete="off" value={values.apellido} onChange={set('apellido')} error={errors.apellido} disabled={busy} />
        <Field className={styles.span2} label="Email" type="email" autoComplete="off" inputMode="email" value={values.email} onChange={set('email')}
          error={errors.email} disabled={busy} maxLength={320} hint="Lo usamos para invitarlo a la app y mandarle avisos." />
        {failure ? <p className={`${styles.span2} ${styles.err}`} role="alert">{failure}</p> : null}
      </form>
    </Modal>
  );
}
