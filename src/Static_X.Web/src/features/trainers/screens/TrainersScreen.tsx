import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Button, DataTable, EmptyState, PageHeader, Person, SearchField, Segmented, useToast, type DataTableColumn } from '@/components/ui';
import { Icon, type IconName } from '@/components/ui/Icon';
import type { MenuAction } from '@/components/ui/Menu';
import dt from '@/components/ui/DataTable.module.css';
import { InviteUserDialog } from '@/features/invitations/components/InviteUserDialog';
import { BulkInviteModal } from '@/features/students/components/BulkInviteModal';
import { displayEmail } from '@/features/students/api';
import { formatDate } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { trainerName, useAllTrainers, useTrainerInvitations, useTrainerMutations, type Invitation, type Trainer } from '../api';
import { CancelInvitationModal, DeactivateTrainerModal } from '../components/TrainerModals';

type Status = 'active' | 'pending' | 'expired' | 'revoked' | 'disabled';
type Filter = 'all' | 'active' | 'pending' | 'disabled';
interface Row { trainer: Trainer; invitation?: Invitation; status: Status; date: string | null; dateMeaning: string }

const PAGE_SIZE = 6;
const STATUS: Record<Status, { label: string; icon: IconName; tone: string }> = {
  active: { label: 'Activo', icon: 'success', tone: 'is-on' }, pending: { label: 'Invitación pendiente', icon: 'mail', tone: 'is-pending' },
  expired: { label: 'Invitación vencida', icon: 'clock', tone: 'is-warning' }, revoked: { label: 'Invitación revocada', icon: 'close', tone: '' },
  disabled: { label: 'Suspendido', icon: 'lock', tone: '' },
};
const FILTER_PARAM: Record<Filter, string | null> = { all: null, active: 'activos', pending: 'pendientes', disabled: 'desactivados' };
const FILTER_FROM_PARAM: Record<string, Filter> = { activos: 'active', pendientes: 'pending', desactivados: 'disabled' };
const first = (...values: Array<string | null | undefined>) => values.find((value): value is string => Boolean(value)) ?? null;
const matches = (filter: Filter, status: Status) => filter === 'all' || (filter === 'pending' ? status === 'pending' || status === 'expired' || status === 'revoked' : filter === status);

/**
 * Membership access state: Pendiente (invitation not accepted yet), Activo (accepted, not blocked) or Suspendido (blocked).
 * Older responses without isAccepted/isBlocked are treated as accepted, with a disabled membership read as suspended.
 */
export function accessState(trainer: Pick<Trainer, 'isAccepted' | 'isBlocked' | 'isEnabled'>): 'pending' | 'active' | 'suspended' {
  const accepted = trainer.isAccepted ?? true;
  if (trainer.isBlocked ?? (accepted && !trainer.isEnabled)) return 'suspended';
  return accepted ? 'active' : 'pending';
}

/** Derives the trainer's account state and its relevant date from the membership and its latest invitation. */
function toRow(trainer: Trainer, invitation: Invitation | undefined): Row {
  const status: Status = accessState(trainer) === 'suspended' ? 'disabled' : accessState(trainer) === 'active' ? 'active'
    : invitation?.status === 'Expired' ? 'expired' : invitation?.status === 'Cancelled' ? 'revoked' : 'pending';
  if (status === 'disabled') return { trainer, invitation, status, date: first(trainer.deactivatedAt, trainer.activatedAt), dateMeaning: trainer.deactivatedAt ? 'Desactivado' : 'Activado' };
  if (status === 'active') return { trainer, invitation, status, date: first(trainer.activatedAt, trainer.lastInvitedAt), dateMeaning: 'Activado' };
  if (status === 'revoked') return { trainer, invitation, status, date: first(invitation?.revokedAt, invitation?.queuedAt), dateMeaning: 'Revocada' };
  return { trainer, invitation, status, date: first(invitation?.queuedAt, trainer.lastInvitedAt), dateMeaning: 'Último envío' };
}

