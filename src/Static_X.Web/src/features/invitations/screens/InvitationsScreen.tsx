import { useState, type MouseEvent } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { Role } from '@/app/roles';
import { ActionMenu, Button, EmptyState, Modal, Pagination, Person, SearchField, Segmented, SkeletonRows, useToast } from '@/components/ui';
import { BulkInviteModal } from '@/features/students/components/BulkInviteModal';
import { displayEmail, fullName, INVITATION_LIMIT, useRoster, type RosterStudent } from '@/features/students/api';
import { useTrainerMutations, type Invitation, type Trainer } from '@/features/trainers/api';
import { CancelInvitationModal, DeactivateTrainerModal, InviteTrainerModal } from '@/features/trainers/components/TrainerModals';
import type { MenuAction, MenuPoint } from '@/components/ui/Menu';
import { Icon, type IconName } from '@/components/ui/Icon';
import { formatDate } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useInvitationActions, useInvitationInventory } from '../api';
import styles from './Invitations.module.css';

type Filter = 'all' | 'students' | 'trainers';
type Entry = { key: string; name: string; email: string; role: 'student' | 'trainer'; status: 'noAccount' | 'active' | 'pending' | 'expired' | 'revoked' | 'disabled' | 'inactive' | 'suspended'; date: string | null; dateMeaning?: string; student?: RosterStudent; trainer?: Trainer; invitation?: Invitation };
const PAGE_SIZE = 20;
/** Same icon + colored text treatment as the Students roster «Estado en sistema» (sx-access). */
const STATUS: Record<Entry['status'], { label: string; icon: IconName; tone: string }> = {
  noAccount: { label: 'Sin cuenta', icon: 'user', tone: '' }, active: { label: 'Activa', icon: 'success', tone: 'is-on' },
  pending: { label: 'Pendiente', icon: 'mail', tone: 'is-pending' }, expired: { label: 'Vencida', icon: 'clock', tone: styles.warning ?? '' },
  revoked: { label: 'Revocada', icon: 'close', tone: '' }, disabled: { label: 'Acceso desactivado', icon: 'lock', tone: '' },
  inactive: { label: 'Ficha inactiva', icon: 'ban', tone: '' }, suspended: { label: 'Acceso suspendido', icon: 'lock', tone: 'is-warning' },
};
/** What the «Fecha» column means for each state (tooltip and accessible detail). */
const DATE_MEANING: Record<Entry['status'], string> = {
  noAccount: 'Alta de la ficha', active: 'Activada', pending: 'Último envío', expired: 'Último envío',
  revoked: 'Revocada', disabled: 'Activada', inactive: 'Alta de la ficha', suspended: 'Activada',
};
/** First persisted date available, in priority order. */
const first = (...values: Array<string | null | undefined>) => values.find((value): value is string => Boolean(value)) ?? null;

/** Picks the state's date: activation, latest send or revocation; fichas without an account show their registration. */
function studentDate(student: RosterStudent): string | null {
  switch (student.appAccessState) {
    case 'Active': return first(student.accessActivatedAt, student.lastInvitedAt, student.registeredOn);
    case 'PendingInvitation':
    case 'InvitationExpired': return first(student.lastInvitedAt, student.registeredOn);
    case 'AccessSuspended': return first(student.accessActivatedAt, student.lastInvitedAt, student.registeredOn);
    default: return first(student.registeredOn, student.lastInvitedAt);
  }
}
function trainerDate(status: Entry['status'], trainer: Trainer, invitation: Invitation | undefined): string | null {
  if (status === 'disabled' && trainer.deactivatedAt) return trainer.deactivatedAt;
  if (status === 'active' || status === 'disabled') return first(trainer.activatedAt, trainer.lastInvitedAt, invitation?.queuedAt);
  if (status === 'revoked') return first(invitation?.revokedAt, invitation?.queuedAt, trainer.lastInvitedAt);
  return first(invitation?.queuedAt, trainer.lastInvitedAt);
}
const invitationDate = (invitation: Invitation) => (invitation.status === 'Cancelled' ? first(invitation.revokedAt, invitation.queuedAt) : invitation.queuedAt);

const FILTER_PARAM: Record<Filter, string | null> = { all: null, students: 'alumnos', trainers: 'entrenadores' };
const FILTER_FROM_PARAM: Record<string, Filter> = { alumnos: 'students', entrenadores: 'trainers' };

