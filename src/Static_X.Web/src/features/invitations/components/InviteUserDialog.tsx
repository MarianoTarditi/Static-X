import { useEffect, useRef, useState } from 'react';
import { Role } from '@/app/roles';
import { Button, Field, Modal, Pagination, Person, SearchField, Segmented } from '@/components/ui';
import { displayEmail, fullName, INVITATION_LIMIT, useRoster, type RosterStudent } from '@/features/students/api';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useInvitationActions } from '../api';
import styles from '../screens/Invitations.module.css';

export type InviteUserType = 'student' | 'trainer';
type StudentPath = 'search' | 'new';

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const NAME_MAX = 100;

function newKey() {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
}

/** Returns the value after it stops changing for `delay` ms. */
function useDebounced<T>(value: T, delay = 300): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => { const timer = setTimeout(() => setDebounced(value), delay); return () => clearTimeout(timer); }, [value, delay]);
  return debounced;
}

/** Fichas whose email matches exactly (case-insensitive), looked up through the roster search. */
function useFichaWithEmail(email: string, enabled: boolean) {
  const valid = enabled && EMAIL.test(email);
  const roster = useRoster({ page: 1, pageSize: 5, filter: 'all', search: email }, valid);
  const match = valid ? roster.data?.items.find((student) => student.email.toLowerCase() === email.toLowerCase()) : undefined;
  return { match, refetch: roster.refetch };
}

/** Existing active fichas without account, selectable for the protected bulk preview. */
function FichaSearch({ selected, onChange }: { selected: number[]; onChange: (ids: number[]) => void }) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const roster = useRoster({ page, filter: 'active', appAccess: 'NoAccount', search });
  return <div className={styles.modalStack}>
    <SearchField label="Buscar fichas" placeholder="Nombre, apellido o mail" value={search} onChange={(event) => { setSearch(event.target.value); setPage(1); }} />
    {roster.isError ? <p role="alert">No pudimos cargar las fichas. <Button size="sm" onClick={() => void roster.refetch()}>Probar de nuevo</Button></p>
      : !roster.data ? <p role="status">Cargando fichas…</p>
        : roster.data.items.length === 0 ? <p>No hay fichas disponibles para invitar.</p>
          : <div className={styles.selection}>{roster.data.items.map((student) => <label key={student.id} className={styles.selectionRow}>
            <input type="checkbox" className="sx-check" checked={selected.includes(student.id)} disabled={selected.length >= INVITATION_LIMIT && !selected.includes(student.id)}
              onChange={() => onChange(selected.includes(student.id) ? selected.filter((id) => id !== student.id) : [...selected, student.id])} />
            <span><Person name={fullName(student)} detail={displayEmail(student.email)} /></span>
          </label>)}</div>}
    {roster.data && roster.data.totalCount > 20 ? <Pagination page={roster.data.page} pageSize={20} totalCount={roster.data.totalCount}
      noun="alumnos" onPageChange={setPage} /> : null}
  </div>;
}

/** Warns that the email already has a ficha and offers to invite that ficha instead of duplicating it. */
function ExistingFicha({ student, onUse }: { student: RosterStudent; onUse: () => void }) {
  const invitable = student.activo && student.appAccessState === 'NoAccount';
  return <div className={styles.notice} role="status">
    <p>Ya hay una ficha con ese mail: <strong>{fullName(student)}</strong>.</p>
    {invitable ? <Button size="sm" icon="mail" onClick={onUse}>Usar esa ficha</Button>
      : <p className="sx-hint">Esa ficha ya tiene cuenta, una invitación o está inactiva. Gestionala desde la lista.</p>}
  </div>;
}

/**
 * «Invitar usuario»: first the user type (Alumno or Entrenador, the latter only for GymAdmins), then the matching form.
 * Alumno either selects existing fichas or creates a new ficha and its invitation in one request. The email survives type switches.
 */
