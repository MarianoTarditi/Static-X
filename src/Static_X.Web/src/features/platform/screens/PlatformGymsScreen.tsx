import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Badge, Button, EmptyState, Field, Icon, MetricCard, Modal, Segmented, SkeletonRows, useToast } from '@/components/ui';
import { displayEmail } from '@/features/students/api';
import { formatCount, formatDate, formatMoney } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import { usePageTitle } from '@/lib/usePageTitle';
import { GYM_PAGE_SIZE, useGymAdminMutations, useGymAdministratorLists, useGymSubscriptions, useGyms, type SubscriptionStatus } from '../api';
import { STATUS, gymInitials, isReadyAdmin } from '../labels';
import styles from './Platform.module.css';

type Filter = 'all' | SubscriptionStatus;
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Platform gym list (/gyms): subscription state per gym and provisioning of a new gym with its first administrator. */
export function PlatformGymsScreen() {
  usePageTitle('Gimnasios');
  const navigate = useNavigate();
  const toast = useToast();
  const [page, setPage] = useState(1);
  const gyms = useGyms(page);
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
  const visible = rows.filter((row) => (filter === 'all' || row.subscription?.status === filter) && (!withDebt || (row.subscription?.debtCents ?? 0) > 0));

  let body;
  if (gyms.isError && !gyms.data) {
    body = (
      <div className={styles.tableError}>
        <EmptyState title="No pudimos cargar los gimnasios" art="error" role="alert" action={<Button icon="refresh" onClick={() => void gyms.refetch()}>Probar de nuevo</Button>}>
          {errorMessage(gyms.error)}
        </EmptyState>
      </div>
    );
  } else if (gyms.data && gyms.data.totalCount === 0) {
    body = (
      <EmptyState title="Todavía no hay gimnasios" action={<Button variant="primary" icon="plus" onClick={() => setProvisioning(true)}>Alta de gimnasio</Button>}>
        Dá de alta el primer gimnasio con el email de su administrador. Queda pendiente y sin cobros hasta que lo habilites.
      </EmptyState>
    );
  } else {
    body = (
      <>
        <div className="sx-table-scroll">
          <table className={`sx-table ${styles.table}`}>
            <thead><tr>
              <th scope="col">Gimnasio</th><th scope="col">Estado</th><th scope="col" className={styles.num}>Precio mensual</th><th scope="col" className={styles.num}>Deuda</th>
              <th scope="col">Fin del período</th><th scope="col">Administrador</th><th scope="col"><span className="visually-hidden">Acciones</span></th>
            </tr></thead>
            <tbody aria-busy={!gyms.data || undefined}>
              {gyms.data ? visible.map(({ gym, subscription, subscriptionError, admins: list }, index) => {
                const ready = list?.find(isReadyAdmin) ?? list?.find((admin) => admin.isAccepted) ?? null;
                const pendingAdmin = !ready && list && list.length > 0 ? list[0] : null;
                return (
                  <tr key={gym.id}>
                    <td>
                      <Link to={`/gyms/${gym.id}`} className={styles.personLink}>
                        <span className="sx-person"><span className={`${styles.gmark} ${index % 2 ? styles.g0 : styles.g1}`} aria-hidden="true">{gymInitials(gym.nombre)}</span>
                          <span><strong>{gym.nombre}</strong><small>{gym.isEnabled ? 'Acceso habilitado' : 'Sin acceso'}</small></span></span>
                      </Link>
                    </td>
                    <td>{subscription ? <Badge tone={STATUS[subscription.status].tone}>{STATUS[subscription.status].label}</Badge> : subscriptionError ? <span className={styles.muted}>Sin datos</span> : <span className={styles.muted}>…</span>}</td>
                    <td className={styles.num}>{subscription ? (subscription.monthlyPriceCents > 0 ? formatMoney(subscription.monthlyPriceCents) : <span className={styles.muted}>Sin precio</span>) : '—'}</td>
                    <td className={styles.num}>{subscription ? (subscription.debtCents > 0 ? <span className={styles.danger}>{formatMoney(subscription.debtCents)}</span> : <span className={styles.muted}>{subscription.status === 'Pending' ? '—' : formatMoney(0)}</span>) : '—'}</td>
                    <td>{subscription ? (subscription.status === 'Suspended' ? 'Pausado' : subscription.status === 'Pending' ? 'Sin iniciar' : subscription.effectivePeriodEnd ? formatDate(new Date(Date.parse(subscription.effectivePeriodEnd) - 86_400_000)) : '—') : '—'}</td>
                    <td>{ready ? <span className={styles.adminCell} title={displayEmail(ready.email)}>{displayEmail(ready.email)}</span>
                      : pendingAdmin ? <span className="sx-access is-pending"><Icon name="mail" />Invitación enviada</span>
                        : list ? <span className={styles.muted}>Sin administrador</span> : <span className={styles.muted}>…</span>}</td>
                    <td className={styles.act}><Button size="sm" onClick={() => navigate(`/gyms/${gym.id}`)} aria-label={`Administrar ${gym.nombre}`}>Administrar</Button></td>
                  </tr>
                );
              }) : <SkeletonRows rows={5} columns={7} />}
            </tbody>
          </table>
        </div>
        {gyms.data && visible.length === 0 ? <p className={styles.empty}>No hay gimnasios con ese filtro.</p> : null}
        {gyms.data ? (
          <div className={`sx-pagination ${styles.footer}`}>
            <p>{formatCount(gyms.data.totalCount)} {gyms.data.totalCount === 1 ? 'gimnasio' : 'gimnasios'}</p>
            {gyms.data.totalCount > GYM_PAGE_SIZE ? (
              <nav className="sx-pages" aria-label="Paginación">
                <button type="button" className="sx-page is-edge" disabled={page <= 1} aria-label="Página anterior" onClick={() => setPage(page - 1)}><Icon name="chevronLeft" /></button>
                <button type="button" className="sx-page is-edge" disabled={page * GYM_PAGE_SIZE >= gyms.data.totalCount} aria-label="Página siguiente" onClick={() => setPage(page + 1)}><Icon name="chevronRight" /></button>
              </nav>
            ) : null}
          </div>
        ) : null}
      </>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Gimnasios</h1><p>Suscripciones de los gimnasios a Static-X. Los pagos se registran a mano y la deuda nunca suspende sola.</p></div>
        <div className="sx-actions"><Link className="sx-btn sx-btn--secondary" to="/gyms/trial-requests">Solicitudes de prueba</Link>
          <Button variant="primary" icon="plus" onClick={() => setProvisioning(true)}>Alta de gimnasio</Button></div>
      </div>

      <section className={styles.metrics} aria-label="Resumen">
        <MetricCard brand icon="building" label="Gimnasios operativos" value={allLoaded ? formatCount(operational.length) : '—'}
          context={gyms.data ? <small>de {formatCount(gyms.data.totalCount)} dados de alta</small> : undefined} />
        <MetricCard icon="transfer" label="Facturación mensual" value={allLoaded ? formatMoney(billing) : '—'} context={<small>suma de precios de los operativos</small>} />
        <MetricCard icon="triangle" label="Deuda acumulada" value={allLoaded ? formatMoney(debt) : '—'}
          context={allLoaded ? <small>{indebted.length === 0 ? 'ningún gimnasio debe' : `en ${formatCount(indebted.length)} ${indebted.length === 1 ? 'gimnasio' : 'gimnasios'}`}</small> : undefined} />
      </section>

      <div className="sx-table-wrap">
        {gyms.data && gyms.data.totalCount > 0 ? (
          <div className="sx-filterbar">
            <Segmented label="Estado" value={filter} onChange={setFilter} options={[
              { value: 'all', label: 'Todos', count: rows.length },
              { value: 'Operational', label: 'Operativos', count: count('Operational') },
              { value: 'Pending', label: 'Pendientes', count: count('Pending') },
              { value: 'Suspended', label: 'Suspendidos', count: count('Suspended') },
            ]} />
            <button type="button" className={`sx-filter-chip${withDebt ? ' is-active' : ''}`} aria-pressed={withDebt} onClick={() => setWithDebt(!withDebt)}>
              <Icon name="filter" />Con deuda{withDebt ? <Icon name="close" /> : null}
            </button>
            <span className={`sx-meta ${styles.filterMeta}`}>Ordenado como los devuelve el servidor</span>
          </div>
        ) : null}
        {body}
      </div>

      {provisioning ? (
        <ProvisionGymModal onClose={() => setProvisioning(false)} onDone={(gymId, email) => {
          setProvisioning(false);
          toast({ tone: 'success', title: 'Gimnasio dado de alta', description: `Le enviamos la invitación a ${displayEmail(email)}. El gimnasio queda pendiente y sin cobros.` });
          navigate(`/gyms/${gymId}`);
        }} />
      ) : null}
    </>
  );
}

/** Creates a disabled, nonbillable gym and its pending first GymAdmin. One request key per attempt keeps retries idempotent. */
function ProvisionGymModal({ onClose, onDone }: { onClose: () => void; onDone: (gymId: number, email: string) => void }) {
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
      const gymId = await provision.mutateAsync({ key, gymName: name, email: mail });
      onDone(gymId, mail);
    } catch (error) {
      if (isAbort(error)) return;
      if (error instanceof ApiError && error.status === 409) {
        setKey(newRequestKey());
        setFormError('Un intento anterior con otros datos puede haber llegado. Revisá la lista de gimnasios antes de volver a dar de alta.');
      } else if (error instanceof ApiError && error.status === 400) setFormError('Revisá el nombre y el email: el email tiene que ser una dirección válida, sin nombre ni espacios.');
      else if (error instanceof ApiError && error.status === 503) setFormError('El alta de gimnasios no está disponible en este momento. Probá de nuevo en unos minutos.');
      else setFormError(`${errorMessage(error)} Si lo volvés a intentar con los mismos datos no se crea un gimnasio duplicado.`);
    }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title="Alta de gimnasio"
      description="El gimnasio queda pendiente, sin acceso y sin cobros. Su administrador recibe un email para activar la cuenta."
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="plus" loading={busy} onClick={() => void submit()}>{busy ? 'Dando de alta…' : 'Dar de alta'}</Button>
      </>}>
      <form className={styles.stack} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <Field label="Nombre del gimnasio" value={gymName} maxLength={200} error={errors.gymName}
          onChange={(event) => { setGymName(event.target.value); setErrors((c) => ({ ...c, gymName: undefined })); }} />
        <Field label="Email del administrador" type="email" autoComplete="off" value={email} maxLength={256} error={errors.email}
          hint="Con este email va a ingresar a Static-X." onChange={(event) => { setEmail(event.target.value); setErrors((c) => ({ ...c, email: undefined })); }} />
        {formError ? <p className={styles.err} role="alert">{formError}</p> : null}
      </form>
    </Modal>
  );
}