/** Gym trainers (GymAdmin): name, email, account state and date, with name, access and invitation actions. */
export function TrainersScreen() {
  usePageTitle('Entrenadores');
  const toast = useToast();
  const trainers = useAllTrainers();
  const invitations = useTrainerInvitations();
  const mutations = useTrainerMutations();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const assignedPath = (trainer: Trainer) => `/students?entrenador=${encodeURIComponent(trainer.accountId)}`;
  const filter: Filter = FILTER_FROM_PARAM[params.get('estado') ?? ''] ?? 'all';
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  const [search, setSearch] = useState('');
  const [inviting, setInviting] = useState(false);
  const [studentIds, setStudentIds] = useState<number[] | null>(null);
  const [deactivating, setDeactivating] = useState<Trainer | null>(null);
  const [revoking, setRevoking] = useState<Invitation | null>(null);
  const [confirmError, setConfirmError] = useState<string | null>(null);
  const [now] = useState(() => Date.now());

  const update = (changes: Record<string, string | null>) => setParams((current) => {
    const next = new URLSearchParams(current);
    for (const [key, value] of Object.entries(changes)) { if (value === null) next.delete(key); else next.set(key, value); }
    return next;
  }, { replace: true });

  const byAccount = new Map((invitations.data?.items ?? []).map((item) => [item.accountId, item]));
  const all = trainers.data?.map((trainer) => toRow(trainer, byAccount.get(trainer.accountId)));
  const term = search.trim().toLocaleLowerCase('es-AR');
  const searched = all?.filter((row) => !term || `${trainerName(row.trainer)} ${row.trainer.email}`.toLocaleLowerCase('es-AR').includes(term));
  const filtered = searched?.filter((row) => matches(filter, row.status));
  const currentPage = Math.min(page, Math.max(1, Math.ceil((filtered?.length ?? 0) / PAGE_SIZE)));
  const visible = filtered?.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);
  const count = (value: Filter) => searched?.filter((row) => matches(value, row.status)).length;

  const changeAccess = async (trainer: Trainer, enable: boolean) => {
    setConfirmError(null);
    try {
      await (enable ? mutations.reactivate : mutations.deactivate).mutateAsync(trainer.accountId);
      setDeactivating(null);
      toast({ tone: 'success', title: enable ? 'Acceso reactivado' : 'Acceso desactivado',
        ...(!enable ? { action: { label: 'Deshacer', onAction: () => void changeAccess(trainer, true) } } : {}) });
    } catch (error) {
      if (isAbort(error)) return;
      if (!enable) setConfirmError(errorMessage(error));
      else toast({ tone: 'danger', title: 'No pudimos cambiar el acceso', description: errorMessage(error) });
    }
  };
  const resend = async (invitation: Invitation) => {
    try { await mutations.resend.mutateAsync(invitation.accountId); toast({ tone: 'success', title: 'Invitación reenviada' }); }
    catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos reenviar la invitación',
        description: error instanceof ApiError && error.status === 409 ? 'Podés reenviarla una hora después del último envío.' : errorMessage(error) });
    }
  };
  const revoke = async () => {
    if (!revoking) return;
    setConfirmError(null);
    try { await mutations.cancel.mutateAsync(revoking.accountId); setRevoking(null); toast({ tone: 'info', title: 'Invitación cancelada' }); }
    catch (error) { if (!isAbort(error)) setConfirmError(errorMessage(error)); }
  };

  const columns: DataTableColumn<Row>[] = [
    { key: 'trainer', header: 'Entrenador', className: dt.account, title: (row) => `${trainerName(row.trainer) || 'Sin nombre'} · ${displayEmail(row.trainer.email)}`,
      cell: (row) => <Person name={trainerName(row.trainer) || displayEmail(row.trainer.email)}
        detail={trainerName(row.trainer) ? displayEmail(row.trainer.email) : undefined} /> },
    { key: 'status', header: 'Estado de la cuenta', width: '240px', cell: (row) => {
      const status = STATUS[row.status];
      return <span className={status.tone ? `sx-access ${status.tone}` : 'sx-access'}><Icon name={status.icon} />{status.label}</span>;
    } },
    { key: 'assigned', header: 'Alumnos asignados', numeric: true, cell: (row) => row.trainer.assignedStudentCount === undefined || row.trainer.assignedStudentCount === null
      ? <span className={dt.muted}>No disponible</span>
      : <Link to={assignedPath(row.trainer)} className={dt.countLink} title="Ver alumnos asignados"
          aria-label={`Ver ${row.trainer.assignedStudentCount} ${row.trainer.assignedStudentCount === 1 ? 'alumno asignado' : 'alumnos asignados'} a ${trainerName(row.trainer) || displayEmail(row.trainer.email)}`}>
          {row.trainer.assignedStudentCount}</Link> },
    { key: 'registered', header: 'Fecha de registro', cell: (row) => accessState(row.trainer) === 'pending' ? <span className={dt.muted}>Pendiente</span>
      : row.trainer.activatedAt ? <span title="Fecha en que aceptó la invitación al gimnasio">{formatDate(row.trainer.activatedAt)}</span>
        : <span className={dt.muted}>—</span> },
    { key: 'date', header: 'Último evento', width: '180px', numeric: true, cell: (row) => row.date
      ? <span title={`${row.dateMeaning}: ${formatDate(row.date)}`}>{formatDate(row.date)}<span className="visually-hidden"> ({row.dateMeaning.toLocaleLowerCase('es-AR')})</span></span>
      : <span className={dt.muted}>—</span> },
  ];
  const rowActions = (row: Row): MenuAction[] => {
    const pending = row.invitation && row.status !== 'active' && row.status !== 'disabled' ? row.invitation : undefined;
    return [
      { label: 'Ver alumnos asignados', icon: 'users' as const, onSelect: () => navigate(assignedPath(row.trainer)) },
      ...(pending && row.status !== 'revoked' ? [{ label: 'Reenviar invitación', icon: 'refresh' as const,
        disabled: Date.parse(pending.nextResendAt) > now || mutations.resend.isPending, onSelect: () => void resend(pending) }] : []),
      ...(pending && row.status === 'revoked' ? [{ label: 'Enviar invitación', icon: 'mail' as const,
        disabled: Date.parse(pending.nextResendAt) > now || mutations.resend.isPending, onSelect: () => void resend(pending) }] : []),
      ...(pending && row.status !== 'revoked' ? [{ label: 'Cancelar invitación', icon: 'ban' as const, danger: true, onSelect: () => setRevoking(pending) }] : []),
      ...(row.status === 'active' ? [{ label: 'Desactivar acceso', icon: 'ban' as const, danger: true, onSelect: () => setDeactivating(row.trainer) }] : []),
      ...(row.status === 'disabled' ? [{ label: 'Reactivar acceso', icon: 'rotate' as const, onSelect: () => void changeAccess(row.trainer, true) }] : []),
    ];
  };

  const loaded = Boolean(trainers.data);
  const active = all?.filter((row) => row.status === 'active').length;
  return <>
    <PageHeader title="Entrenadores" description={active === undefined ? 'Cargando…'
      : `${active} ${active === 1 ? 'entrenador activo' : 'entrenadores activos'} de ${all!.length} en el gimnasio.`}
      actions={<Button variant="primary" icon="mail" onClick={() => setInviting(true)}>Invitar usuario</Button>} />
    <DataTable label="Entrenadores" columns={columns} rows={visible} rowKey={(row) => row.trainer.accountId} rowActions={rowActions}
      actionsLabel={(row) => `Más acciones para ${trainerName(row.trainer) || displayEmail(row.trainer.email)}`}
      toolbar={<>
        <Segmented label="Estado de la cuenta" value={filter} onChange={(value) => update({ estado: FILTER_PARAM[value], page: null })}
          options={[
            { value: 'all', label: 'Todos', ...(loaded ? { count: count('all') } : {}) },
            { value: 'active', label: 'Activos', ...(loaded ? { count: count('active') } : {}) },
            { value: 'pending', label: 'Invitados', ...(loaded ? { count: count('pending') } : {}) },
            { value: 'disabled', label: 'Desactivados', ...(loaded ? { count: count('disabled') } : {}) },
          ]} />
        <SearchField className="grow" label="Buscar entrenadores" placeholder="Nombre, apellido o mail" value={search} maxLength={320}
          onChange={(event) => { setSearch(event.target.value); update({ page: null }); }} />
      </>}
      error={trainers.isError ? <EmptyState title="No pudimos cargar los entrenadores" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void trainers.refetch()}>Probar de nuevo</Button>}>Revisá tu conexión y probá de nuevo.</EmptyState> : undefined}
      empty={term || filter !== 'all'
        ? <EmptyState title="Sin resultados" art="search" action={<Button onClick={() => { setSearch(''); update({ estado: null, page: null }); }}>Limpiar filtros</Button>}>
            No encontramos entrenadores con esos filtros.</EmptyState>
        : <EmptyState title="Todavía no hay entrenadores" action={<Button variant="primary" icon="mail" onClick={() => setInviting(true)}>Invitar usuario</Button>}>
            Invitá a tu primer entrenador para que pueda armar rutinas y seguir a sus alumnos.</EmptyState>}
      pagination={filtered ? { page: currentPage, pageSize: PAGE_SIZE, totalCount: filtered.length,
        noun: filtered.length === 1 ? 'entrenador' : 'entrenadores', onPageChange: (next) => update({ page: next > 1 ? String(next) : null }) } : null} />

    {inviting ? <InviteUserDialog allowTrainer onClose={() => setInviting(false)}
      onSelectFichas={(ids) => { setInviting(false); setStudentIds(ids); }}
      onInvited={(type, createdFicha) => { setInviting(false); toast({ tone: 'success', title: 'Invitación enviada',
        description: type === 'trainer' ? 'Le enviamos la invitación al entrenador.' : createdFicha
          ? 'Creamos la ficha del alumno y le enviamos la invitación.' : 'Le enviamos la invitación al alumno.' }); }} /> : null}
    {studentIds ? <BulkInviteModal studentIds={studentIds} onClose={() => setStudentIds(null)} /> : null}
    <DeactivateTrainerModal trainer={deactivating} busy={mutations.deactivate.isPending} error={confirmError}
      onCancel={() => { setDeactivating(null); setConfirmError(null); }} onConfirm={() => { if (deactivating) void changeAccess(deactivating, false); }} />
    <CancelInvitationModal invitation={revoking} busy={mutations.cancel.isPending} error={confirmError}
      onCancel={() => { setRevoking(null); setConfirmError(null); }} onConfirm={() => void revoke()} />
  </>;
}