/** Combines available account projections without joining unrelated identities by email. */
function entriesFor(students: RosterStudent[], trainers: Trainer[], invitations: Invitation[]): Entry[] {
  const byTrainer = new Map(invitations.filter((item) => item.role === Role.Trainer).map((item) => [item.accountId, item]));
  return [
    ...students.map((student): Entry => ({
      key: `student-${student.id}`, name: fullName(student), email: displayEmail(student.email), role: 'student', student, date: studentDate(student),
      status: student.appAccessState === 'Active' ? 'active' : student.appAccessState === 'PendingInvitation' ? 'pending'
        : student.appAccessState === 'InvitationExpired' ? 'expired' : student.appAccessState === 'AccessSuspended' ? 'suspended'
        : student.appAccessState === 'InactiveFicha' ? 'inactive' : 'noAccount',
    })),
    ...trainers.map((trainer): Entry => {
      const invitation = byTrainer.get(trainer.accountId);
      const status: Entry['status'] = !trainer.isEnabled ? 'disabled' : trainer.emailConfirmed ? 'active'
        : invitation?.status === 'Expired' ? 'expired' : invitation?.status === 'Cancelled' ? 'revoked' : 'pending';
      return { key: `trainer-${trainer.accountId}`, name: '—', email: displayEmail(trainer.email), role: 'trainer', trainer, invitation,
        date: trainerDate(status, trainer, invitation), dateMeaning: status === 'disabled' && trainer.deactivatedAt ? 'Desactivado' : undefined, status };
    }),
    // The student roster has no account ID. Show invitation records independently rather than attributing a link to a ficha by email.
    ...invitations.filter((item) => item.role === Role.Student).map((invitation): Entry => ({
      key: `invitation-${invitation.accountId}`, name: '—', email: displayEmail(invitation.email), role: 'student', invitation,
      status: invitation.status === 'Pending' ? 'pending' : invitation.status === 'Expired' ? 'expired' : 'revoked', date: invitationDate(invitation),
    })),
  ];
}

/** Selects existing active fichas before the protected bulk preview and confirmation. */
function StudentSelector({ onClose, onSelect }: { onClose: () => void; onSelect: (ids: number[]) => void }) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState<number[]>([]);
  const roster = useRoster({ page, filter: 'active', appAccess: 'NoAccount', search });
  return <Modal open onClose={onClose} title="Invitar alumno" description="Elegí fichas activas sin cuenta para revisar sus invitaciones."
    footer={<><Button onClick={onClose}>Cancelar</Button><Button variant="primary" icon="mail" disabled={selected.length === 0}
      onClick={() => onSelect(selected)}>Revisar invitaciones ({selected.length})</Button></>}>
    <div className={styles.modalStack}>
      <SearchField label="Buscar alumnos" placeholder="Nombre o apellido" value={search} onChange={(event) => { setSearch(event.target.value); setPage(1); }} />
      {roster.isError ? <p role="alert">No pudimos cargar las fichas. <Button size="sm" onClick={() => void roster.refetch()}>Probar de nuevo</Button></p>
        : !roster.data ? <p role="status">Cargando fichas…</p>
          : roster.data.items.length === 0 ? <p>No hay fichas disponibles para invitar.</p>
            : <div className={styles.selection}>{roster.data.items.map((student) => <label key={student.id} className={styles.selectionRow}>
              <input type="checkbox" className="sx-check" checked={selected.includes(student.id)} disabled={selected.length >= INVITATION_LIMIT && !selected.includes(student.id)}
                onChange={() => setSelected((current) => current.includes(student.id) ? current.filter((id) => id !== student.id) : [...current, student.id])} />
              <span><Person name={fullName(student)} detail={displayEmail(student.email)} /></span>
            </label>)}</div>}
      {roster.data && roster.data.totalCount > 20 ? <Pagination page={roster.data.page} pageSize={20} totalCount={roster.data.totalCount}
        noun="alumnos" onPageChange={setPage} /> : null}
    </div>
  </Modal>;
}

