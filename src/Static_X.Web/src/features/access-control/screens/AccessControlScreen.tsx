import { useState, type ReactNode } from 'react';
import { Badge, Button, ConfirmDialog, DataTable, EmptyState, PageHeader, Person, SearchField, Tabs, useToast, type DataTableColumn } from '@/components/ui';
import type { MenuAction } from '@/components/ui/Menu';
import dt from '@/components/ui/DataTable.module.css';
import { roleLabel } from '@/app/roles';
import { errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { isAdministrator, useAccessControlMutations, useGymStaff, usePermissionCatalog, usePermissionGroups,
  type PermissionGroup, type StaffMember } from '../api';
import { GroupModal, MemberPermissionsModal, personName } from '../components/AccessControlModals';
import { permissionSummary } from '../components/PermissionMatrix';
import styles from '../components/AccessControl.module.css';

type Tab = 'users' | 'groups';
const PAGE_SIZE = 10;

/** Pages a fully loaded list; the page is clamped when the list shrinks, for example after deleting a group. */
function usePagedRows<T>(rows: T[] | undefined, noun: (count: number) => string) {
  const [requested, setPage] = useState(1);
  const totalCount = rows?.length ?? 0;
  const page = Math.min(requested, Math.max(1, Math.ceil(totalCount / PAGE_SIZE)));
  return {
    visible: rows?.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE), setPage,
    pagination: rows ? { page, pageSize: PAGE_SIZE, totalCount, noun: noun(totalCount), onPageChange: setPage } : null,
  };
}

/** Usuarios y permisos (GymAdmin): active staff of the gym with their groups, and the gym's permission groups. */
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

const normalize = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();

function UsersTab({ heading }: { heading: ReactNode }) {
  const toast = useToast();
  const staff = useGymStaff();
  const groups = usePermissionGroups();
  const catalog = usePermissionCatalog();
  const mutations = useAccessControlMutations();
  const [editing, setEditing] = useState<StaffMember | null>(null);
  const [search, setSearch] = useState('');
  const groupName = new Map((groups.data ?? []).map((group) => [group.id, group.name]));
  const defaultName = groups.data?.find((group) => group.isDefault)?.name ?? 'Entrenadores';

  const filtering = search.trim() !== '';
  const term = normalize(search.trim());
  const rows = staff.data?.filter((member) => term === '' || normalize(`${member.firstName} ${member.lastName} ${member.email}`).includes(term));
  const paged = usePagedRows(rows, (count) => (count === 1 ? 'usuario' : 'usuarios'));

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
  ];
  const rowActions = (member: StaffMember): MenuAction[] => [
    ...(!isAdministrator(member) ? [{ label: 'Editar permisos', icon: 'key' as const, onSelect: () => setEditing(member) }] : []),
  ];

  return <>
    <DataTable label="Usuarios del gimnasio" columns={columns} rows={paged.visible} pagination={paged.pagination} rowKey={(member) => member.accountId} rowActions={rowActions}
      actionsLabel={(member) => `Más acciones para ${personName(member)}`} heading={heading} skeletonRows={5}
      toolbar={<>
        <SearchField className="grow" label="Buscar usuarios" placeholder="Nombre o mail" value={search} maxLength={100}
          onChange={(event) => { setSearch(event.target.value); paged.setPage(1); }} />
        <p className={`${styles.hint} ${styles.toolbarEnd}`}>Los cambios rigen desde la próxima acción del usuario.</p>
      </>}
      error={staff.isError ? <EmptyState title="No pudimos cargar los usuarios" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void staff.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState> : undefined}
      empty={filtering ? <EmptyState title="Sin resultados" art="search">No hay usuarios activos con esa búsqueda.</EmptyState>
        : <EmptyState title="No hay usuarios activos">Los entrenadores aparecen acá cuando aceptan su invitación.</EmptyState>} />
    {editing && groups.data && catalog.data ? <MemberPermissionsModal member={editing} groups={groups.data} catalog={catalog.data}
      busy={mutations.assign.isPending} onClose={() => setEditing(null)}
      onSave={async (groupIds, permissions) => {
        await mutations.assign.mutateAsync({ accountId: editing.accountId, groupIds, permissions });
        setEditing(null);
        toast({ tone: 'success', title: 'Permisos guardados', description: 'El cambio rige desde su próxima acción en el sistema.' });
      }} /> : null}
  </>;
}

function GroupsTab({ heading }: { heading: ReactNode }) {
  const toast = useToast();
  const groups = usePermissionGroups();
  const catalog = usePermissionCatalog();
  const mutations = useAccessControlMutations();
  const [editing, setEditing] = useState<PermissionGroup | 'new' | null>(null);
  const [deleting, setDeleting] = useState<PermissionGroup | null>(null);
  const paged = usePagedRows(groups.data, (count) => (count === 1 ? 'grupo' : 'grupos'));

  /** A group in use cannot be deleted; the attempt explains what to do instead of asking to confirm it. */
  const requestDelete = (group: PermissionGroup) => {
    if (group.memberCount === 0) { setDeleting(group); return; }
    toast({ tone: 'warning', title: `No se puede eliminar ${group.name}`,
      description: 'Todavía tiene usuarios. Quitáselo primero a cada uno; los inactivos también cuentan: reactivalos para poder quitárselo.' });
  };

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
    ...(!group.isDefault ? [{ label: 'Eliminar', icon: 'trash' as const, danger: true, onSelect: () => requestDelete(group) }] : []),
  ];

  return <>
    <DataTable label="Grupos de permisos" columns={columns} rows={paged.visible} pagination={paged.pagination} rowKey={(group) => group.id} rowActions={rowActions}
      actionsLabel={(group) => `Más acciones para ${group.name}`} heading={heading} skeletonRows={3}
      toolbar={<span className={styles.toolbarEnd}><Button variant="primary" icon="plus" onClick={() => setEditing('new')} disabled={!catalog.data}>Nuevo grupo</Button></span>}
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
