import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Badge, Button, DataTable, EmptyState, Field, Icon, MetricCard, Modal, Segmented, useToast, type DataTableColumn } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { formatCount, formatDate, formatMoney } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import { usePageTitle } from '@/lib/usePageTitle';
import { GYM_PAGE_SIZE, useGymAdminMutations, useGymAdministratorLists, useGymSubscriptions, useGyms, type GymSort, type SubscriptionStatus } from '../api';
import { EMAIL_REGISTERED, STATUS, gymInitials, isReadyAdmin } from '../labels';
import styles from './Platform.module.css';
import dt from '@/components/ui/DataTable.module.css';

type Filter = 'all' | SubscriptionStatus;
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Sortable column keys mapped to their URL value (?orden=). Name, status and price sort on the server across pages. */
type SortKey = 'gym' | 'status' | 'price' | 'debt' | 'period' | 'admin';
const SORT_PARAM: Record<SortKey, string> = { gym: 'gimnasio', status: 'estado', price: 'precio', debt: 'deuda', period: 'periodo', admin: 'administrador' };
const SERVER_SORT: Partial<Record<SortKey, GymSort>> = { gym: 'name', status: 'status', price: 'price' };

/** Reads ?orden=&dir= into a whitelisted sort; anything else keeps the server's default order. */
function sortFromParams(orden: string | null, dir: string | null): { key: SortKey; descending: boolean } | null {
  const key = (Object.keys(SORT_PARAM) as SortKey[]).find((candidate) => SORT_PARAM[candidate] === orden);
  return key ? { key, descending: dir === 'desc' } : null;
}