/** Gym account and invitation overview for selected administrators. */
export function InvitationsScreen() {
  usePageTitle('Invitaciones');
  const toast = useToast();
  const queryClient = useQueryClient();
  const inventory = useInvitationInventory();
  const trainerActions = useTrainerMutations();
  const invitationActions = useInvitationActions();
  const [params, setParams] = useSearchParams();
  // `rol` is also read so links created while the role dropdown existed keep working.
  const filter: Filter = FILTER_FROM_PARAM[params.get('filtro') ?? params.get('rol') ?? ''] ?? 'all';
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  const [invitingTrainer, setInvitingTrainer] = useState(false);
  const [selectingStudent, setSelectingStudent] = useState(false);
  const [studentIds, setStudentIds] = useState<number[] | null>(null);
  const [revoking, setRevoking] = useState<Invitation | null>(null);
  const [deactivating, setDeactivating] = useState<Trainer | null>(null);
  const [now] = useState(() => Date.now());
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState<ReadonlySet<string>>(() => new Set());
  const [bulkBusy, setBulkBusy] = useState(false);
  const [contextMenu, setContextMenu] = useState<{ key: string; point: MenuPoint } | null>(null);
  /** Opens the row's actions at the pointer, like the Students roster. */
  const openMenu = (event: MouseEvent, key: string) => {
    if ((event.target as Element).closest('a, button, input, label, [role="menu"], [data-row-ignore]')) return;
    event.preventDefault();
    setContextMenu({ key, point: { x: event.clientX, y: event.clientY } });
  };
  /** Applies URL param changes (null deletes) and clears the selection. */
  const update = (changes: Record<string, string | null>) => { setSelected(new Set()); setParams((current) => {
    const result = new URLSearchParams(current);
    for (const [key, value] of Object.entries(changes)) { if (value === null) result.delete(key); else result.set(key, value); }
    return result;
  }, { replace: true }); };
  const goToPage = (next: number) => update({ page: next > 1 ? String(next) : null });
  const setRole = (next: Filter) => update({ filtro: FILTER_PARAM[next], rol: null, page: null });
  const rows = inventory.data ? entriesFor(inventory.data.students, inventory.data.trainers, inventory.data.invitations) : [];
  const term = search.trim().toLocaleLowerCase('es-AR');
  const searched = term ? rows.filter((entry) => `${entry.name} ${entry.email}`.toLocaleLowerCase('es-AR').includes(term)) : rows;
  const filtered = searched.filter((entry) => filter === 'all' || entry.role === (filter === 'students' ? 'student' : 'trainer'));
  const roleCounts = { students: searched.filter((entry) => entry.role === 'student').length, trainers: searched.filter((entry) => entry.role === 'trainer').length };
  const showCounts = Boolean(inventory.data) && !inventory.isError;
  const currentPage = Math.min(page, Math.max(1, Math.ceil(filtered.length / PAGE_SIZE)));
  const visible = filtered.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);
  const selectedOnPage = visible.filter((entry) => selected.has(entry.key)).length;
  const allOnPage = visible.length > 0 && selectedOnPage === visible.length;
  const toggle = (key: string) => setSelected((current) => { const next = new Set(current); if (next.has(key)) next.delete(key); else next.add(key); return next; });
  const togglePage = () => setSelected(allOnPage ? new Set() : new Set(visible.map((entry) => entry.key)));
  /** Selected pending or expired invitations whose resend window is open. */
  const resendable = visible.filter((entry) => selected.has(entry.key) && entry.invitation && (entry.status === 'pending' || entry.status === 'expired')
    && Date.parse(entry.invitation.nextResendAt) <= now).map((entry) => entry.invitation!);
  /** Resends the selected invitations one by one through the existing per-row endpoint. */
  const resendSelected = async () => {
    setBulkBusy(true);
    let sent = 0; let failed = 0;
    for (const invitation of resendable) {
      try { await invitationActions.resend.mutateAsync(invitation); sent += 1; }
      catch (error) { if (isAbort(error)) break; failed += 1; }
    }
    setBulkBusy(false);
    if (sent > 0) toast({ tone: 'success', title: sent === 1 ? 'Invitación reenviada' : `${sent} invitaciones reenviadas` });
    if (failed > 0) toast({ tone: 'danger', title: failed === 1 ? 'No pudimos reenviar 1 invitación' : `No pudimos reenviar ${failed} invitaciones`, description: 'Podés reenviarlas una hora después del último envío.' });
    setSelected(new Set());
  };

  /** Issues a replacement link; for revoked invitations the backend supersedes the revoked one with a new token. */
  const resend = async (invitation: Invitation, revoked: boolean) => {
    try { await invitationActions.resend.mutateAsync(invitation); toast({ tone: 'success', title: revoked ? 'Invitación enviada' : 'Invitación reenviada' }); }
    catch (error) { if (!isAbort(error)) toast({ tone: 'danger', title: revoked ? 'No pudimos enviar la invitación' : 'No pudimos reenviar la invitación', description: error instanceof ApiError && error.status === 409 ? 'Podés enviarla una hora después del último envío.' : errorMessage(error) }); }
  };
  const revoke = async () => {
    if (!revoking) return;
    try { await invitationActions.revoke.mutateAsync(revoking); setRevoking(null); toast({ tone: 'info', title: 'Invitación revocada' }); }
    catch (error) { if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos revocar la invitación', description: errorMessage(error) }); }
  };
  const changeTrainer = async (trainer: Trainer, enable: boolean) => {
    try {
      await (enable ? trainerActions.reactivate : trainerActions.deactivate).mutateAsync(trainer.accountId);
      toast({ tone: 'success', title: enable ? 'Acceso reactivado' : 'Acceso desactivado',
        ...(!enable ? { action: { label: 'Deshacer', onAction: () => void changeTrainer(trainer, true) } } : {}) });
      setDeactivating(null);
      void queryClient.invalidateQueries({ queryKey: ['invitations'] });
    } catch (error) { if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos cambiar el acceso', description: errorMessage(error) }); }
  };

  return <>
    <div className="sx-page-head"><div><h1>Invitaciones</h1><p>Estado de las cuentas y los envíos del gimnasio.</p></div>
      <div className="sx-actions"><Button icon="userPlus" onClick={() => setInvitingTrainer(true)}>Invitar entrenador</Button>
        <Button variant="primary" icon="mail" onClick={() => setSelectingStudent(true)}>Invitar alumno</Button></div>
    </div>
    <div className="sx-table-wrap">
      <div className={`sx-filterbar ${styles.filters}`}>
        <Segmented label="Filtrar por rol" value={filter} onChange={setRole}
          options={[
            { value: 'all', label: 'Todos', ...(showCounts ? { count: searched.length } : {}) },
            { value: 'students', label: 'Alumnos', ...(showCounts ? { count: roleCounts.students } : {}) },
            { value: 'trainers', label: 'Entrenadores', ...(showCounts ? { count: roleCounts.trainers } : {}) },
          ]} />
        <SearchField className="grow" label="Buscar cuentas" placeholder="Nombre o email" value={search} maxLength={320}
          onChange={(event) => { setSearch(event.target.value); goToPage(1); }} /></div>
      {selected.size > 0 ? <div className="sx-bulkbar" role="region" aria-label="Cuentas seleccionadas">
        <span>{selected.size === 1 ? '1 cuenta seleccionada' : `${selected.size} cuentas seleccionadas`}</span>
        <Button size="sm" icon="refresh" disabled={bulkBusy || resendable.length === 0} onClick={() => void resendSelected()}>Reenviar invitaciones{resendable.length > 0 ? ` (${resendable.length})` : ''}</Button>
        <Button size="sm" variant="ghost" className={styles.bulkClear} disabled={bulkBusy} onClick={() => setSelected(new Set())}>Deseleccionar</Button>
      </div> : null}
      {inventory.isError ? <EmptyState title="No pudimos cargar las invitaciones" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void inventory.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState>
        : inventory.data && filtered.length === 0 ? (term
          ? <EmptyState title="Sin resultados" art="search" action={<Button onClick={() => setSearch('')}>Limpiar búsqueda</Button>}>No encontramos cuentas con “{search.trim()}”.</EmptyState>
          : <EmptyState title="Todavía no hay cuentas en esta vista">Invitá a un entrenador o a un alumno para empezar.</EmptyState>)
          : <><div className="sx-table-scroll"><table className={`sx-table ${styles.table}`}>
            <colgroup><col className={styles.colCheck} /><col className={styles.colAccount} /><col className={styles.colRole} /><col className={styles.colStatus} /><col className={styles.colSent} /><col className={styles.colActions} /></colgroup>
            <thead><tr><th scope="col" className={styles.check}>
              <input type="checkbox" className="sx-check" aria-label="Seleccionar todas las cuentas de esta página" checked={allOnPage}
                ref={(node) => { if (node) node.indeterminate = selectedOnPage > 0 && !allOnPage; }}
                disabled={!inventory.data || visible.length === 0} onChange={togglePage} /></th><th scope="col">Cuenta</th><th scope="col">Rol</th><th scope="col">Estado de la cuenta</th><th scope="col">Fecha</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
            <tbody aria-busy={!inventory.data || undefined}>{!inventory.data ? <SkeletonRows rows={8} columns={6} /> : visible.map((entry) => {
              const status = STATUS[entry.status];
              const who = entry.name === '—' ? entry.email : entry.name;
              const pendingInvitation = entry.invitation && entry.status !== 'active' && entry.status !== 'disabled' ? entry.invitation : undefined;
              const revoked = entry.status === 'revoked';
              const canResend = pendingInvitation !== undefined && Date.parse(pendingInvitation.nextResendAt) <= now;
              const menu: MenuAction[] = [
                ...(entry.status === 'noAccount' && entry.student?.activo && entry.student.appAccessState === 'NoAccount'
                  ? [{ label: 'Enviar invitación', icon: 'mail' as const, onSelect: () => setStudentIds([entry.student!.id]) }] : []),
                ...(pendingInvitation ? [{ label: revoked ? 'Enviar invitación' : 'Reenviar invitación', icon: revoked ? 'mail' as const : 'refresh' as const,
                  disabled: !canResend || invitationActions.resend.isPending, onSelect: () => void resend(pendingInvitation, revoked) }] : []),
                ...(pendingInvitation && entry.status !== 'revoked'
                  ? [{ label: 'Revocar invitación', icon: 'ban' as const, danger: true, onSelect: () => setRevoking(pendingInvitation) }] : []),
                ...(entry.trainer ? [entry.trainer.isEnabled
                  ? { label: 'Desactivar acceso', icon: 'ban' as const, danger: true, onSelect: () => setDeactivating(entry.trainer!) }
                  : { label: 'Reactivar acceso', icon: 'rotate' as const, onSelect: () => void changeTrainer(entry.trainer!, true) }] : []),
              ];
              const isSelected = selected.has(entry.key);
              return <tr key={entry.key} className={isSelected ? 'is-selected' : undefined} onContextMenu={menu.length > 0 ? (event) => openMenu(event, entry.key) : (event) => event.preventDefault()}>
                <td className={styles.check} data-row-ignore><input type="checkbox" className="sx-check" aria-label={`Seleccionar ${who}`} checked={isSelected} onChange={() => toggle(entry.key)} /></td>
                <td data-label="Cuenta" className={`lead ${styles.account}`} title={entry.name === '—' ? entry.email : `${entry.name} · ${entry.email}`}><Person name={who} detail={entry.name === '—' ? undefined : entry.email} /></td>
                <td data-label="Rol" className={styles.role}>{entry.role === 'student' ? 'Alumno' : 'Entrenador'}</td>
                <td data-label="Estado"><span className={status.tone ? `sx-access ${status.tone}` : 'sx-access'}><Icon name={status.icon} />{status.label}</span></td>
                <td data-label="Fecha" className="sx-num">{entry.date
                  ? <span title={`${entry.dateMeaning ?? DATE_MEANING[entry.status]}: ${formatDate(entry.date)}`}>{formatDate(entry.date)}<span className="visually-hidden"> ({(entry.dateMeaning ?? DATE_MEANING[entry.status]).toLocaleLowerCase('es-AR')})</span></span>
                  : <span className={styles.muted}>—</span>}</td>
                <td data-label="Acciones" className={styles.act} data-row-ignore>
                  {menu.length > 0 ? <ActionMenu portal openAt={contextMenu?.key === entry.key ? contextMenu.point : null} label={`Más acciones para ${who}`} actions={menu} /> : null}
                </td></tr>;
            })}</tbody>
          </table></div>
            {inventory.data ? <Pagination className={styles.pagination} page={currentPage} pageSize={PAGE_SIZE} totalCount={filtered.length}
              noun={filtered.length === 1 ? 'cuenta' : 'cuentas'} onPageChange={goToPage} /> : null}</>}
    </div>
    {invitingTrainer ? <InviteTrainerModal onClose={() => setInvitingTrainer(false)} onInvite={async (key, email) => {
      await trainerActions.invite.mutateAsync({ key, email }); setInvitingTrainer(false);
      void queryClient.invalidateQueries({ queryKey: ['invitations'] }); toast({ tone: 'success', title: 'Invitación enviada' });
    }} /> : null}
    {selectingStudent ? <StudentSelector onClose={() => setSelectingStudent(false)} onSelect={(ids) => { setSelectingStudent(false); setStudentIds(ids); }} /> : null}
    {studentIds ? <BulkInviteModal studentIds={studentIds} onClose={() => { setStudentIds(null); void queryClient.invalidateQueries({ queryKey: ['invitations'] }); }} /> : null}
    <CancelInvitationModal invitation={revoking} busy={invitationActions.revoke.isPending} onCancel={() => setRevoking(null)} onConfirm={() => void revoke()} />
    <DeactivateTrainerModal trainer={deactivating} busy={trainerActions.deactivate.isPending} onCancel={() => setDeactivating(null)} onConfirm={() => { if (deactivating) void changeTrainer(deactivating, false); }} />
  </>;
}
