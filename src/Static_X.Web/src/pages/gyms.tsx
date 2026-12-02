import { useRef, useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { accountKey } from '@/auth/session';
import { ApiError, safeError } from '@/lib/api';
import { dateLabel, money, parseAdministrator, parseCents, parseEntry, parseGym, parsePage, parseSubscription, pendingOperation, rememberOperation } from '@/lib/gyms';
import type { Gym, Page, SubscriptionAction, SubscriptionOperation } from '@/lib/types';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { ErrorNotice, Loading } from '@/components/feedback';
import { numberLabel, subscriptionActionLabel, subscriptionKindLabel, subscriptionStatusLabel } from '@/lib/localization';

function Pagination({ data, change, label, disabled = false }: { data: Omit<Page<unknown>, 'items'>; change: (page: number) => void; label: string; disabled?: boolean }) {
  return <nav className="pagination" aria-label={`Paginación de ${label}`}><p>Página {numberLabel(data.page)} · {numberLabel(data.totalCount)} registros</p><div>
    <Button variant="outline" disabled={disabled || data.page <= 1} onClick={() => change(data.page - 1)} aria-label={`Página anterior de ${label}`}>Anterior</Button>
    <Button variant="outline" disabled={disabled || data.page * data.pageSize >= data.totalCount} onClick={() => change(data.page + 1)} aria-label={`Página siguiente de ${label}`}>Siguiente</Button>
  </div></nav>;
}

function usePlatformKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

function GymStatus({ gymId }: { gymId: number }) {
  const { session } = useSession();
  const key = usePlatformKey();
  const query = useQuery({ queryKey: ['platform', ...key, gymId, 'subscription', 1],
    queryFn: async ({ signal }) => parseSubscription(await session.privateGet(`/gyms/${gymId}/subscription?page=1&pageSize=20`, signal)) });
  if (query.isPending) return <span className="muted">Verificando estado…</span>;
  if (query.isError) return <Button variant="outline" onClick={() => { void query.refetch(); }}>Reintentar consulta de estado</Button>;
  return <span className={`state-badge ${query.data.status === 'Operational' ? 'is-active' : ''}`}>{subscriptionStatusLabel(query.data.status)}</span>;
}

function GymDetail({ gym, close }: { gym: Gym; close: () => void }) {
  const { session, state } = useSession();
  const key = usePlatformKey();
  const [historyPage, setHistoryPage] = useState(1);
  const [adminPage, setAdminPage] = useState(1);
  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  const [message, setMessage] = useState('');
  const [success, setSuccess] = useState('');
  const [pending, setPending] = useState<SubscriptionOperation | null>(() => pendingOperation(session, gym.id));
  const [confirmation, setConfirmation] = useState<SubscriptionAction | null>(null);
  const subscription = useQuery({ queryKey: ['platform', ...key, gym.id, 'subscription', historyPage],
    queryFn: async ({ signal }) => {
      const result = parseSubscription(await session.privateGet(`/gyms/${gym.id}/subscription?page=${historyPage}&pageSize=20`, signal));
      if (result.gymId !== gym.id) throw new Error('Unexpected gym');
      return result;
    } });
  const admins = useQuery({ queryKey: ['platform', ...key, gym.id, 'administrators', adminPage],
    queryFn: async ({ signal }) => {
      const result = parsePage(await session.privateGet(`/gyms/${gym.id}/administrators?page=${adminPage}&pageSize=20`, signal), parseAdministrator);
      if (result.items.some((a) => a.gymId !== gym.id)) throw new Error('Unexpected gym');
      return result;
    } });

  async function refresh() {
    await Promise.all([session.queryClient.invalidateQueries({ queryKey: ['platform'] }), session.queryClient.invalidateQueries({ queryKey: ['memberships'] })]);
  }

  async function execute(operation: SubscriptionOperation) {
    if (sending.current) return;
    const epoch = session.getEpoch();
    sending.current = true;
    setBusy(true); setMessage(''); setSuccess(''); setConfirmation(null);
    rememberOperation(session, gym.id, operation);
    setPending(operation);
    try {
      const receipt = parseEntry(await session.privatePost(`/gyms/${gym.id}/subscription/operations`, operation));
      if (epoch !== session.getEpoch()) return;
      rememberOperation(session, gym.id, null); setPending(null);
      setSuccess(`Operación registrada: ${subscriptionKindLabel(operation.action)}. Comprobante ${receipt.id}.`);
      if (operation.action === 'Suspend' && state.status === 'authenticated' && state.account.gymId === gym.id) {
        await session.restore();
        return;
      }
      await refresh();
    } catch (error) {
      if (epoch !== session.getEpoch()) return;
      const definitive = error instanceof ApiError && [400, 401, 403, 404, 409].includes(error.status);
      if (definitive) {
        rememberOperation(session, gym.id, null); setPending(null);
        setMessage(error.status === 409 ? 'La operación entra en conflicto con el estado actual. Revise la deuda, el precio y el estado actualizados antes de enviar una nueva operación.' : safeError(error, 'No se aceptó la operación del gimnasio.'));
        await refresh();
      } else setMessage('El resultado es incierto. No cree otra operación. Reintente exactamente la solicitud guardada para recuperar su comprobante original.');
    } finally {
      sending.current = false;
      if (epoch === session.getEpoch()) setBusy(false);
    }
  }

  function lifecycle(action: SubscriptionAction) {
    void execute({ action, key: crypto.randomUUID(), amountCents: 0 });
  }

  function submitAmount(event: FormEvent<HTMLFormElement>, action: 'Price' | 'Payment') {
    event.preventDefault();
    if (busy || pending) return;
    const fields = new FormData(event.currentTarget);
    try {
      const amountCents = parseCents(String(fields.get('amount')));
      let receivedAt: string | undefined;
      if (action === 'Payment') {
        if (!subscription.data || amountCents > subscription.data.debtCents) throw new Error('El pago no puede superar la deuda actual.');
        const date = new Date(String(fields.get('receivedAt')));
        if (!Number.isFinite(date.getTime()) || date.getTime() > Date.now()) throw new Error('Ingrese una fecha de recepción válida que no sea futura.');
        receivedAt = date.toISOString();
      }
      void execute({ action, key: crypto.randomUUID(), amountCents, ...(receivedAt ? { receivedAt } : {}) });
    } catch (error) { setMessage(error instanceof Error ? error.message : 'Revise el importe.'); }
  }

  const disabled = busy || pending !== null;
  const admittedAdmin = admins.data?.items.some((a) => a.emailConfirmed && a.isAccepted && a.isEnabled && !a.isBlocked);
  return <section className="gym-detail" aria-label={`Detalles de ${gym.nombre}`} aria-busy={busy}>
    <div className="page-heading"><div><p className="eyebrow">SUSCRIPCIÓN A LA PLATAFORMA</p><h2>{gym.nombre}</h2></div><Button variant="outline" disabled={busy} onClick={close}>Volver a gimnasios</Button></div>
    {message ? <ErrorNotice message={message} /> : null}
    {success ? <p role="status" className="operation-success">{success}</p> : null}
    {pending ? <div className="retry-operation"><p>Solicitud guardada: {subscriptionKindLabel(pending.action)} · {money(pending.amountCents)}{pending.receivedAt ? ` · Recibido ${dateLabel(pending.receivedAt)}` : ''}</p><Button disabled={busy} onClick={() => { void execute(pending); }}>Reintentar la misma operación</Button></div> : null}
    {subscription.isPending ? <Loading>Cargando suscripción…</Loading> : subscription.isError ? <ErrorNotice message={safeError(subscription.error, 'No se pudo cargar la suscripción.')} retry={() => { void subscription.refetch(); }} /> : <>
      <dl className="subscription-summary"><div><dt>Estado</dt><dd>{subscriptionStatusLabel(subscription.data.status)}</dd></div><div><dt>Precio mensual</dt><dd>{money(subscription.data.monthlyPriceCents)}</dd></div><div><dt>Deuda actual</dt><dd>{money(subscription.data.debtCents)}</dd></div><div><dt>Fin efectivo del período</dt><dd>{dateLabel(subscription.data.effectivePeriodEnd)}</dd></div></dl>
      <p className="page-description">La deuda es informativa. La suspensión siempre es manual. Los precios se aplican a períodos futuros; la suspensión pausa el tiempo restante sin condonar la deuda. Los pagos de alumnos se administran por separado.</p>
      <div className="operation-grid">
        <form onSubmit={(event) => submitAmount(event, 'Price')}><fieldset disabled={disabled}><legend>Precio mensual</legend><label htmlFor="monthly-price">Precio mensual (ARS)</label><Input id="monthly-price" name="amount" inputMode="decimal" placeholder="0.00" required /><p className="field-hint">Hasta dos decimales separados por un punto. Solo para nuevos períodos.</p><Button type="submit">Guardar precio mensual</Button></fieldset></form>
        <form onSubmit={(event) => submitAmount(event, 'Payment')}><fieldset disabled={disabled || subscription.data.debtCents === 0}><legend>Pago manual</legend><label htmlFor="payment-amount">Importe del pago (ARS)</label><Input id="payment-amount" name="amount" inputMode="decimal" placeholder="0.00" required /><label htmlFor="received-date">Fecha de recepción</label><Input id="received-date" name="receivedAt" type="datetime-local" required /><p className="field-hint">Registre solo dinero efectivamente recibido. No se admiten créditos ni fechas de recepción futuras.</p><Button type="submit">Registrar pago</Button></fieldset></form>
      </div>
      <div className="lifecycle-actions"><h3>Acceso al gimnasio</h3>
        {subscription.data.status === 'Pending' ? <><p className="muted">La primera habilitación requiere un precio positivo y un administrador admitido, confirmado, habilitado y sin bloqueo. El servidor verifica todos los requisitos.</p><Button disabled={disabled || subscription.data.monthlyPriceCents <= 0 || (!admittedAdmin && admins.data?.totalCount === admins.data?.items.length)} onClick={() => setConfirmation('Enable')}>Habilitar gimnasio</Button></> : <Button disabled={disabled} onClick={() => setConfirmation(subscription.data.status === 'Operational' ? 'Suspend' : 'Resume')}>{subscriptionActionLabel(subscription.data.status === 'Operational' ? 'Suspend' : 'Resume')}</Button>}
        {confirmation ? <div className="confirmation" role="group" aria-label={`Confirmar ${subscriptionKindLabel(confirmation).toLocaleLowerCase('es-AR')}`}><p>{confirmation === 'Suspend' ? '¿Suspender el acceso de todas las membresías de este gimnasio? Los demás gimnasios no se verán afectados. Se revocarán las sesiones que tengan seleccionado este gimnasio.' : confirmation === 'Enable' ? '¿Habilitar este gimnasio e iniciar ahora su primer cargo mensual?' : '¿Reanudar el acceso al gimnasio y continuar el período conservado? La deuda existente se mantiene.'}</p><Button autoFocus disabled={disabled} onClick={() => lifecycle(confirmation)}>Confirmar {subscriptionKindLabel(confirmation).toLocaleLowerCase('es-AR')}</Button><Button variant="outline" onClick={() => setConfirmation(null)}>Cancelar</Button></div> : null}
      </div>
      <div className="directory-panel"><h3 className="panel-heading">Historial de suscripción</h3><p className="directory-summary">Solo se muestran movimientos guardados. La deuda actual incluye períodos devengados y no equivale a la suma de esta página.</p>
        {subscription.data.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Historial de suscripción"><table><thead><tr><th>Registro</th><th>Tipo</th><th>Importe</th><th>Deuda al registrar</th><th>Período</th><th>Recepción</th><th>Comprobante / operador</th></tr></thead><tbody>{subscription.data.items.map((entry) => <tr key={entry.id}><td>{dateLabel(entry.recordedAt)}</td><td>{subscriptionKindLabel(entry.kind)}</td><td>{money(entry.amountCents)}</td><td>{money(entry.debtCents)}</td><td>{entry.periodSequence === null ? '—' : `#${numberLabel(entry.periodSequence)}`}<br />{entry.periodStart ? `${dateLabel(entry.periodStart)} – ${dateLabel(entry.periodEnd)}` : '—'}</td><td>{entry.receivedAt ? dateLabel(entry.receivedAt) : '—'}</td><td>{entry.id}<br /><span className="muted">{entry.actorId}</span></td></tr>)}</tbody></table></div> : <div className="empty-state"><p>No hay movimientos de suscripción guardados.</p></div>}
        <Pagination data={subscription.data} change={setHistoryPage} label="historial" disabled={busy} />
      </div>
    </>}
    <div className="directory-panel"><h3 className="panel-heading">Administradores</h3>
      {admins.isPending ? <Loading>Cargando administradores…</Loading> : admins.isError ? <ErrorNotice message={safeError(admins.error, 'No se pudieron cargar los administradores.')} retry={() => { void admins.refetch(); }} /> : <>
        {admins.data.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Administradores del gimnasio"><table><thead><tr><th>Correo electrónico</th><th>Confirmación del correo</th><th>Aceptación de membresía</th><th>Acceso de membresía</th><th>Bloqueo</th></tr></thead><tbody>{admins.data.items.map((admin) => <tr key={admin.accountId}><th scope="row">{admin.email}</th><td>{admin.emailConfirmed ? 'Confirmado' : 'Sin confirmar'}</td><td>{admin.isAccepted ? 'Aceptada' : 'Pendiente de aceptación'}</td><td>{admin.isEnabled ? 'Habilitado' : 'Deshabilitado'}</td><td>{admin.isBlocked ? 'Bloqueado' : 'Sin bloqueo'}</td></tr>)}</tbody></table></div> : <div className="empty-state"><p>No se encontraron administradores.</p></div>}
        <Pagination data={admins.data} change={setAdminPage} label="administradores" disabled={busy} />
      </>}
    </div>
  </section>;
}

export default function GymsPage() {
  const { session } = useSession();
  const key = usePlatformKey();
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<Gym | null>(null);
  const gyms = useQuery({ queryKey: ['platform', ...key, 'gyms', page],
    queryFn: async ({ signal }) => parsePage(await session.privateGet(`/gyms?page=${page}&pageSize=20`, signal), parseGym) });
  return <section className="page-content"><p className="eyebrow">CONTROL PRIVADO DE LA PLATAFORMA</p><h1>Gimnasios</h1><p className="page-description">Administre las suscripciones de gimnasios y los pagos registrados manualmente. Los permisos de la plataforma no conceden acceso a los datos de alumnos de cada gimnasio.</p>
    {selected ? <GymDetail key={selected.id} gym={selected} close={() => setSelected(null)} /> : <div className="directory-panel">
      {gyms.isPending ? <Loading>Cargando gimnasios…</Loading> : gyms.isError ? <ErrorNotice message={safeError(gyms.error, 'No se pudieron cargar los gimnasios.')} retry={() => { void gyms.refetch(); }} /> : <>
        {gyms.data.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Lista de gimnasios"><table><thead><tr><th>Gimnasio</th><th>Estado de suscripción</th><th>Administración</th></tr></thead><tbody>{gyms.data.items.map((gym) => <tr key={gym.id}><th scope="row">{gym.nombre}</th><td><GymStatus gymId={gym.id} /></td><td><Button variant="outline" onClick={() => setSelected(gym)} aria-label={`Administrar ${gym.nombre}`}>Administrar</Button></td></tr>)}</tbody></table></div> : <div className="empty-state"><h2>No se encontraron gimnasios</h2><p>No se devolvieron gimnasios para esta página.</p></div>}
        <Pagination data={gyms.data} change={setPage} label="gimnasios" />
      </>}
    </div>}
  </section>;
}