/** Platform gym list (/gyms): subscription state per gym and provisioning of a new gym with its first administrator. */
export function PlatformGymsScreen() {
  usePageTitle('Gimnasios');
  const navigate = useNavigate();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const sort = sortFromParams(params.get('orden'), params.get('dir'));
  const serverSort = sort && SERVER_SORT[sort.key] ? { key: SERVER_SORT[sort.key]!, descending: sort.descending } : null;
  const [page, setPage] = useState(1);
  const gyms = useGyms(page, serverSort);
  const ids = gyms.data?.items.map((gym) => gym.id) ?? [];
  const subscriptions = useGymSubscriptions(ids);
  const admins = useGymAdministratorLists(ids);
  const [filter, setFilter] = useState<Filter>('all');
  const [withDebt, setWithDebt] = useState(false);
  const [provisioning, setProvisioning] = useState(false);

  const rows = (gyms.data?.items ?? []).map((gym, index) => ({ gym, subscription: subscriptions[index]?.data, subscriptionError: subscriptions[index]?.isError, admins: admins[index]?.data?.items }));
  const loaded = rows.filter((row) => row.subscription);
  const allLoaded = gyms.data !== undefined && loaded.length === rows.length;
  const count = (status: SubscriptionStatus) => loaded.filter((row) => row.subscription!.status === status).length;
  const operational = loaded.filter((row) => row.subscription!.status === 'Operational');
  const billing = operational.reduce((sum, row) => sum + row.subscription!.monthlyPriceCents, 0);
  const indebted = loaded.filter((row) => row.subscription!.debtCents > 0);
  const debt = indebted.reduce((sum, row) => sum + row.subscription!.debtCents, 0);
  const filtered = rows.filter((row) => (filter === 'all' || row.subscription?.status === filter) && (!withDebt || (row.subscription?.debtCents ?? 0) > 0));

  type Row = typeof rows[number];
  const order = new Map(rows.map((row, index) => [row.gym.id, index]));
  const adminOf = (list: Row['admins']) => list?.find(isReadyAdmin) ?? list?.find((admin) => admin.isAccepted) ?? null;
  // Debt, period end and administrator are derived per gym (time-based accrual, memberships), so they sort within the loaded page.
  const localValue: Partial<Record<SortKey, (row: Row) => number | string | null>> = {
    debt: (row) => row.subscription?.debtCents ?? null,
    period: (row) => row.subscription?.status === 'Operational' && row.subscription.effectivePeriodEnd ? Date.parse(row.subscription.effectivePeriodEnd) : null,
    admin: (row) => { const admin = adminOf(row.admins); return admin ? displayEmail(admin.email).toLocaleLowerCase('es-AR') : null; },
  };
  const localSort = sort ? localValue[sort.key] : undefined;
  const visible = !sort || !localSort ? filtered : [...filtered].sort((a, b) => {
    const left = localSort(a);
    const right = localSort(b);
    if (left === null || right === null) return left === right ? 0 : left === null ? 1 : -1;
    const result = typeof left === 'string' ? left.localeCompare(right as string, 'es-AR') : left - (right as number);
    return sort.descending ? -result : result;
  });
  const sortBy = (key: SortKey) => ({
    active: sort?.key === key, descending: sort?.descending ?? false,
    onSort: () => {
      const descending = sort?.key === key ? !sort.descending : false;
      setPage(1);
      setParams((current) => { const next = new URLSearchParams(current); next.set('orden', SORT_PARAM[key]); next.set('dir', descending ? 'desc' : 'asc'); return next; }, { replace: true });
    },
  });
  const columns: DataTableColumn<Row>[] = [
    { key: 'gym', header: 'Gimnasio', className: dt.account, sort: sortBy('gym'), cell: ({ gym }) => (
      <Link to={`/gyms/${gym.id}`} className={dt.personLink}>
        <span className="sx-person"><span className={`${styles.gmark} ${(order.get(gym.id) ?? 0) % 2 ? styles.g0 : styles.g1}`} aria-hidden="true">{gymInitials(gym.nombre)}</span>
          <span><strong>{gym.nombre}</strong><small>{gym.isEnabled ? 'Acceso habilitado' : 'Sin acceso'}</small></span></span>
      </Link>
    ) },
    { key: 'status', header: 'Estado', width: '136px', sort: sortBy('status'), cell: ({ subscription, subscriptionError }) => subscription
      ? <Badge tone={STATUS[subscription.status].tone}>{STATUS[subscription.status].label}</Badge>
      : <span className={dt.muted}>{subscriptionError ? 'Sin datos' : '…'}</span> },
    { key: 'price', header: 'Precio mensual', width: '140px', className: styles.num, sort: sortBy('price'), cell: ({ subscription }) => subscription
      ? (subscription.monthlyPriceCents > 0 ? formatMoney(subscription.monthlyPriceCents) : <span className={dt.muted}>Sin precio</span>) : '—' },
    { key: 'debt', header: 'Deuda', width: '120px', className: styles.num, sort: sortBy('debt'), cell: ({ subscription }) => subscription
      ? (subscription.debtCents > 0 ? <span className={styles.danger}>{formatMoney(subscription.debtCents)}</span>
        : <span className={dt.muted}>{subscription.status === 'Pending' ? '—' : formatMoney(0)}</span>) : '—' },
    { key: 'period', header: 'Fin del período', width: '140px', sort: sortBy('period'), cell: ({ subscription }) => subscription
      ? (subscription.status === 'Suspended' ? 'Pausado' : subscription.status === 'Pending' ? 'Sin iniciar'
        : subscription.effectivePeriodEnd ? formatDate(new Date(Date.parse(subscription.effectivePeriodEnd) - 86_400_000)) : '—') : '—' },
    { key: 'admin', header: 'Administrador', width: '220px', className: dt.ellipsis, sort: sortBy('admin'), cell: ({ admins: list }) => {
      const ready = adminOf(list);
      const pendingAdmin = !ready && list && list.length > 0 ? list[0] : null;
      return ready ? <span className={styles.adminCell} title={displayEmail(ready.email)}>{displayEmail(ready.email)}</span>
        : pendingAdmin ? <span className="sx-access is-pending"><Icon name="mail" />Invitación enviada</span>
          : <span className={dt.muted}>{list ? 'Sin administrador' : '…'}</span>;
    } },
  ];

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Gimnasios</h1><p>Suscripciones de los gimnasios a Static-X. Los pagos se registran a mano y la deuda nunca suspende sola.</p></div>
        <div className="sx-actions"><Button variant="primary" icon="plus" onClick={() => setProvisioning(true)}>Alta de gimnasio</Button></div>
      </div>

      <section className={styles.metrics} aria-label="Resumen">
        <MetricCard brand icon="building" label="Gimnasios operativos" value={allLoaded ? formatCount(operational.length) : '—'} />
        <MetricCard icon="transfer" label="Facturación mensual" value={allLoaded ? formatMoney(billing) : '—'} />
        <MetricCard icon="triangle" label="Deuda acumulada" value={allLoaded ? formatMoney(debt) : '—'} />
      </section>

      <DataTable label="Gimnasios" columns={columns} rows={gyms.data ? visible : undefined} rowKey={(row) => row.gym.id} skeletonRows={5}
        rowHref={(row) => `/gyms/${row.gym.id}`}
        rowActions={({ gym }) => [{ label: 'Administrar', icon: 'settings', onSelect: () => navigate(`/gyms/${gym.id}`) }]}
        actionsLabel={({ gym }) => `Más acciones para ${gym.nombre}`}
        toolbar={gyms.data && gyms.data.totalCount > 0 ? <>
          <Segmented label="Estado" value={filter} onChange={setFilter} options={[
            { value: 'all', label: 'Todos', count: rows.length },
            { value: 'Operational', label: 'Operativos', count: count('Operational') },
            { value: 'Pending', label: 'Pendientes', count: count('Pending') },
            { value: 'Suspended', label: 'Suspendidos', count: count('Suspended') },
          ]} />
          <button type="button" className={`sx-filter-chip${withDebt ? ' is-active' : ''}`} aria-pressed={withDebt} onClick={() => setWithDebt(!withDebt)}>
            <Icon name="filter" />Con deuda{withDebt ? <Icon name="close" /> : null}
          </button>
        </> : undefined}
        error={gyms.isError && !gyms.data ? (
          <EmptyState title="No pudimos cargar los gimnasios" art="error" role="alert" action={<Button icon="refresh" onClick={() => void gyms.refetch()}>Probar de nuevo</Button>}>
            {errorMessage(gyms.error)}
          </EmptyState>
        ) : undefined}
        empty={gyms.data && gyms.data.totalCount === 0 ? (
          <EmptyState title="Todavía no hay gimnasios" action={<Button variant="primary" icon="plus" onClick={() => setProvisioning(true)}>Alta de gimnasio</Button>}>
            Dá de alta el primer gimnasio con el email de su administrador. Queda pendiente y sin cobros hasta que lo habilites.
          </EmptyState>
        ) : <EmptyState title="Sin resultados" art="search">No hay gimnasios con ese filtro.</EmptyState>}
        pagination={gyms.data && gyms.data.totalCount > 0 ? { page, pageSize: GYM_PAGE_SIZE, totalCount: gyms.data.totalCount,
          noun: gyms.data.totalCount === 1 ? 'gimnasio' : 'gimnasios', onPageChange: setPage } : null} />

      {provisioning ? (
        <ProvisionGymModal onClose={() => setProvisioning(false)} onDone={(gymId, email, assigned) => {
          setProvisioning(false);
          toast(assigned
            ? { tone: 'success', title: 'Gimnasio dado de alta', description: `Gimnasio creado y asignado a ${displayEmail(email)}. No hace falta invitación.` }
            : { tone: 'success', title: 'Gimnasio dado de alta', description: `Le enviamos la invitación a ${displayEmail(email)}. El gimnasio queda pendiente y sin cobros.` });
          navigate(`/gyms/${gymId}`);
        }} />
      ) : null}
    </>
  );
}

