import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { Role } from '@/app/roles';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { Button, DataTable, EmptyState, PageHeader, Person, Segmented, SearchField, useToast, type DataTableColumn } from '@/components/ui';
import dt from '@/components/ui/DataTable.module.css';
import { BulkInviteModal } from '@/features/students/components/BulkInviteModal';
import { displayEmail, fullName, type RosterStudent } from '@/features/students/api';
import { trainerName, useTrainerMutations, type Invitation, type Trainer } from '@/features/trainers/api';
import { CancelInvitationModal, DeactivateTrainerModal } from '@/features/trainers/components/TrainerModals';
import { InviteUserDialog } from '../components/InviteUserDialog';
import type { MenuAction } from '@/components/ui/Menu';
import { Icon, type IconName } from '@/components/ui/Icon';
import { formatDate } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useInvitationActions, useInvitationInventory } from '../api';
import styles from './Invitations.module.css';

type Filter = 'all' | 'students' | 'trainers';
type Entry = { key: string; name: string; email: string; role: 'student' | 'trainer'; status: 'noAccount' | 'active' | 'pending' | 'expired' | 'revoked' | 'disabled' | 'inactive' | 'suspended'; date: string | null; dateMeaning?: string; student?: RosterStudent; trainer?: Trainer; invitation?: Invitation };
const PAGE_SIZE = 6;
/** Same icon + colored text treatment as the Students roster «Estado en sistema» (sx-access). */
const STATUS: Record<Entry['status'], { label: string; icon: IconName; tone: string }> = {
  noAccount: { label: 'Sin cuenta', icon: 'user', tone: '' }, active: { label: 'Activa', icon: 'success', tone: 'is-on' },
  pending: { label: 'Pendiente', icon: 'mail', tone: 'is-pending' }, expired: { label: 'Vencida', icon: 'clock', tone: styles.warning ?? '' },
  revoked: { label: 'Revocada', icon: 'close', tone: '' }, disabled: { label: 'Acceso desactivado', icon: 'lock', tone: '' },
  inactive: { label: 'Ficha inactiva', icon: 'ban', tone: '' }, suspended: { label: 'Dado de baja', icon: 'lock', tone: 'is-warning' },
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
        // A registered student is never an inactive ficha: a legacy inactive registered ficha reads as unenrolled.
        : student.appAccessState === 'InvitationExpired' ? 'expired' : student.appAccessState === 'AccessSuspended' || (student.registered && student.appAccessState === 'InactiveFicha') ? 'suspended'
        : student.appAccessState === 'InactiveFicha' ? 'inactive' : 'noAccount',
    })),
    ...trainers.map((trainer): Entry => {
      const invitation = byTrainer.get(trainer.accountId);
      const status: Entry['status'] = !trainer.isEnabled ? 'disabled' : trainer.emailConfirmed ? 'active'
        : invitation?.status === 'Expired' ? 'expired' : invitation?.status === 'Cancelled' ? 'revoked' : 'pending';
      return { key: `trainer-${trainer.accountId}`, name: trainerName(trainer) || '—', email: displayEmail(trainer.email), role: 'trainer', trainer, invitation,
        date: trainerDate(status, trainer, invitation), dateMeaning: status === 'disabled' && trainer.deactivatedAt ? 'Desactivado' : undefined, status };
    }),
    // The student roster has no account ID. Show invitation records independently rather than attributing a link to a ficha by email.
    ...invitations.filter((item) => item.role === Role.Student).map((invitation): Entry => ({
      key: `invitation-${invitation.accountId}`, name: '—', email: displayEmail(invitation.email), role: 'student', invitation,
      status: invitation.status === 'Pending' ? 'pending' : invitation.status === 'Expired' ? 'expired' : 'revoked', date: invitationDate(invitation),
    })),
  ];
}

