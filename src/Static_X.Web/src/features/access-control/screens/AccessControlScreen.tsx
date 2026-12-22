import { useState, type ReactNode } from 'react';
import { Badge, Button, ConfirmDialog, DataTable, EmptyState, FilterMenu, PageHeader, Person, SearchField, Tabs, useToast, type DataTableColumn } from '@/components/ui';
import { Icon } from '@/components/ui/Icon';
import type { MenuAction } from '@/components/ui/Menu';
import dt from '@/components/ui/DataTable.module.css';
import { roleLabel } from '@/app/roles';
import { errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { isAdministrator, useAccessControlMutations, useGymStaff, usePermissionCatalog, usePermissionGroups,
  type PermissionGroup, type StaffMember } from '../api';
import { BlockMemberDialog, GroupModal, MemberPermissionsModal, personName } from '../components/AccessControlModals';
import { permissionSummary } from '../components/PermissionMatrix';
import styles from '../components/AccessControl.module.css';

type Tab = 'users' | 'groups';

/** Usuarios y permisos (GymAdmin): staff of the gym with their groups, and the gym's permission groups. */
export function AccessControlScreen() {
  usePageTitle('Usuarios y permisos');
  const [tab, setTab] = useState<Tab>('users');
  const staff = useGymStaff();
  const groups = usePermissionGroups();
  // The tabs sit in the table card heading, as in Auditoría and Cobros.
  const heading = <Tabs label="Secciones de usuarios y permisos" active={tab} onChange={(id) => setTab(id as Tab)}
    items={[{ id: 'users', label: 'Usuarios', count: staff.data?.length }, { id: 'groups', label: 'Grupos', count: groups.data?.length }]} />;
  return <>
    <PageHeader title="Usuarios y permisos"
      description="Definí qué puede hacer cada entrenador del gimnasio. Los administradores siempre tienen todos los permisos." />
    <div role="tabpanel" aria-label={tab === 'users' ? 'Usuarios' : 'Grupos'} className={styles.panel}>
      {tab === 'users' ? <UsersTab heading={heading} /> : <GroupsTab heading={heading} />}
    </div>
  </>;
}

type StateFilter = 'all' | 'active' | 'pending' | 'blocked';
const STATE_OPTIONS: Array<{ value: StateFilter; label: string }> = [
  { value: 'all', label: 'Todos' }, { value: 'active', label: 'Activos' }, { value: 'pending', label: 'Invitación pendiente' }, { value: 'blocked', label: 'Bloqueados' },
];
const stateOf = (member: StaffMember): StateFilter => member.isBlocked ? 'blocked' : !member.isAccepted ? 'pending' : 'active';
const normalize = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();

function stateLabel(member: StaffMember) {
  if (member.isBlocked) return <span className="sx-access"><Icon name="lock" />Bloqueado</span>;
  if (!member.isAccepted) return <span className="sx-access is-pending"><Icon name="mail" />Invitación pendiente</span>;
  return <span className="sx-access is-on"><Icon name="success" />Activo</span>;
}

function UsersTab({ heading }: { heading: ReactNode }) {
  const toast = useToast();
  const staff = useGymStaff();
  const groups = usePermissionGroups();
  const catalog = usePermissionCatalog();
  const mutations = useAccessControlMutations();
  const [editing, setEditing] = useState<StaffMember | null>(null);
  const [blocking, setBlocking] = useState<StaffMember | null>(null);
  const [blockError, setBlockError] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [state, setState] = useState<StateFilter>('all');
  const groupName = new Map((groups.data ?? []).map((group) => [group.id, group.name]));
  const defaultName = groups.data?.find((group) => group.isDefault)?.name ?? 'Entrenadores';

  const setBlocked = async (member: StaffMember, blocked: boolean) => {
    setBlockError(null);
    try {
      await mutations.block.mutateAsync({ accountId: member.accountId, blocked });
      setBlocking(null);
      toast({ tone: 'success', title: blocked ? 'Usuario bloqueado' : 'Usuario desbloqueado' });
    } catch (error) {
      if (isAbort(error)) return;
      if (blocked) setBlockError(errorMessage(error));
      else toast({ tone: 'danger', title: 'No pudimos desbloquear al usuario', description: errorMessage(error) });
    }
  };

  const filtering = search.trim() !== '' || state !== 'all';
  const term = normalize(search.trim());
  const rows = staff.data?.filter((member) => (state === 'all' || stateOf(member) === state)
    && (term === '' || normalize(`${member.firstName} ${member.lastName} ${member.email}`).includes(term)));

  const columns: DataTableColumn<StaffMember>[] = [
    { key: 'person', header: 'Usuario', className: dt.account,
      cell: (member) => <Person name={personName(member)} detail={member.firstName || member.lastName ? member.email : undefined} /> },
    { key: 'role', header: 'Rol', width: '170px', cell: (member) => <>{roleLabel(member.role)}{member.isSelf ? <span className={dt.muted}> (vos)</span> : null}</> },
    { key: 'groups', header: 'Grupos y permisos', cell: (member) => isAdministrator(member)
      ? <span className={styles.chips}><span className="sx-chip">Acceso total</span></span>
      : <span className={styles.chips}>
          {(member.usesDefaultGroup ? [defaultName] : member.groupIds.map((id) => groupName.get(id) ?? '…')).map((name) =>
            <span key={name} className="sx-chip">{name}</span>)}
          {member.directPermissions.length > 0
            ? <span className={`sx-chip ${styles.outline}`} title={permissionSummary(member.directPermissions).map((item) => item.text).join(' · ')}>
                +{member.directPermissions.length} {member.directPermissions.length === 1 ? 'permiso directo' : 'permisos directos'}</span>
            : null}
        </span> },
    { key: 'state', header: 'Estado', width: '190px', cell: stateLabel },
  ];
  const rowActions = (member: StaffMember): MenuAction[] => [
    ...(!isAdministrator(member) ? [{ label: 'Editar permisos', icon: 'key' as const, onSelect: () => setEditing(member) }] : []),
    ...(!member.isSelf && !member.isBlocked && member.isAccepted
      ? [{ label: 'Bloquear', icon: 'ban' as const, danger: true, onSelect: () => setBlocking(member) }] : []),
    ...(!member.isSelf && member.isBlocked ? [{ label: 'Desbloquear', icon: 'rotate' as const, onSelect: () => void setBlocked(member, false) }] : []),
  ];

  return <>
    <DataTable label="Usuarios del gimnasio" columns={columns} rows={rows} rowKey={(member) => member.accountId} rowActions={rowActions}
      actionsLabel={(member) => `Más acciones para ${personName(member)}`} heading={heading} skeletonRows={5}
      toolbar={<>
        <SearchField className="grow" label="Buscar usuarios" placeholder="Nombre o mail" value={search} maxLength={100}
          onChange={(event) => setSearch(event.target.value)} />
        <FilterMenu label="Estado" value={state} onChange={setState} options={STATE_OPTIONS} />
        <p className={`${styles.hint} ${styles.toolbarEnd}`}>Los cambios rigen desde la próxima acción del usuario.</p>
      </>}
      error={staff.isError ? <EmptyState title="No pudimos cargar los usuarios" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void staff.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState> : undefined}
      empty={filtering ? <EmptyState title="Sin resultados" art="search">No hay usuarios con esa búsqueda o ese estado.</EmptyState>
        : <EmptyState title="Todavía no hay usuarios">Invitá entrenadores desde la sección Entrenadores.</EmptyState>} />
    {editing && groups.data && catalog.data ? <MemberPermissionsModal member={editing} groups={groups.data} catalog={catalog.data}
      busy={mutations.assign.isPending} onClose={() => setEditing(null)}
      onSave={async (groupIds, permissions) => {
        await mutations.assign.mutateAsync({ accountId: editing.accountId, groupIds, permissions });
        setEditing(null);
        toast({ tone: 'success', title: 'Permisos guardados', description: 'El cambio rige desde su próxima acción en el sistema.' });
      }} /> : null}
    <BlockMemberDialog member={blocking} busy={mutations.block.isPending} error={blockError}
      onCancel={() => { setBlocking(null); setBlockError(null); }} onConfirm={() => { if (blocking) void setBlocked(blocking, true); }} />
  </>;
}

function GroupsTab({ heading }: { heading: ReactNode }) {
  const toast = useToast();
  const groups = usePermissionGroups();
  const catalog = usePermissionCatalog();
  const mutations = useAccessControlMutations();
  const [editing, setEditing] = useState<PermissionGroup | 'new' | null>(null);
  const [deleting, setDeleting] = useState<PermissionGroup | null>(null);

  const remove = async (group: PermissionGroup) => {
    try { await mutations.deleteGroup.mutateAsync(group.id); setDeleting(null); toast({ tone: 'info', title: 'Grupo eliminado' }); }
    catch (error) { if (!isAbort(error)) { setDeleting(null); toast({ tone: 'danger', title: 'No pudimos eliminar el grupo', description: errorMessage(error) }); } }
  };

  const columns: DataTableColumn<PermissionGroup>[] = [
    { key: 'name', header: 'Grupo', width: '260px', cell: (group) => <span className={styles.name}>{group.name}
      {group.isDefault ? <Badge tone="info">Predeterminado</Badge> : null}</span> },
    { key: 'permissions', header: 'Permisos', cell: (group) => group.permissions.length === 0
      ? <span className={dt.muted}>Sin permisos</span>
      : <span className={styles.chips}>{permissionSummary(group.permissions).map((item) =>
          <span key={item.module} className="sx-chip">{item.text}</span>)}</span> },
    { key: 'members', header: 'Usuarios', numeric: true, width: '100px', cell: (group) => group.memberCount },
  ];
  const rowActions = (group: PermissionGroup): MenuAction[] => [
    { label: 'Editar', icon: 'edit' as const, onSelect: () => setEditing(group) },
    ...(!group.isDefault ? [{ label: 'Eliminar', icon: 'trash' as const, danger: true, disabled: group.memberCount > 0, onSelect: () => setDeleting(group) }] : []),
  ];

  return <>
    <DataTable label="Grupos de permisos" columns={columns} rows={groups.data} rowKey={(group) => group.id} rowActions={rowActions}
      actionsLabel={(group) => `Más acciones para ${group.name}`} heading={heading} skeletonRows={3}
      toolbar={<>
        <p className={styles.hint}>El grupo predeterminado lo usan los entrenadores sin grupos ni permisos directos.<br />
          Un grupo con usuarios no se puede eliminar: primero quitáselo a cada usuario.</p>
        <span className={styles.toolbarEnd}><Button variant="primary" icon="plus" onClick={() => setEditing('new')} disabled={!catalog.data}>Nuevo grupo</Button></span>
      </>}
      error={groups.isError ? <EmptyState title="No pudimos cargar los grupos" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void groups.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState> : undefined}
      empty={<EmptyState title="Todavía no hay grupos">Creá un grupo para asignar permisos a tus entrenadores.</EmptyState>} />
    {editing && catalog.data ? <GroupModal group={editing === 'new' ? null : editing} catalog={catalog.data} busy={mutations.saveGroup.isPending}
      onClose={() => setEditing(null)}
      onSave={async (name, permissions) => {
        await mutations.saveGroup.mutateAsync({ id: editing === 'new' ? undefined : editing.id, name, permissions });
        setEditing(null);
        toast({ tone: 'success', title: 'Grupo guardado' });
      }} /> : null}
    {deleting ? <ConfirmGroupDelete group={deleting} busy={mutations.deleteGroup.isPending} onCancel={() => setDeleting(null)} onConfirm={() => void remove(deleting)} /> : null}
  </>;
}

function ConfirmGroupDelete({ group, busy, onCancel, onConfirm }: { group: PermissionGroup; busy: boolean; onCancel: () => void; onConfirm: () => void }) {
  return <ConfirmDialog open onCancel={onCancel} onConfirm={onConfirm} busy={busy} tone="danger" title={`¿Eliminar el grupo ${group.name}?`}
    confirmLabel="Eliminar grupo" busyLabel="Eliminando…" effects={['El grupo no tiene usuarios, así que nadie pierde permisos.']} />;
}
