import { useState, type ChangeEvent, type FormEvent } from 'react';
import { Button, Field, Modal } from '@/components/ui';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useSetStudentDni, useStudentDniStatus, validateDni, type StudentInput } from '../api';
import styles from './Students.module.css';

type Errors = Partial<Record<keyof StudentInput, string>>;
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Validates ficha fields with Spanish, actionable messages; the DNI is validated only when creating. */
export function validateStudent(input: StudentInput, requireDni = false): Errors {
  const errors: Errors = {};
  if (!input.nombre.trim()) errors.nombre = 'Ingresá el nombre. Por ejemplo: Lucía';
  if (!input.apellido.trim()) errors.apellido = 'Ingresá el apellido. Por ejemplo: Fernández';
  if (!EMAIL.test(input.email.trim())) errors.email = 'Ingresá un email válido. Por ejemplo: lucia@gmail.com';
  else if (input.email.trim().length > 320) errors.email = 'El email puede tener hasta 320 caracteres.';
  const dni = requireDni ? validateDni(input.dni ?? '') : undefined;
  if (dni) errors.dni = dni;
  return errors;
}

/** GymAdmin only: shows whether the ficha has a DNI and loads or replaces it without ever showing the stored value. */
export function StudentDniEditor({ studentId }: { studentId: number }) {
  const status = useStudentDniStatus(studentId);
  const save = useSetStudentDni(studentId);
  const [editing, setEditing] = useState(false);
  const [value, setValue] = useState('');
  const [error, setError] = useState<string>();
  const [saved, setSaved] = useState(false);
  const hasDni = status.data === true;

  const submit = async () => {
    const found = validateDni(value);
    setError(found);
    if (found) return;
    try {
      await save.mutateAsync(value);
      setEditing(false); setValue(''); setSaved(true);
    } catch (failure) {
      if (isAbort(failure)) return;
      if (failure instanceof ApiError && failure.status === 409) setError('Ya hay una ficha con ese DNI en el gimnasio.');
      else setError(errorMessage(failure, 'No pudimos guardar el DNI. Probá de nuevo.'));
    }
  };

  return (
    <section className={`${styles.span2} ${styles.dniBox}`} aria-label="DNI de la ficha">
      <div className={styles.dniRow}>
        <span className={styles.dniLabel}>DNI</span>
        <span role="status" className={hasDni ? styles.dniOk : styles.dniMissing}>
          {status.isPending ? 'Consultando…' : status.isError ? 'No pudimos consultar el DNI' : hasDni ? 'DNI cargado' : 'Sin DNI'}
        </span>
        {!editing && !status.isPending ? (
          <Button size="sm" variant="secondary" onClick={() => { setEditing(true); setSaved(false); setError(undefined); }}>
            {hasDni ? 'Reemplazar DNI' : 'Cargar DNI'}
          </Button>
        ) : null}
      </div>
      {saved ? <p className={styles.dniHint}>Guardamos el DNI. Ya puede usarlo para ingresar en recepción.</p> : null}
      {editing ? (
        <div className={styles.dniEdit}>
          <Field label={hasDni ? 'Nuevo DNI' : 'DNI'} autoComplete="off" inputMode="numeric" spellCheck={false} maxLength={24} value={value}
            onChange={(event: ChangeEvent<HTMLInputElement>) => setValue(event.target.value)} error={error} disabled={save.isPending}
            hint="Solo números o con puntos. Lo usamos para el ingreso en recepción; no se muestra después de guardarlo." />
          <div className={styles.dniActions}>
            <Button size="sm" variant="secondary" onClick={() => { setEditing(false); setValue(''); setError(undefined); }} disabled={save.isPending}>Cancelar</Button>
            <Button size="sm" variant="primary" loading={save.isPending} onClick={() => void submit()}>Guardar DNI</Button>
          </div>
        </div>
      ) : null}
    </section>
  );
}

export interface StudentFormModalProps {
  open: boolean;
  mode: 'create' | 'edit';
  initial?: StudentInput;
  /** Edit mode, GymAdmin only: the ficha whose DNI can be loaded or replaced. */
  dniStudentId?: number;
  onClose: () => void;
  onSubmit: (input: StudentInput) => Promise<unknown>;
}

/** Create (nombre, apellido, email and required DNI) or edit a ficha. */
export function StudentFormModal({ open, mode, initial, dniStudentId, onClose, onSubmit }: StudentFormModalProps) {
  const creating = mode === 'create';
  const [values, setValues] = useState<StudentInput>(initial ?? { nombre: '', apellido: '', email: '', dni: '' });
  const [errors, setErrors] = useState<Errors>({});
  const [failure, setFailure] = useState<string>();
  const [busy, setBusy] = useState(false);
  const set = (key: keyof StudentInput) => (event: ChangeEvent<HTMLInputElement>) => setValues((current) => ({ ...current, [key]: event.target.value }));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const input: StudentInput = { nombre: values.nombre.trim(), apellido: values.apellido.trim(), email: values.email.trim() };
    if (creating) input.dni = (values.dni ?? '').trim();
    const found = validateStudent(input, creating);
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    setBusy(true); setFailure(undefined);
    try {
      await onSubmit(input);
    } catch (error) {
      if (isAbort(error)) return;
      if (error instanceof ApiError && error.code === 'student-dni-conflict') setErrors({ dni: 'Ya hay una ficha con ese DNI en el gimnasio.' });
      else if (error instanceof ApiError && error.status === 409) setErrors({ email: 'Ya hay una ficha con ese email en tu gimnasio.' });
      else setFailure(errorMessage(error, 'No pudimos guardar la ficha. Probá de nuevo.'));
    } finally { setBusy(false); }
  };

  const verb = creating ? 'Crear ficha' : 'Guardar cambios';
  return (
    <Modal open={open} onClose={onClose} busy={busy} title={creating ? 'Nueva ficha' : 'Editar ficha'}
      description={creating ? 'Cargá los datos del alumno. Podés invitarlo a la app más adelante.' : 'Revisá los datos antes de guardar.'}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" type="submit" form="student-form" loading={busy}>{busy ? 'Guardando…' : verb}</Button>
      </>}>
      <form id="student-form" className={styles.form} onSubmit={submit} noValidate>
        <Field label="Nombre" autoComplete="off" value={values.nombre} onChange={set('nombre')} error={errors.nombre} disabled={busy} />
        <Field label="Apellido" autoComplete="off" value={values.apellido} onChange={set('apellido')} error={errors.apellido} disabled={busy} />
        <Field className={creating ? undefined : styles.span2} label="Email" type="email" autoComplete="off" inputMode="email" value={values.email} onChange={set('email')}
          error={errors.email} disabled={busy} maxLength={320} hint="Lo usamos para invitarlo a la app y mandarle avisos." />
        {creating ? (
          <Field label="DNI" autoComplete="off" inputMode="numeric" spellCheck={false} maxLength={24} value={values.dni ?? ''} onChange={set('dni')}
            error={errors.dni} disabled={busy} hint="Lo usa para ingresar en recepción. Solo números o con puntos." />
        ) : null}
        {failure ? <p className={`${styles.span2} ${styles.err}`} role="alert">{failure}</p> : null}
      </form>
      {!creating && dniStudentId ? <StudentDniEditor studentId={dniStudentId} /> : null}
    </Modal>
  );
}
