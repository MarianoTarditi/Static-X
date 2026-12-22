import { useState } from 'react';
import { Badge, Button, ConfirmDialog, DataTable, EmptyState, PageHeader, Person, SearchField, useToast, type DataTableColumn } from '@/components/ui';
import { Icon } from '@/components/ui/Icon';
import type { MenuAction } from '@/components/ui/Menu';
import dt from '@/components/ui/DataTable.module.css';
import { roleLabel } from '@/app/roles';
import { errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { usePlatformUserMutations, usePlatformUsers, type PlatformUser } from '../api';
import styles from '../components/AccessControl.module.css';

const PAGE_SIZE = 20;
type Pending = { user: PlatformUser; kind: 'block' | 'grant' | 'revoke' };
const userName = (user: PlatformUser) => `${user.firstName} ${user.lastName}`.trim() || user.email;

/** Usuarios de la plataforma (SuperAdmin): every account, its gyms and roles, platform blocking and platform administrators. */
export function PlatformUsersScreen() {
  usePageTitle('Usuarios de la plataforma');
  const toast = useToast();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const users = usePlatformUsers(search.trim(), page, PAGE_SIZE);
  const mutations = usePlatformUserMutations();
  const [pending, setPending] = useState<Pending | null>(null);
  const [error, setError] = useState<string | null>(null);

  const run = async (action: Pending | { user: PlatformUser; kind: 'unblock' }) => {
    setError(null);
    try {
      if (action.kind === 'block' || action.kind === 'unblock') await mutations.setEnabled.mutateAsync({ accountId: action.user.accountId, enabled: action.kind === 'unblock' });
      else await mutations.setAdministrator.mutateAsync({ accountId: action.user.accountId, grant: action.kind === 'grant' });
      setPending(null);
      toast({ tone: 'success', title: { block: 'Cuenta bloqueada', unblock: 'Cuenta desbloqueada', grant: 'Administrador designado', revoke: 'Permiso de administrador quitado' }[action.kind] });
    } catch (failure) {
      if (isAbort(failure)) return;
      if (action.kind === 'unblock') toast({ tone: 'danger', title: 'No pudimos desbloquear la cuenta', description: errorMessage(failure) });
      else setError(errorMessage(failure));
    }
  };

  const columns: DataTableColumn<PlatformUser>[] = [
    { key: 'person', header: 'Cuenta', className: dt.account,
      cell: (user) => <Person name={userName(user)} detail={user.firstName || user.lastName ? user.email : undefined} /> },
    { key: 'memberships', header: 'Gimnasios y roles', cell: (user) => user.isPlatformAdministrator
      ? <Badge tone="info">Administrador de la plataforma{user.isSelf ? ' (vos)' : ''}</Badge>
      : user.memberships.length === 0 ? <span className={dt.muted}>Sin gimnasios</span>
      : <span className={styles.chips}>{user.memberships.map((m) =>
          <span key={m.gymId} className={m.isBlocked ? `sx-chip ${styles.blocked}` : 'sx-chip'} title={m.isBlocked ? 'Bloqueado en este gimnasio' : undefined}>
            {m.isBlocked ? <Icon name="lock" /> : null}{m.gymName} · {roleLabel(m.role)}</span>)}</span> },
    { key: 'state', header: 'Estado', width: '170px', cell: (user) => !user.isEnabled
      ? <span className="sx-access"><Icon name="lock" />Bloqueada</span>
      : !user.emailConfirmed ? <span className="sx-access is-pending"><Icon name="mail" />Sin activar</span>
      : <span className="sx-access is-on"><Icon name="success" />Activa</span> },
  ];
  const rowActions = (user: PlatformUser): MenuAction[] => user.isSelf ? [] : [
    ...(user.isEnabled ? [{ label: 'Bloquear cuenta', icon: 'ban' as const, danger: true, onSelect: () => setPending({ user, kind: 'block' }) }]
      : [{ label: 'Desbloquear cuenta', icon: 'rotate' as const, onSelect: () => void run({ user, kind: 'unblock' }) }]),
    ...(user.isPlatformAdministrator ? [{ label: 'Quitar administrador de la plataforma', icon: 'key' as const, danger: true, onSelect: () => setPending({ user, kind: 'revoke' }) }]
      : [{ label: 'Designar administrador de la plataforma', icon: 'key' as const, disabled: !user.isEnabled || !user.emailConfirmed || user.memberships.length > 0,
          onSelect: () => setPending({ user, kind: 'grant' }) }]),
  ];

  const confirm = pending ? {
    block: { title: `¿Bloquear la cuenta de ${userName(pending.user)}?`, label: 'Bloquear cuenta',
      effects: ['Se cierran todas sus sesiones y no puede ingresar a ningún gimnasio ni a la plataforma.', 'Sus datos se conservan. Podés desbloquearla cuando quieras.'] },
    grant: { title: `¿Designar a ${userName(pending.user)} como administrador de la plataforma?`, label: 'Designar',
      effects: ['Va a poder administrar gimnasios, suscripciones y usuarios de toda la plataforma.', 'Se cierran sus sesiones abiertas para que vuelva a ingresar con el nuevo permiso.'] },
    revoke: { title: `¿Quitarle el permiso de administrador a ${userName(pending.user)}?`, label: 'Quitar permiso',
      effects: ['Deja de poder administrar la plataforma y se cierran sus sesiones.', 'La plataforma siempre conserva al menos un administrador activo.'] },
  }[pending.kind] : null;

  return <>
    <PageHeader title="Usuarios de la plataforma"
      description="Todas las cuentas de Static-X con sus gimnasios y roles. Desde acá se bloquea una cuenta en toda la plataforma o se designa otro administrador." />
    <DataTable label="Usuarios de la plataforma" columns={columns} rows={users.data?.items} rowKey={(user) => user.accountId} rowActions={rowActions}
      actionsLabel={(user) => `Más acciones para ${userName(user)}`}
      toolbar={<>
        <SearchField className="grow" label="Buscar cuentas" placeholder="Mail, nombre o apellido" value={search} maxLength={100}
          onChange={(event) => { setSearch(event.target.value); setPage(1); }} />
        {users.data ? <p className={`${styles.hint} ${styles.toolbarEnd}`}>{users.data.totalCount} {users.data.totalCount === 1 ? 'cuenta' : 'cuentas'} en total</p> : null}
      </>}
      error={users.isError ? <EmptyState title="No pudimos cargar las cuentas" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void users.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState> : undefined}
      empty={<EmptyState title="Sin resultados" art="search">No encontramos cuentas con esa búsqueda.</EmptyState>}
      pagination={users.data ? { page, pageSize: PAGE_SIZE, totalCount: users.data.totalCount,
        noun: users.data.totalCount === 1 ? 'cuenta' : 'cuentas', onPageChange: setPage } : null} />
    <ConfirmDialog open={pending !== null} onCancel={() => { setPending(null); setError(null); }} onConfirm={() => { if (pending) void run(pending); }}
      busy={mutations.setEnabled.isPending || mutations.setAdministrator.isPending} tone="danger" error={error}
      title={confirm?.title ?? ''} confirmLabel={confirm?.label ?? ''} busyLabel="Guardando…" effects={confirm?.effects ?? []} />
  </>;
}