export function InviteUserDialog({ allowTrainer, onClose, onSelectFichas, onInvited }: {
  allowTrainer: boolean; onClose: () => void; onSelectFichas: (ids: number[]) => void; onInvited: (type: InviteUserType) => void;
}) {
  const { invite } = useInvitationActions();
  const [type, setType] = useState<InviteUserType>('student');
  const [path, setPath] = useState<StudentPath>('search');
  const [selected, setSelected] = useState<number[]>([]);
  const [email, setEmail] = useState('');
  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [errors, setErrors] = useState<{ email?: string; firstName?: string; lastName?: string }>({});
  const [formError, setFormError] = useState<string | null>(null);
  const keyRef = useRef<string | null>(null);
  const busy = invite.isPending;
  const creatingStudent = type === 'student' && path === 'new';
  const trimmedEmail = email.trim();
  const existing = useFichaWithEmail(useDebounced(trimmedEmail), creatingStudent);

  /** Any edit changes the payload, so the next submit uses a fresh idempotency key. */
  const edit = (apply: () => void, field?: keyof typeof errors) => {
    apply(); keyRef.current = null; setFormError(null);
    if (field) setErrors((current) => ({ ...current, [field]: undefined }));
  };

  const submit = async () => {
    if (type === 'student' && path === 'search') { if (selected.length > 0) onSelectFichas(selected); return; }
    const next: typeof errors = {};
    if (!EMAIL.test(trimmedEmail) || trimmedEmail.length > 256) next.email = 'Ingresá un mail válido. Por ejemplo: carla@gmail.com';
    if (!firstName.trim()) next.firstName = 'Ingresá el nombre.';
    if (!lastName.trim()) next.lastName = 'Ingresá el apellido.';
    setErrors(next);
    if (Object.keys(next).length > 0 || (creatingStudent && existing.match)) return;
    keyRef.current ??= newKey();
    setFormError(null);
    try {
      await invite.mutateAsync({ key: keyRef.current, email: trimmedEmail, role: type === 'trainer' ? Role.Trainer : Role.Student,
        firstName: firstName.trim(), lastName: lastName.trim() });
      onInvited(type);
    } catch (caught) {
      if (isAbort(caught)) return;
      if (caught instanceof ApiError && caught.code === 'student-email-conflict') {
        setFormError('Ya existe una ficha con ese mail. Usá esa ficha en lugar de crear otra.');
        void existing.refetch();
        return;
      }
      setFormError(caught instanceof ApiError && caught.status === 409
        ? 'Ese mail ya tiene una cuenta o una invitación reciente. Si es una invitación pendiente, reenviala desde la lista cuando pase una hora.'
        : caught instanceof ApiError && caught.status === 400 ? 'Revisá el mail, el nombre y el apellido.' : errorMessage(caught));
    }
  };

  const primary = type === 'trainer'
    ? <Button variant="primary" icon="mail" loading={busy} onClick={() => void submit()}>{busy ? 'Enviando…' : 'Enviar invitación'}</Button>
    : path === 'search'
      ? <Button variant="primary" icon="mail" disabled={selected.length === 0} onClick={() => void submit()}>Revisar invitaciones ({selected.length})</Button>
      : <Button variant="primary" icon="userPlus" loading={busy} disabled={Boolean(existing.match)} onClick={() => void submit()}>{busy ? 'Creando…' : 'Crear ficha e invitar'}</Button>;

  const nameFields = <div className={styles.nameRow}>
    <Field label="Nombre" autoComplete="off" maxLength={NAME_MAX} value={firstName} error={errors.firstName}
      onChange={(event) => edit(() => setFirstName(event.target.value), 'firstName')} />
    <Field label="Apellido" autoComplete="off" maxLength={NAME_MAX} value={lastName} error={errors.lastName}
      onChange={(event) => edit(() => setLastName(event.target.value), 'lastName')} />
  </div>;
  const emailField = <Field label="Mail" type="email" autoComplete="off" maxLength={256} value={email} error={errors.email}
    hint="El mail con el que va a ingresar a Static-X." onChange={(event) => edit(() => setEmail(event.target.value), 'email')} />;

  return (
    <Modal open onClose={onClose} busy={busy} title={allowTrainer ? 'Invitar usuario' : 'Invitar alumno'}
      description="Le llega un mail con un link para crear su contraseña. Si no lo usa a tiempo, lo podés reenviar desde la lista."
      footer={<><Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>{primary}</>}>
      <form className={styles.modalStack} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        {allowTrainer ? <Segmented label="Tipo de usuario" value={type} onChange={(value) => edit(() => setType(value))}
          options={[{ value: 'student', label: 'Alumno' }, { value: 'trainer', label: 'Entrenador' }]} /> : null}
        {type === 'student' ? <Segmented label="Cómo querés invitarlo" value={path} onChange={(value) => edit(() => setPath(value))}
          options={[{ value: 'search', label: 'Buscar ficha' }, { value: 'new', label: 'Mail nuevo' }]} /> : null}
        {type === 'student' && path === 'search' ? <FichaSearch selected={selected} onChange={setSelected} /> : <>
          {emailField}
          {creatingStudent && existing.match ? <ExistingFicha student={existing.match} onUse={() => onSelectFichas([existing.match!.id])} /> : null}
          {nameFields}
          {creatingStudent ? <p className="sx-hint">Se crea la ficha del alumno y se le envía la invitación en un solo paso.</p> : null}
        </>}
        {formError ? <p className="sx-error-text" role="alert">{formError}</p> : null}
      </form>
    </Modal>
  );
}
