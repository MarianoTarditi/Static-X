import { useState, type FormEvent } from 'react';
import { Avatar, Button, Field, Skeleton, useToast } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { roleLabel } from '@/app/roles';
import { isAbort } from '@/lib/http';
import { DISPLAY_NAME_MAX, hasControlCharacters, profileError, usePersonalProfile, useSavePersonalProfile } from '../api';
import styles from '../screens/Account.module.css';

/** Edits the display name once it has loaded; the form starts from the persisted value. */
function NameForm({ saved, onChangeEmail }: { saved: string | null; onChangeEmail: () => void }) {
  const account = useAccount();
  const toast = useToast();
  const save = useSavePersonalProfile();
  const [name, setName] = useState(saved ?? '');
  const [error, setError] = useState<string>();
  const normalized = name.trim();
  const dirty = normalized !== (saved ?? '');
  const email = account.email.toLocaleLowerCase('es-AR');

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!dirty) return;
    if (normalized.length > DISPLAY_NAME_MAX || hasControlCharacters(normalized)) {
      setError(`Ingresá un nombre de hasta ${DISPLAY_NAME_MAX} caracteres, sin símbolos especiales.`);
      return;
    }
    setError(undefined);
    try {
      const persisted = await save.mutateAsync(normalized || null);
      setName(persisted ?? '');
      toast({ tone: 'success', title: 'Cambios guardados', description: persisted ? `Te vamos a mostrar como ${persisted}.` : 'Quitaste tu nombre: vamos a mostrar tu correo.' });
    } catch (failure) {
      if (!isAbort(failure)) setError(profileError(failure));
    }
  };

  return (
    <form onSubmit={(event) => void submit(event)} noValidate>
      <div className="sx-card-body">
        <div className={styles.prof}>
          <Avatar name={saved || account.email} size="xl" />
          <div>
            <strong>{saved || email}</strong>
            <p>{roleLabel(account.role)}{account.isPlatformAdministrator && account.role !== 4 ? ', con acceso a la plataforma' : ''}</p>
          </div>
        </div>
        <div className={styles.f2}>
          <Field label="Nombre y apellido" value={name} maxLength={DISPLAY_NAME_MAX} autoComplete="name" disabled={save.isPending}
            onChange={(event) => { setName(event.target.value); setError(undefined); }} error={error}
            hint="Es el nombre que ve el equipo del gimnasio. Si lo dejás vacío, mostramos tu correo." />
          <div className={styles.fl}>
            <label className="sx-label" htmlFor="account-email">Email</label>
            <input id="account-email" className={`sx-input ${styles.ro}`} value={email} readOnly aria-describedby="account-email-hint" />
            <p className="sx-hint" id="account-email-hint">
              Es el correo con el que iniciás sesión. Para cambiarlo te mandamos un código al correo nuevo.{' '}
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

/** "Tus datos": display name (GET/PUT /api/account/profile) and the sign-in email, changed only with a code. */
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
        <NameForm saved={profile.data} onChangeEmail={onChangeEmail} />
      )}
    </div>
  );
}
