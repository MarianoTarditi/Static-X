import { useState, type FormEvent } from 'react';
import { Avatar, Button, Field, Skeleton, useToast } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { roleLabel } from '@/app/roles';
import { useMemberships } from '@/features/memberships/api';
import { isAbort } from '@/lib/http';
import { PERSON_NAME_MAX, hasControlCharacters, personNameError, usePersonalProfile, useSavePersonalName, type PersonalProfile } from '../api';
import styles from '../screens/Account.module.css';

/** Role line under the name; with exactly one gym it also names it, since the gyms card is hidden then. */
function useContextLine() {
  const account = useAccount();
  const memberships = useMemberships();
  const role = `${roleLabel(account.role)}${account.isPlatformAdministrator && account.role !== 4 ? ', con acceso a la plataforma' : ''}`;
  const only = memberships.data?.length === 1 ? memberships.data[0] : undefined;
  return only ? `Gimnasio: ${only.gymName} · Rol: ${roleLabel(only.role)}` : role;
}

/** Edits the person's own first and last name (both required) and shows the sign-in email, changed only with a code. */
function ProfileForm({ saved, onChangeEmail }: { saved: PersonalProfile; onChangeEmail: () => void }) {
  const account = useAccount();
  const toast = useToast();
  const save = useSavePersonalName();
  const context = useContextLine();
  const [firstName, setFirstName] = useState(saved.firstName);
  const [lastName, setLastName] = useState(saved.lastName);
  const [error, setError] = useState<string>();
  const first = firstName.trim();
  const last = lastName.trim();
  const dirty = first !== saved.firstName || last !== saved.lastName;
  const email = account.email.toLocaleLowerCase('es-AR');
  const fullName = `${saved.firstName} ${saved.lastName}`.trim();

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!dirty) return;
    if (!first || !last || first.length > PERSON_NAME_MAX || last.length > PERSON_NAME_MAX || hasControlCharacters(first) || hasControlCharacters(last)) {
      setError(`Completá nombre y apellido, de hasta ${PERSON_NAME_MAX} caracteres cada uno y sin símbolos especiales.`);
      return;
    }
    setError(undefined);
    try {
      const persisted = await save.mutateAsync({ firstName: first, lastName: last });
      setFirstName(persisted.firstName);
      setLastName(persisted.lastName);
      toast({ tone: 'success', title: 'Cambios guardados', description: `Guardamos ${persisted.firstName} ${persisted.lastName}.` });
    } catch (failure) {
      if (!isAbort(failure)) setError(personNameError(failure));
    }
  };

  return (
    <form onSubmit={(event) => void submit(event)} noValidate aria-label="Tus datos">
      <div className="sx-card-body">
        <div className={styles.prof}>
          <Avatar name={fullName || email} size="xl" />
          <div>
            <strong>{fullName || email}</strong>
            <p>{context}</p>
          </div>
        </div>
        <div className={styles.formStack}>
          <div className={styles.f2}>
            <Field label="Nombre" value={firstName} maxLength={PERSON_NAME_MAX} autoComplete="given-name" disabled={save.isPending} required
              onChange={(event) => { setFirstName(event.target.value); setError(undefined); }} error={error} />
            <Field label="Apellido" value={lastName} maxLength={PERSON_NAME_MAX} autoComplete="family-name" disabled={save.isPending} required
              onChange={(event) => { setLastName(event.target.value); setError(undefined); }} />
          </div>
          <div className={styles.fl}>
            <label className="sx-label" htmlFor="account-email">Email</label>
            <input id="account-email" className={`sx-input ${styles.ro}`} value={email} readOnly aria-describedby="account-email-hint" />
            <p className="sx-hint" id="account-email-hint">
              Es el correo con el que iniciás sesión.{' '}
              <button type="button" className={`sx-link ${styles.linkButton}`} onClick={onChangeEmail}>Cambiar</button>
            </p>
          </div>
        </div>
      </div>
      <div className={`sx-card-foot ${styles.foot}`}>
        <Button variant="primary" type="submit" disabled={!dirty} loading={save.isPending}>{save.isPending ? 'Guardando…' : 'Guardar cambios'}</Button>
      </div>
    </form>
  );
}

/** "Tus datos": first and last name (GET /api/account/profile, PUT /api/account/profile/name) and the sign-in email. */
export function ProfileCard({ onChangeEmail }: { onChangeEmail: () => void }) {
  const profile = usePersonalProfile();
  return (
    <div className="sx-card">
      <div className="sx-card-head"><div><h3>Tus datos</h3></div></div>
      {profile.isPending ? (
        <div className="sx-card-body" aria-busy="true">
          <div className={styles.prof}><Skeleton circle width={96} height={96} /><Skeleton width={180} height={14} /></div>
          <Skeleton width="100%" height={40} />
        </div>
      ) : profile.isError ? (
        <div className="sx-card-body">
          <p className={styles.err} role="alert">
            No pudimos cargar tus datos.{' '}
            <button type="button" className={`sx-link ${styles.linkButton}`} onClick={() => void profile.refetch()}>Probar de nuevo</button>
          </p>
        </div>
      ) : (
        <ProfileForm saved={profile.data} onChangeEmail={onChangeEmail} />
      )}
    </div>
  );
}
