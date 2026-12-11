import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { accountKey, roleLabel, type Account, type Session } from '@/auth/session';
import { MembershipSelector, WorkspaceName } from '@/components/membership-selector';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { ErrorNotice, Loading } from '@/components/feedback';
import { ApiError, safeError } from '@/lib/api';
import { AccountSessions } from './account-sessions';

export default function AccountPage() {
  const { state, session } = useSession();
  if (state.status !== 'authenticated') return null;
  const { account } = state;
  return <section className="page-content"><p className="eyebrow">CONECTADO A STATIC-X</p><h1>Su cuenta</h1><p className="page-description">Su cuenta personal tiene una sesión iniciada. El acceso a los gimnasios depende de sus membresías disponibles.</p>
    <dl className="account-details"><div><dt>Correo electrónico</dt><dd>{account.email}</dd></div><div><dt>Acceso</dt><dd>{roleLabel(account.role)}{account.isPlatformAdministrator && account.gymId !== null ? ' · Administrador de la plataforma' : ''}</dd></div><div><dt>Espacio de trabajo</dt><dd><WorkspaceName /></dd></div></dl>
    <div className="account-details"><MembershipSelector /></div>
    <PersonalProfile key={`profile:${JSON.stringify(accountKey(account))}`} account={account} session={session} />
    <LoginEmailChange key={`email:${JSON.stringify(accountKey(account))}`} session={session} />
    <AccountSessions key={`sessions:${JSON.stringify(accountKey(account))}`} account={account} session={session} />
  </section>;
}

const profilePath = '/account/profile';

function LoginEmailChange({ session }: { session: Session }) {
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');

  async function submit(event: FormEvent<HTMLFormElement>, confirm: boolean) {
    event.preventDefault();
    if (busy) return;
    const form = event.currentTarget;
    const fields = new FormData(form);
    const epoch = session.getEpoch();
    setBusy(true);
    setMessage('');
    setError('');
    try {
      if (confirm) {
        await session.privatePost('/account/login-email/confirm', { code: fields.get('code') });
        if (session.getEpoch() === epoch) await session.restore();
      } else {
        await session.privatePost('/account/login-email/request', { newEmail: fields.get('newEmail'), currentPassword: fields.get('currentPassword') });
        if (session.getEpoch() !== epoch) return;
        form.reset();
        setMessage('Revise su correo nuevo y pegue el código de verificación. Vence en 30 minutos.');
      }
    } catch (failure) {
      if (session.getEpoch() !== epoch) return;
      if (failure instanceof ApiError && failure.status === 409) setError('Revise si tiene una invitación vigente o si el correo indicado ya está en uso.');
      else if (failure instanceof ApiError && failure.status === 400) setError(confirm ? 'El código no es válido o ya venció.' : 'Revise el correo nuevo y la contraseña actual.');
      else setError(safeError(failure, 'No se pudo procesar el cambio de correo. Intente nuevamente.'));
    } finally { setBusy(false); }
  }

  return <section className="setup-panel" aria-labelledby="login-email-title">
    <h2 id="login-email-title">Correo de inicio de sesión</h2>
    <p>Una vez confirmado el cambio, deberá volver a iniciar sesión con su correo nuevo.</p>
    <form className="setup-form" onSubmit={(event) => { void submit(event, false); }}>
      <label>Correo nuevo<Input name="newEmail" type="email" autoComplete="email" maxLength={256} required disabled={busy} /></label>
      <label>Contraseña actual<Input name="currentPassword" type="password" autoComplete="current-password" maxLength={1024} required disabled={busy} /></label>
      <Button type="submit" disabled={busy}>Solicitar código</Button>
    </form>
    {message ? <p role="status">{message}</p> : null}
    <form className="setup-form" onSubmit={(event) => { void submit(event, true); }}>
      <label>Código de verificación<Input name="code" autoComplete="off" spellCheck={false} maxLength={4096} required disabled={busy} /></label>
      <Button type="submit" disabled={busy}>Confirmar cambio de correo</Button>
    </form>
    {error ? <ErrorNotice message={error} /> : null}
  </section>;
}

function parseProfile(value: unknown) {
  if (!value || typeof value !== 'object' || !('displayName' in value) ||
    (value.displayName !== null && typeof value.displayName !== 'string')) throw new Error('Invalid personal profile');
  return { displayName: value.displayName };
}

function PersonalProfile({ account, session }: { account: Account; session: Session }) {
  const key = ['personal-profile', ...accountKey(account)];
  const query = useQuery({ queryKey: key, queryFn: async ({ signal }) => parseProfile(await session.privateGet(profilePath, signal)) });
  const [draft, setDraft] = useState<string>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);

  async function save(event: FormEvent) {
    event.preventDefault();
    if (!query.data || saving) return;
    const name = (draft ?? query.data.displayName ?? '').trim();
    const epoch = session.getEpoch();
    setError('');
    setSaved(false);
    setSaving(true);
    try {
      const profile = parseProfile(await session.privatePut(profilePath, { displayName: name || null }));
      if (session.getEpoch() !== epoch) return;
      session.queryClient.setQueryData(key, profile);
      setDraft(undefined);
      setSaved(true);
    } catch (failure) {
      if (session.getEpoch() === epoch) setError(safeError(failure, 'No se pudo guardar el nombre visible. Intente nuevamente.'));
    } finally { setSaving(false); }
  }

  return <section className="setup-panel" aria-labelledby="personal-profile-title">
    <h2 id="personal-profile-title">Perfil personal</h2>
    {query.isPending ? <Loading>Cargando perfil…</Loading> : null}
    {query.isError ? <ErrorNotice message={safeError(query.error, 'No se pudo cargar el perfil.')} retry={() => { void query.refetch(); }} /> : null}
    {query.data ? <form className="setup-form" onSubmit={(event) => { void save(event); }}>
      <label>Nombre visible<Input value={draft ?? query.data.displayName ?? ''} maxLength={100} autoComplete="nickname" disabled={saving}
        onChange={(event) => { setDraft(event.target.value); setSaved(false); }} /></label>
      <Button type="submit" disabled={saving || draft === undefined}>{saving ? 'Guardando…' : 'Guardar nombre'}</Button>
    </form> : null}
    {saved ? <p role="status">Nombre visible guardado.</p> : null}
    {error ? <ErrorNotice message={error} /> : null}
  </section>;
}
