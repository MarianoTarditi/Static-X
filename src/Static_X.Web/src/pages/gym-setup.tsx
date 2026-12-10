import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { accountKey, type Account, type Session } from '@/auth/session';
import { Button } from '@/components/ui/button';
import { ErrorNotice, Loading } from '@/components/feedback';
import { ApiError, safeError } from '@/lib/api';
import { StudentImportPanel } from './student-import-panel';

const setupPath = '/gym/settings/setup';
const labels = { Profile: 'Perfil del gimnasio', Plans: 'Planes y precios', Payments: 'Ajustes de cobro', Review: 'Revisión final', Completed: 'Configuración completada' };
type Step = keyof typeof labels;
const steps: Step[] = ['Profile', 'Plans', 'Payments', 'Review'];

function object(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid settings response');
  return value as Record<string, unknown>;
}

function setupStep(value: unknown): Step {
  const { step } = object(value);
  if (typeof step !== 'string' || !Object.hasOwn(labels, step)) throw new Error('Invalid setup step');
  return step as Step;
}

export default function GymSetupPage() {
  const { session, state } = useSession();
  if (state.status !== 'authenticated' || state.account.role !== 1 || state.account.gymId === null) return null;
  return <Setup key={JSON.stringify(accountKey(state.account))} session={session} account={state.account} />;
}

function Setup({ session, account }: { session: Session; account: Account }) {
  const key = ['gym-setup', ...accountKey(account)];
  const query = useQuery({ queryKey: key, queryFn: async ({ signal }) => setupStep(await session.privateGet(setupPath, signal)) });
  const [working, setWorking] = useState(false);
  const [error, setError] = useState('');
  const step = query.data;

  async function move(next: Step) {
    setWorking(true);
    setError('');
    const epoch = session.getEpoch();
    try {
      const saved = setupStep(await session.privatePut(setupPath, { step: next }));
      if (session.getEpoch() === epoch) session.queryClient.setQueryData(key, saved);
    } catch (failure) {
      if (session.getEpoch() === epoch) setError(safeError(failure, 'No se pudo guardar el progreso. Intente nuevamente.'));
    } finally { setWorking(false); }
  }

  return <section className="setup-page">
    <header><p className="eyebrow">PUESTA EN MARCHA</p><h1>Configuración inicial</h1>
      <p>El progreso se guarda para que pueda continuar en otra sesión.</p></header>
    {query.isPending ? <Loading>Cargando configuración…</Loading> : null}
    {query.isError ? <ErrorNotice message={safeError(query.error, 'No se pudo consultar la configuración.')} retry={() => { void query.refetch(); }} /> : null}
    {step ? <>
      <ol className="setup-steps" aria-label="Pasos de configuración">{steps.map((item) => <li key={item} aria-current={step === item ? 'step' : undefined}>{labels[item]}</li>)}</ol>
      <div className="setup-panel">
        <h2>{labels[step]}</h2>
        {error ? <ErrorNotice message={error} /> : null}
        {step === 'Profile' || step === 'Payments' ? <SettingsForm key={step} step={step} session={session} account={account} disabled={working} /> : null}
        {step === 'Plans' ? <PlanForm session={session} account={account} disabled={working} /> : null}
        {step === 'Review' || step === 'Completed' ? <StudentImportPanel session={session} disabled={working} /> : null}
        {step !== 'Completed' ? <div className="setup-actions">
          {step !== 'Profile' ? <Button variant="outline" disabled={working} onClick={() => { void move(steps[steps.indexOf(step) - 1]); }}>Volver</Button> : null}
          <Button disabled={working} onClick={() => { void move(steps[steps.indexOf(step) + 1] ?? 'Completed'); }}>
            {working ? 'Guardando progreso…' : step === 'Review' ? 'Finalizar configuración' : 'Continuar'}
          </Button>
        </div> : null}
      </div>
    </> : null}
  </section>;
}

const profileFields = [ ['displayName', 'Nombre visible'], ['address', 'Dirección'], ['phone', 'Teléfono'], ['contactEmail', 'Correo de contacto'] ] as const;
const paymentFields = [ ['enrollmentFeeCents', 'Inscripción (centavos de ARS)', 10000000000], ['cashDiscountBasisPoints', 'Descuento en efectivo (puntos básicos; 100 = 1 %)', 9999] ] as const;