/** Gym account and invitation overview: students and trainers for administrators, only students for a trainer with Invitations:View. */
export function InvitationsScreen() {
  usePageTitle('Invitaciones');
  const toast = useToast();
  const queryClient = useQueryClient();
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const { can } = useCan();
  const canSend = can(Module.Invitations, Action.Create);
  const canRevoke = can(Module.Invitations, Action.Delete);
  const inventory = useInvitationInventory(isAdmin);
  const trainerActions = useTrainerMutations();
  const invitationActions = useInvitationActions();
  const [params, setParams] = useSearchParams();
  // `rol` is also read so links created while the role dropdown existed keep working.
  const filter: Filter = (isAdmin ? FILTER_FROM_PARAM[params.get('filtro') ?? params.get('rol') ?? ''] : undefined) ?? 'all';
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  // A trainer invites one ficha at a time: from its row the dialog opens with that ficha chosen.
  const [inviting, setInviting] = useState<{ ficha?: RosterStudent } | null>(null);
  const [studentIds, setStudentIds] = useState<number[] | null>(null);
  const [revoking, setRevoking] = useState<Invitation | null>(null);
  const [deactivating, setDeactivating] = useState<Trainer | null>(null);
  const [confirmError, setConfirmError] = useState<string | null>(null);
  const [now] = useState(() => Date.now());
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState<ReadonlySet<string>>(() => new Set());
  const [bulkBusy, setBulkBusy] = useState(false);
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
  const toggle = (key: string) => setSelected((current) => { const next = new Set(current); if (next.has(key)) next.delete(key); else next.add(key); return next; });
  const togglePage = (rows: Entry[], select: boolean) => setSelected((current) => { const next = new Set(current); rows.forEach((entry) => { if (select) next.add(entry.key); else next.delete(entry.key); }); return next; });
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
    setConfirmError(null);
    try { await invitationActions.revoke.mutateAsync(revoking); setRevoking(null); toast({ tone: 'info', title: 'Invitación revocada' }); }
    catch (error) { if (!isAbort(error)) setConfirmError(errorMessage(error)); }
  };
  const changeTrainer = async (trainer: Trainer, enable: boolean) => {
    if (!enable) setConfirmError(null);
    try {
      await (enable ? trainerActions.reactivate : trainerActions.deactivate).mutateAsync(trainer.accountId);
      toast({ tone: 'success', title: enable ? 'Acceso reactivado' : 'Acceso desactivado',
        ...(!enable ? { action: { label: 'Deshacer', onAction: () => void changeTrainer(trainer, true) } } : {}) });
      setDeactivating(null);
      void queryClient.invalidateQueries({ queryKey: ['invitations'] });
    } catch (error) {
      if (isAbort(error)) return;
      // From the open confirmation the failure stays inline; quick actions without a dialog keep the toast.
      if (!enable) setConfirmError(errorMessage(error));
      else toast({ tone: 'danger', title: 'No pudimos cambiar el acceso', description: errorMessage(error) });
    }
  };

  const menuFor = (entry: Entry): MenuAction[] => {
    const pendingInvitation = entry.invitation && entry.status !== 'active' && entry.status !== 'disabled' ? entry.invitation : undefined;
    const revoked = entry.status === 'revoked';
    const canResend = pendingInvitation !== undefined && Date.parse(pendingInvitation.nextResendAt) <= now;
    return [
      ...(canSend && entry.status === 'noAccount' && entry.student?.activo && entry.student.appAccessState === 'NoAccount'
        ? [{ label: 'Enviar invitación', icon: 'mail' as const, onSelect: () => (isAdmin ? setStudentIds([entry.student!.id]) : setInviting({ ficha: entry.student })) }] : []),
      ...(pendingInvitation && canSend ? [{ label: revoked ? 'Enviar invitación' : 'Reenviar invitación', icon: revoked ? 'mail' as const : 'refresh' as const,
        disabled: !canResend || invitationActions.resend.isPending, onSelect: () => void resend(pendingInvitation, revoked) }] : []),
      ...(pendingInvitation && canRevoke && !revoked
        ? [{ label: 'Revocar invitación', icon: 'ban' as const, danger: true, onSelect: () => setRevoking(pendingInvitation) }] : []),
      ...(entry.trainer ? [entry.trainer.isEnabled
        ? { label: 'Desactivar acceso', icon: 'ban' as const, danger: true, onSelect: () => setDeactivating(entry.trainer!) }
        : { label: 'Reactivar acceso', icon: 'rotate' as const, onSelect: () => void changeTrainer(entry.trainer!, true) }] : []),
    ];
  };
  const who = (entry: Entry) => (entry.name === '—' ? entry.email : entry.name);
  const columns: DataTableColumn<Entry>[] = [
    { key: 'account', header: 'Cuenta', className: dt.account, title: (entry) => (entry.name === '—' ? entry.email : `${entry.name} · ${entry.email}`),
      cell: (entry) => <Person name={who(entry)} detail={entry.name !== '—' ? entry.email : undefined} /> },
    ...(isAdmin ? [{ key: 'role', header: 'Rol', width: '140px', className: dt.secondary, cell: (entry: Entry) => (entry.role === 'student' ? 'Alumno' : 'Entrenador') }] : []),
    { key: 'status', header: 'Estado de la cuenta', width: '240px', cell: (entry) => {
      const status = STATUS[entry.status];
      return <span className={status.tone ? `sx-access ${status.tone}` : 'sx-access'}><Icon name={status.icon} />{status.label}</span>;
    } },
    { key: 'date', header: 'Fecha', width: '180px', numeric: true, cell: (entry) => entry.date
      ? <span title={`${entry.dateMeaning ?? DATE_MEANING[entry.status]}: ${formatDate(entry.date)}`}>{formatDate(entry.date)}<span className="visually-hidden"> ({(entry.dateMeaning ?? DATE_MEANING[entry.status]).toLocaleLowerCase('es-AR')})</span></span>
      : <span className={dt.muted}>—</span> },
  ];

  return <>
    <PageHeader title="Invitaciones" description={isAdmin ? 'Estado de las cuentas y los envíos del gimnasio.' : 'Estado de las cuentas de los alumnos y sus invitaciones.'}
      actions={canSend ? <Button variant="primary" icon="userPlus" onClick={() => setInviting({})}>{isAdmin ? 'Invitar usuario' : 'Invitar alumno'}</Button> : undefined} />
    <DataTable label="Invitaciones" columns={columns} rows={inventory.data ? visible : undefined} rowKey={(entry) => entry.key}
      rowActions={canSend || canRevoke ? menuFor : undefined} actionsLabel={(entry) => `Más acciones para ${who(entry)}`}
      selection={canSend ? { isSelected: (entry) => selected.has(entry.key), onToggle: (entry) => toggle(entry.key), onTogglePage: togglePage,
        pageLabel: 'Seleccionar todas las cuentas de esta página', rowLabel: (entry) => `Seleccionar ${who(entry)}` } : undefined}
      toolbar={<>
        {isAdmin ? <Segmented label="Filtrar por rol" value={filter} onChange={setRole}
          options={[
            { value: 'all', label: 'Todos', ...(showCounts ? { count: searched.length } : {}) },
            { value: 'students', label: 'Alumnos', ...(showCounts ? { count: roleCounts.students } : {}) },
            { value: 'trainers', label: 'Entrenadores', ...(showCounts ? { count: roleCounts.trainers } : {}) },
          ]} /> : null}
        <SearchField className="grow" label="Buscar cuentas" placeholder="Nombre o email" value={search} maxLength={320}
          onChange={(event) => { setSearch(event.target.value); goToPage(1); }} />
      </>}
      bulkbar={selected.size > 0 ? <div className="sx-bulkbar" role="region" aria-label="Cuentas seleccionadas">
        <span>{selected.size === 1 ? '1 cuenta seleccionada' : `${selected.size} cuentas seleccionadas`}</span>
        <Button size="sm" icon="refresh" disabled={bulkBusy || resendable.length === 0} onClick={() => void resendSelected()}>Reenviar invitaciones{resendable.length > 0 ? ` (${resendable.length})` : ''}</Button>
        <Button size="sm" variant="ghost" className={dt.bulkClear} disabled={bulkBusy} onClick={() => setSelected(new Set())}>Deseleccionar</Button>
      </div> : null}
      error={inventory.isError ? <EmptyState title="No pudimos cargar las invitaciones" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void inventory.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState> : undefined}
      empty={term
        ? <EmptyState title="Sin resultados" art="search" action={<Button onClick={() => setSearch('')}>Limpiar búsqueda</Button>}>No encontramos cuentas con “{search.trim()}”.</EmptyState>
        : <EmptyState title="Todavía no hay cuentas en esta vista">{isAdmin ? 'Invitá a un entrenador o a un alumno para empezar.' : canSend ? 'Invitá a un alumno para empezar.' : 'Cuando se invite a un alumno, lo vas a ver acá.'}</EmptyState>}
      pagination={inventory.data ? { page: currentPage, pageSize: PAGE_SIZE, totalCount: filtered.length,
        noun: filtered.length === 1 ? 'cuenta' : 'cuentas', onPageChange: goToPage } : null} />
    {inviting ? <InviteUserDialog allowTrainer={isAdmin} singleFicha={!isAdmin} initialFicha={inviting.ficha} onClose={() => setInviting(null)}
      onSelectFichas={(ids) => { setInviting(null); setStudentIds(ids); }}
      onInvited={(type, createdFicha) => { setInviting(null); toast({ tone: 'success', title: 'Invitación enviada',
        description: type === 'student' ? (createdFicha ? 'Creamos la ficha del alumno y le enviamos la invitación.' : 'Le enviamos la invitación al alumno.') : undefined }); }} /> : null}
    {studentIds ? <BulkInviteModal studentIds={studentIds} onClose={() => { setStudentIds(null); void queryClient.invalidateQueries({ queryKey: ['invitations'] }); }} /> : null}
    <CancelInvitationModal invitation={revoking} busy={invitationActions.revoke.isPending} error={confirmError} onCancel={() => { setRevoking(null); setConfirmError(null); }} onConfirm={() => void revoke()} />
    <DeactivateTrainerModal trainer={deactivating} busy={trainerActions.deactivate.isPending} error={confirmError} onCancel={() => { setDeactivating(null); setConfirmError(null); }} onConfirm={() => { if (deactivating) void changeTrainer(deactivating, false); }} />
  </>;
}