/** Creates a disabled, nonbillable gym and its pending first GymAdmin. One request key per attempt keeps retries idempotent. */
function ProvisionGymModal({ onClose, onDone }: { onClose: () => void; onDone: (gymId: number, email: string, assigned: boolean) => void }) {
  const { provision } = useGymAdminMutations();
  const [key, setKey] = useState(newRequestKey);
  const [gymName, setGymName] = useState('');
  const [email, setEmail] = useState('');
  const [errors, setErrors] = useState<{ gymName?: string; email?: string }>({});
  const [formError, setFormError] = useState<string | null>(null);
  const busy = provision.isPending;

  const submit = async () => {
    const name = gymName.trim();
    const mail = email.trim();
    const next = {
      gymName: !name ? 'Escribí el nombre del gimnasio. Por ejemplo: Fénix Training Club.' : name.length > 200 ? 'El nombre puede tener hasta 200 caracteres.' : undefined,
      email: !EMAIL.test(mail) || mail.length > 256 ? 'Ingresá un email válido. Por ejemplo: agustina@fenixtraining.com.ar' : undefined,
    };
    setErrors(next);
    if (next.gymName || next.email) return;
    setFormError(null);
    try {
      const { gymId, administratorAssigned } = await provision.mutateAsync({ key, gymName: name, email: mail });
      onDone(gymId, mail, administratorAssigned);
    } catch (error) {
      if (isAbort(error)) return;
      if (error instanceof ApiError && error.code === 'email-registered') {
        setErrors((c) => ({ ...c, email: EMAIL_REGISTERED }));
      } else if (error instanceof ApiError && error.status === 409) {
        setKey(newRequestKey());
        setFormError('Un intento anterior con otros datos puede haber llegado. Revisá la lista de gimnasios antes de volver a dar de alta.');
      } else if (error instanceof ApiError && error.status === 400) setFormError('Revisá el nombre y el email: el email tiene que ser una dirección válida, sin nombre ni espacios.');
      else if (error instanceof ApiError && error.status === 503) setFormError('El alta de gimnasios no está disponible en este momento. Probá de nuevo en unos minutos.');
      else setFormError(`${errorMessage(error)} Si lo volvés a intentar con los mismos datos no se crea un gimnasio duplicado.`);
    }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title="Alta de gimnasio"
      description="El gimnasio queda pendiente, sin acceso y sin cobros. Si el administrador es nuevo, recibe un email para activar la cuenta."
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="plus" loading={busy} onClick={() => void submit()}>{busy ? 'Dando de alta…' : 'Dar de alta'}</Button>
      </>}>
      <form className={styles.stack} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <Field label="Nombre del gimnasio" value={gymName} maxLength={200} error={errors.gymName}
          onChange={(event) => { setGymName(event.target.value); setErrors((c) => ({ ...c, gymName: undefined })); }} />
        <Field label="Email del administrador" type="email" autoComplete="off" value={email} maxLength={256} error={errors.email}
          hint="Con este email va a ingresar a Static-X. Si el cliente ya administra otro gimnasio, usá el mismo correo: se le asigna directamente."
          onChange={(event) => { setEmail(event.target.value); setErrors((c) => ({ ...c, email: undefined })); }} />
        {formError ? <p className={styles.err} role="alert">{formError}</p> : null}
      </form>
    </Modal>
  );
}