function SettingsForm({ step, session, account, disabled }: { step: 'Profile' | 'Payments'; session: Session; account: Account; disabled: boolean }) {
  const profile = step === 'Profile';
  const path = profile ? '/gym/settings/profile' : '/gym/settings/student-payments';
  const key = ['setup-settings', path, ...accountKey(account)];
  const query = useQuery({ queryKey: key, queryFn: async ({ signal }) => object(await session.privateGet(path, signal)) });
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState('');
  const [failed, setFailed] = useState(false);

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const body = profile ? Object.fromEntries(profileFields.map(([name]) => [name, form.get(name)]))
      : Object.fromEntries(paymentFields.map(([name]) => [name, Number(form.get(name))]));
    setSaving(true);
    setMessage('');
    const epoch = session.getEpoch();
    try {
      const result = object(await session.privatePut(path, body));
      if (session.getEpoch() !== epoch) return;
      session.queryClient.setQueryData(key, result);
      setFailed(false);
      setMessage('Cambios guardados.');
    } catch (error) {
      setFailed(true);
      setMessage(safeError(error, 'No se pudieron guardar los cambios.'));
    } finally { setSaving(false); }
  }

  if (query.isPending) return <Loading>Cargando ajustes…</Loading>;
  if (!query.data) return <ErrorNotice message="No se pudieron cargar los ajustes." retry={() => { void query.refetch(); }} />;
  const values = query.data;
  return <form className="setup-form" onSubmit={(event) => { void save(event); }}>
    {profile ? profileFields.map(([name, label]) => <label key={name}>{label}<input name={name} defaultValue={typeof values[name] === 'string' ? values[name] : ''} /></label>)
      : paymentFields.map(([name, label, max]) => <label key={name}>{label}<input name={name} type="number" min={0} max={max} required defaultValue={typeof values[name] === 'number' ? values[name] : 0} /></label>)}
    <Button variant="outline" disabled={disabled || saving}>Guardar cambios</Button>
    {message ? <p role={failed ? 'alert' : 'status'}>{message}</p> : null}
  </form>;
}

function PlanForm({ session, account, disabled }: { session: Session; account: Account; disabled: boolean }) {
  const path = '/gym/settings/plans';
  const key = ['setup-plans', ...accountKey(account)];
  const query = useQuery({ queryKey: key, queryFn: async ({ signal }) => {
    const value = await session.privateGet(path, signal);
    if (!Array.isArray(value)) throw new Error('Invalid plan list');
    return value.map(object).filter(p => typeof p.id === 'number' && typeof p.name === 'string').map(p => ({ id: p.id as number, name: p.name as string }));
  } });
  const [saving, setSaving] = useState(false);
  const [feedback, setFeedback] = useState<{ error: boolean; text: string }>();

  async function save(event: FormEvent<HTMLFormElement>, price: boolean) {
    event.preventDefault();
    const form = event.currentTarget;
    const fields = new FormData(form);
    setSaving(true);
    setFeedback(undefined);
    const epoch = session.getEpoch();
    try {
      if (price) {
        await session.privatePost(`${path}/${Number(fields.get('planId'))}/prices`, { amountCents: Number(fields.get('amount')), effectiveFrom: fields.get('date') });
      } else {
        await session.privatePost(path, { name: fields.get('name') });
        if (epoch === session.getEpoch()) void session.queryClient.invalidateQueries({ queryKey: key });
      }
      form.reset();
      setFeedback({ error: false, text: price ? 'Precio programado.' : 'Plan creado.' });
    } catch (error) {
      setFeedback({ error: true, text: error instanceof ApiError && error.status === 409 ? 'Ya existe un precio para esa fecha.' : safeError(error, 'No se pudo guardar. Revise los datos.') });
    } finally { setSaving(false); }
  }

  return <>
    <form className="setup-form" onSubmit={(event) => { void save(event, false); }}>
      <label>Nombre del plan<input name="name" required maxLength={100} /></label>
      <Button variant="outline" disabled={disabled || saving}>Crear plan</Button>
    </form>
    {query.isError ? <ErrorNotice message="No se pudieron cargar los planes." retry={() => { void query.refetch(); }} /> : null}
    {query.data?.length ? <form className="setup-form" onSubmit={(event) => { void save(event, true); }}>
      <label>Plan<select name="planId">{query.data.map(plan => <option key={plan.id} value={plan.id}>{plan.name}</option>)}</select></label>
      <label>Precio (centavos de ARS)<input name="amount" type="number" min={1} max={10000000000} required /></label>
      <label>Fecha de vigencia<input name="date" type="date" required /></label>
      <Button variant="outline" disabled={disabled || saving}>Programar precio</Button>
    </form> : null}
    {feedback ? <p role={feedback.error ? 'alert' : 'status'}>{feedback.text}</p> : null}
  </>;
}
