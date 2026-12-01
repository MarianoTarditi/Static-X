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

function Pagination({ data, change, label, disabled = false }: { data: Omit<Page<unknown>, 'items'>; change: (page: number) => void; label: string; disabled?: boolean }) {
  return <nav className="pagination" aria-label={`${label} pagination`}><p>Page {data.page} · {data.totalCount} records</p><div>
    <Button variant="outline" disabled={disabled || data.page <= 1} onClick={() => change(data.page - 1)} aria-label={`Previous ${label} page`}>Previous</Button>
    <Button variant="outline" disabled={disabled || data.page * data.pageSize >= data.totalCount} onClick={() => change(data.page + 1)} aria-label={`Next ${label} page`}>Next</Button>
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
  if (query.isPending) return <span className="muted">Checking status…</span>;
  if (query.isError) return <Button variant="outline" onClick={() => { void query.refetch(); }}>Retry status</Button>;
  return <span className={`state-badge ${query.data.status === 'Operational' ? 'is-active' : ''}`}>{query.data.status}</span>;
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
      setSuccess(`${operation.action} recorded. Receipt ${receipt.id}.`);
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
        setMessage(error.status === 409 ? 'The operation conflicts with current state. Review refreshed debt, price and status before submitting a new operation.' : safeError(error, 'The gym operation was not accepted.'));
        await refresh();
      } else setMessage('The outcome is uncertain. Do not create another operation. Retry the exact saved request to recover its original receipt.');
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
        if (!subscription.data || amountCents > subscription.data.debtCents) throw new Error('Payment cannot exceed the current debt.');
        const date = new Date(String(fields.get('receivedAt')));
        if (!Number.isFinite(date.getTime()) || date.getTime() > Date.now()) throw new Error('Enter a valid received date that is not in the future.');
        receivedAt = date.toISOString();
      }
      void execute({ action, key: crypto.randomUUID(), amountCents, ...(receivedAt ? { receivedAt } : {}) });
    } catch (error) { setMessage(error instanceof Error ? error.message : 'Check the amount.'); }
  }

  const disabled = busy || pending !== null;
  const admittedAdmin = admins.data?.items.some((a) => a.emailConfirmed && a.isAccepted && a.isEnabled && !a.isBlocked);
  return <section className="gym-detail" aria-label={`${gym.nombre} details`} aria-busy={busy}>
    <div className="page-heading"><div><p className="eyebrow">PLATFORM SUBSCRIPTION</p><h2>{gym.nombre}</h2></div><Button variant="outline" disabled={busy} onClick={close}>Back to gyms</Button></div>
    {message ? <ErrorNotice message={message} /> : null}
    {success ? <p role="status" className="operation-success">{success}</p> : null}
    {pending ? <div className="retry-operation"><p>Saved request: {pending.action} · {money(pending.amountCents)}{pending.receivedAt ? ` · Received ${dateLabel(pending.receivedAt)}` : ''}</p><Button disabled={busy} onClick={() => { void execute(pending); }}>Retry exact operation</Button></div> : null}
    {subscription.isPending ? <Loading>Loading subscription…</Loading> : subscription.isError ? <ErrorNotice message={safeError(subscription.error, 'Unable to load subscription.')} retry={() => { void subscription.refetch(); }} /> : <>
      <dl className="subscription-summary"><div><dt>Status</dt><dd>{subscription.data.status}</dd></div><div><dt>Monthly price</dt><dd>{money(subscription.data.monthlyPriceCents)}</dd></div><div><dt>Current debt</dt><dd>{money(subscription.data.debtCents)}</dd></div><div><dt>Effective period end</dt><dd>{dateLabel(subscription.data.effectivePeriodEnd)}</dd></div></dl>
      <p className="page-description">Debt is informational. Suspension is always manual. Prices apply to future periods; suspension pauses remaining time without forgiving debt. Student payments are separate.</p>
      <div className="operation-grid">
        <form onSubmit={(event) => submitAmount(event, 'Price')}><fieldset disabled={disabled}><legend>Monthly price</legend><label htmlFor="monthly-price">Monthly price (ARS)</label><Input id="monthly-price" name="amount" inputMode="decimal" placeholder="0.00" required /><p className="field-hint">Up to two decimal places. New periods only.</p><Button type="submit">Save monthly price</Button></fieldset></form>
        <form onSubmit={(event) => submitAmount(event, 'Payment')}><fieldset disabled={disabled || subscription.data.debtCents === 0}><legend>Manual payment</legend><label htmlFor="payment-amount">Payment amount (ARS)</label><Input id="payment-amount" name="amount" inputMode="decimal" placeholder="0.00" required /><label htmlFor="received-date">Received date</label><Input id="received-date" name="receivedAt" type="datetime-local" required /><p className="field-hint">Record only money actually received. No credits or future receipt dates.</p><Button type="submit">Record payment</Button></fieldset></form>
      </div>
      <div className="lifecycle-actions"><h3>Gym access</h3>
        {subscription.data.status === 'Pending' ? <><p className="muted">First enablement requires a positive price and an admitted, confirmed, enabled and unblocked administrator. The server verifies all prerequisites.</p><Button disabled={disabled || subscription.data.monthlyPriceCents <= 0 || (!admittedAdmin && admins.data?.totalCount === admins.data?.items.length)} onClick={() => setConfirmation('Enable')}>Enable gym</Button></> : <Button disabled={disabled} onClick={() => setConfirmation(subscription.data.status === 'Operational' ? 'Suspend' : 'Resume')}>{subscription.data.status === 'Operational' ? 'Suspend gym' : 'Resume gym'}</Button>}
        {confirmation ? <div className="confirmation" role="group" aria-label={`Confirm ${confirmation}`}><p>{confirmation === 'Suspend' ? 'Suspend access for every membership in this gym? Other gyms are unaffected. Existing selected sessions will be revoked.' : confirmation === 'Enable' ? 'Enable this gym and start its first monthly charge now?' : 'Resume gym access and continue the conserved period? Existing debt remains.'}</p><Button autoFocus disabled={disabled} onClick={() => lifecycle(confirmation)}>Confirm {confirmation.toLowerCase()}</Button><Button variant="outline" onClick={() => setConfirmation(null)}>Cancel</Button></div> : null}
      </div>
      <div className="directory-panel"><h3 className="panel-heading">Subscription history</h3><p className="directory-summary">Persisted entries only. Current debt includes accrued periods and is not a sum of this page.</p>
        {subscription.data.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Subscription history"><table><thead><tr><th>Recorded</th><th>Kind</th><th>Amount</th><th>Debt at entry</th><th>Period</th><th>Received</th><th>Receipt / actor</th></tr></thead><tbody>{subscription.data.items.map((entry) => <tr key={entry.id}><td>{dateLabel(entry.recordedAt)}</td><td>{entry.kind}</td><td>{money(entry.amountCents)}</td><td>{money(entry.debtCents)}</td><td>{entry.periodSequence === null ? '—' : `#${entry.periodSequence}`}<br />{entry.periodStart ? `${dateLabel(entry.periodStart)} – ${dateLabel(entry.periodEnd)}` : '—'}</td><td>{entry.receivedAt ? dateLabel(entry.receivedAt) : '—'}</td><td>{entry.id}<br /><span className="muted">{entry.actorId}</span></td></tr>)}</tbody></table></div> : <div className="empty-state"><p>No persisted subscription entries.</p></div>}
        <Pagination data={subscription.data} change={setHistoryPage} label="history" disabled={busy} />
      </div>
    </>}
    <div className="directory-panel"><h3 className="panel-heading">Administrators</h3>
      {admins.isPending ? <Loading>Loading administrators…</Loading> : admins.isError ? <ErrorNotice message={safeError(admins.error, 'Unable to load administrators.')} retry={() => { void admins.refetch(); }} /> : <>
        {admins.data.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Gym administrators"><table><thead><tr><th>Email</th><th>Email confirmation</th><th>Membership acceptance</th><th>Membership access</th><th>Blocking</th></tr></thead><tbody>{admins.data.items.map((admin) => <tr key={admin.accountId}><th scope="row">{admin.email}</th><td>{admin.emailConfirmed ? 'Confirmed' : 'Unconfirmed'}</td><td>{admin.isAccepted ? 'Accepted' : 'Pending acceptance'}</td><td>{admin.isEnabled ? 'Enabled' : 'Disabled'}</td><td>{admin.isBlocked ? 'Blocked' : 'Not blocked'}</td></tr>)}</tbody></table></div> : <div className="empty-state"><p>No administrators found.</p></div>}
        <Pagination data={admins.data} change={setAdminPage} label="administrators" disabled={busy} />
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
  return <section className="page-content"><p className="eyebrow">PRIVATE PLATFORM CONTROL</p><h1>Gyms</h1><p className="page-description">Manage gym subscriptions and manually recorded payments. Platform authority does not grant access to tenant student data.</p>
    {selected ? <GymDetail key={selected.id} gym={selected} close={() => setSelected(null)} /> : <div className="directory-panel">
      {gyms.isPending ? <Loading>Loading gyms…</Loading> : gyms.isError ? <ErrorNotice message={safeError(gyms.error, 'Unable to load gyms.')} retry={() => { void gyms.refetch(); }} /> : <>
        {gyms.data.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Gym list"><table><thead><tr><th>Gym</th><th>Subscription status</th><th>Manage</th></tr></thead><tbody>{gyms.data.items.map((gym) => <tr key={gym.id}><th scope="row">{gym.nombre}</th><td><GymStatus gymId={gym.id} /></td><td><Button variant="outline" onClick={() => setSelected(gym)} aria-label={`Manage ${gym.nombre}`}>Manage</Button></td></tr>)}</tbody></table></div> : <div className="empty-state"><h2>No gyms found</h2><p>No gyms were returned for this page.</p></div>}
        <Pagination data={gyms.data} change={setPage} label="gyms" />
      </>}
    </div>}
  </section>;
}
