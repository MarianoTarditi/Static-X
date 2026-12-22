import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Button, EmptyState, FeeStatus, FilterMenu, PageHeader, SearchField, Segmented, useToast } from '@/components/ui';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import type { PaymentStudent } from '@/features/payments/components/RegisterPaymentModal';
import { useCurrentGymName } from '@/features/memberships/api';
import { trainerName as fullTrainerName, useAllTrainers } from '@/features/trainers/api';
import { Icon } from '@/components/ui/Icon';
import { saveBlob } from '@/lib/download';
import { formatCount } from '@/lib/format';
import { ApiError, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import {
  EXPORT_FILE_NAME, EXPORT_LIMIT, STUDENT_PAGE_SIZE, exportError, fullName, useRoster, useRosterCount, useStudentExport,
  type AppAccessState, type RosterRoutineFilter, type RosterSort, type RosterStudent,
} from '../api';
import { APP_ACCESS_LABEL } from '../components/AppAccess';
import { DeactivateStudentDialog, DeleteStudentDialog, ReactivateStudentDialog, UnenrollStudentDialog } from '../components/StudentConfirmDialogs';
import { BulkInviteModal } from '../components/BulkInviteModal';
import { InviteUserDialog } from '@/features/invitations/components/InviteUserDialog';
import { StudentFormModal } from '../components/StudentFormModal';
import { StudentsTable } from '../components/StudentsTable';
import styles from '../components/Students.module.css';
import dt from '@/components/ui/DataTable.module.css';
import { useStudentActions } from '../useStudentActions';


type FeeFilter = 'all' | 'expired' | 'soon' | 'current' | 'none';
const FEE_STATUS: Record<Exclude<FeeFilter, 'all'>, FeeStatus> = {
  expired: FeeStatus.Expired, soon: FeeStatus.ExpiringSoon, current: FeeStatus.Current, none: FeeStatus.NoPayments,
};
const FEE_PARAM: Record<FeeFilter, string | null> = { all: null, expired: 'vencidas', soon: 'por-vencer', current: 'al-dia', none: 'sin-pagos' };
const FEE_FROM_PARAM: Record<string, FeeFilter> = { vencidas: 'expired', 'por-vencer': 'soon', 'al-dia': 'current', 'sin-pagos': 'none' };

type AppFilter = 'all' | AppAccessState;
const APP_PARAM: Record<AppFilter, string | null> = {
  all: null, Active: 'activa', PendingInvitation: 'invitacion', NoAccount: 'sin-cuenta',
  InactiveFicha: 'ficha-inactiva', AccessSuspended: 'suspendido', InvitationExpired: 'invitacion-vencida',
};
const APP_FROM_PARAM: Record<string, AppFilter> = { activa: 'Active', invitacion: 'PendingInvitation', 'sin-cuenta': 'NoAccount',
  'ficha-inactiva': 'InactiveFicha', suspendido: 'AccessSuspended', 'invitacion-vencida': 'InvitationExpired' };

/** Export selection retained across pages and filters, discarded when the signed-in identity or gym changes. */
function useExportSelection(owner: string) {
  const [state, setState] = useState<{ owner: string; ids: Set<number> }>({ owner, ids: new Set() });
  const ids = state.owner === owner ? state.ids : new Set<number>();
  const change = (next: (current: Set<number>) => Set<number>) => setState({ owner, ids: next(new Set(ids)) });
  return {
    ids,
    full: ids.size >= EXPORT_LIMIT,
    onToggle: (student: RosterStudent) => change((next) => {
      if (next.has(student.id)) next.delete(student.id); else if (next.size < EXPORT_LIMIT) next.add(student.id);
      return next;
    }),
    onTogglePage: (students: RosterStudent[], select: boolean) => change((next) => {
      for (const student of students) {
        if (!select) next.delete(student.id);
        else if (next.size < EXPORT_LIMIT) next.add(student.id);
      }
      return next;
    }),
    clear: () => change(() => new Set()),
  };
}

type RoutineFilter = 'all' | RosterRoutineFilter;
const ROUTINE_FROM_PARAM: Record<string, RoutineFilter> = { con: 'any', sin: 'none' };
const ROUTINE_PARAM: Record<RoutineFilter, string | null> = { all: null, any: 'con', none: 'sin' };

/** Roster segment: «Fichas» are people without a registered account; «Alumnos» registered at least once (any state). */
export type RosterSegment = 'fichas' | 'students';

/** System-state filter options per segment: account states that can occur in that segment. */
const SEGMENT_APP_FILTERS: Record<RosterSegment, readonly AppAccessState[]> = {
  fichas: ['NoAccount', 'PendingInvitation', 'InvitationExpired'],
  // A registered student is never an inactive ficha: it is active or unenrolled («Dado de baja»).
  students: ['Active', 'AccessSuspended'],
};

/** Sortable columns per segment. */
const SEGMENT_SORTS: Record<RosterSegment, readonly RosterSort[]> = {
  fichas: ['Student', 'CoverageEnd', 'LastPayment'],
  students: ['Student', 'CoverageEnd', 'LastPayment'],
};
const DEFAULT_SORT: Record<RosterSegment, RosterSort> = { fichas: 'Student', students: 'CoverageEnd' };

/** Roster screen for one segment: ficha state, cuota and app filters, name search, pagination, export and ficha actions (GET /api/students/roster). */
export function StudentsScreen({ segment = 'students' }: { segment?: RosterSegment }) {
  const fichas = segment === 'fichas';
  const registered = !fichas;
  const title = fichas ? 'Fichas' : 'Alumnos';
  usePageTitle(title);
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const { can } = useCan();
  const canInvite = can(Module.Invitations, Action.Create);
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  // Ficha state applies only to Fichas (Activas / Inactivas); Alumnos filter by system state, since unenrolling deactivates the ficha.
  const fichaState = params.get('estado') === 'inactivas' ? 'inactive' : 'active';
  const filter = fichas ? fichaState : 'all';
  const fee = FEE_FROM_PARAM[params.get('cuota') ?? ''] ?? 'all';
  const requestedApp = APP_FROM_PARAM[params.get('app') ?? ''] ?? 'all';
  const app: AppFilter = requestedApp !== 'all' && SEGMENT_APP_FILTERS[segment].includes(requestedApp) ? requestedApp : 'all';
  const defaultSort = DEFAULT_SORT[segment];
  const sort = SEGMENT_SORTS[segment].includes(params.get('sort') as RosterSort) ? params.get('sort') as RosterSort : defaultSort;
  const descending = params.get('descending') === 'true';
  const reviewsRoutines = access.trainer(account) && can(Module.Routines, Action.View);
  const routineReviewDue = reviewsRoutines && params.get('rutinas') === 'por-revisar';
  const search = params.get('search') ?? '';
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  // «Entrenador: …» chip (GymAdmin): keeps only the fichas assigned to that trainer, linked from /entrenadores.
  const trainerFilter = isAdmin ? params.get('entrenador') || null : null;
  // «Rutina» filter (every staff role): ?rutina=sin keeps fichas without any routine, ?rutina=con those with one.
  const routine = ROUTINE_FROM_PARAM[params.get('rutina') ?? ''] ?? 'all';
  const navigate = useNavigate();
  const [draft, setDraft] = useState(search);
  const gymName = useCurrentGymName();
  const list = useRoster({ page, search, filter, paymentStatus: fee === 'all' ? null : FEE_STATUS[fee], appAccess: app === 'all' ? null : app, routineReviewDue, sort, descending, registered, trainer: trainerFilter, routine: routine === 'all' ? null : routine });
  // Fichas count by ficha state; Alumnos by system state (active or unenrolled).
  const active = useRosterCount(fichas ? 'active' : 'all', registered, fichas ? undefined : 'Active', trainerFilter);
  const inactive = useRosterCount(fichas ? 'inactive' : 'all', registered, fichas ? undefined : 'AccessSuspended', trainerFilter);
  // The other segment's total for the same trainer, so Alumnos + Fichas add up to the trainer's «Alumnos asignados».
  const otherSegment = useRosterCount('all', !registered, undefined, trainerFilter);
  const actions = useStudentActions();
  const selection = useExportSelection([...accountKey(account), segment].join('|'));
  const exporter = useStudentExport();
  // The roster row carries the assigned trainer's name for every staff role; the trainer list only labels the GymAdmin «Entrenador» chip.
  const trainers = useAllTrainers(Boolean(trainerFilter) && isAdmin);
  const filteredTrainer = trainerFilter ? trainers.data?.find((trainer) => trainer.accountId === trainerFilter) : undefined;
  const filteredTrainerLabel = filteredTrainer ? fullTrainerName(filteredTrainer) || filteredTrainer.email.toLocaleLowerCase('es-AR')
    : trainers.isLoading ? 'Cargando…' : 'Entrenador no encontrado';
  const trainerName = (accountId: string) => accountId === account.id ? 'Vos' : undefined;
  const [registering, setRegistering] = useState<PaymentStudent | null>(null);
  const [inviting, setInviting] = useState<number[] | null>(null);
  const [invitingUser, setInvitingUser] = useState<{ ficha?: RosterStudent } | null>(null);
  const queryClient = useQueryClient();
  // Payment registration lives in the payments feature; refresh the roster's cuota columns when its dialog closes.
  const closeRegister = () => { setRegistering(null); void queryClient.invalidateQueries({ queryKey: ['students', 'roster'] }); };

  const update = (changes: Record<string, string | null>) => {
    setParams((current) => {
      const next = new URLSearchParams(current);
      Object.entries(changes).forEach(([key, value]) => { if (value === null || value === '') next.delete(key); else next.set(key, value); });
      return next;
    }, { replace: true });
  };

  // Keep the box in sync when the top-bar search navigates here with a new term.
  const [lastSearch, setLastSearch] = useState(search);
  if (search !== lastSearch) { setLastSearch(search); setDraft(search); }

  useEffect(() => {
    if (draft.trim() === search.trim()) return;
    const timer = window.setTimeout(() => update({ search: draft.trim() || null, page: null }), 300);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [draft]);

  const exportSelected = async () => {
    const ids = [...selection.ids].sort((a, b) => a - b);
    try {
      const file = await exporter.mutateAsync(ids);
      saveBlob(file, EXPORT_FILE_NAME);
      toast({ tone: 'success', title: 'Exportación lista', description: `Descargamos ${formatCount(ids.length)} ${ids.length === 1 ? 'ficha' : 'fichas'} en ${EXPORT_FILE_NAME}.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos exportar las fichas', description: exportError(error) });
    }
  };

  const counts = { active: active.data, inactive: inactive.data };
  const total = fichas ? counts.active : counts.active !== undefined && counts.inactive !== undefined ? counts.active + counts.inactive : undefined;
  const where = gymName ? ` en ${gymName}` : '';
  const summary = counts.active === undefined || counts.inactive === undefined ? 'Cargando…'
    : fichas
      ? `${formatCount(counts.active)} ${counts.active === 1 ? 'ficha activa' : 'fichas activas'} y ${formatCount(counts.inactive)} ${counts.inactive === 1 ? 'inactiva' : 'inactivas'} de personas sin cuenta en el sistema${where}.`
      : isAdmin
        ? `${formatCount(counts.active)} ${counts.active === 1 ? 'alumno registrado activo' : 'alumnos registrados activos'} y ${formatCount(counts.inactive)} ${counts.inactive === 1 ? 'dado de baja' : 'dados de baja'}${where}.`
        : `Hay ${formatCount(counts.active)} ${counts.active === 1 ? 'alumno registrado activo' : 'alumnos registrados activos'} y ${formatCount(counts.inactive)} ${counts.inactive === 1 ? 'dado de baja' : 'dados de baja'}${where}.`;
  const noun = fichas ? 'ficha' : 'alumno';
  const nouns = fichas ? 'fichas' : 'alumnos';

  const filtered = Boolean(search) || fee !== 'all' || app !== 'all' || routineReviewDue || Boolean(trainerFilter) || routine !== 'all';
  const data = list.data;
  let error;
  if (list.isError && !data) {
    const denied = list.error instanceof ApiError && list.error.status === 403;
    error = denied ? (
      <EmptyState title="No tenés acceso a este listado" art="error" role="alert">
        Tu acceso a este gimnasio cambió. Volvé a elegir el gimnasio o pedile ayuda al administrador.
      </EmptyState>
    ) : (
      <EmptyState title={fichas ? 'No pudimos cargar las fichas' : 'No pudimos cargar los alumnos'} art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
        Revisá tu conexión y probá de nuevo. Tus datos están bien.
      </EmptyState>
    );
  }
  const empty = filtered ? (
    <EmptyState title="Sin resultados" art="search"
      action={<Button onClick={() => { setDraft(''); update({ search: null, cuota: null, app: null, rutinas: null, rutina: null, entrenador: null, page: null }); }}>Limpiar filtros</Button>}>
      {search ? `No encontramos ${nouns} con “${search}” y esos filtros. La búsqueda usa el nombre, el apellido y el DNI.` : `No encontramos ${nouns} con esos filtros.`}
    </EmptyState>
  ) : fichas ? (
    <EmptyState title="No hay fichas sin cuenta" action={isAdmin ? <Button variant="primary" icon="plus" onClick={actions.openCreate}>Nueva ficha</Button> : undefined}>
      Acá aparecen las personas que entrenan en el gimnasio pero todavía no crearon su cuenta. Cuando aceptan la invitación pasan a Alumnos.
    </EmptyState>
  ) : !isAdmin ? (
    <EmptyState title="Todavía no hay alumnos registrados">
      Acá vas a ver a los alumnos del gimnasio que ya crearon su cuenta. Los que todavía no la crearon están en Fichas.
    </EmptyState>
  ) : (
    <EmptyState title="Todavía no hay alumnos registrados">
      Cuando una ficha acepta la invitación y crea su cuenta, aparece acá con todo su historial.
    </EmptyState>
  );

  const selected = selection.ids.size;
  const toolbar = <>
    {fichas ? <Segmented label="Estado de la ficha" value={fichaState} onChange={(value) => update({ estado: value === 'inactive' ? 'inactivas' : null, page: null })}
      options={[
        { value: 'active', label: 'Activas', count: counts.active },
        { value: 'inactive', label: 'Inactivas', count: counts.inactive },
      ]} /> : <Segmented label="Estado del alumno" value={app} onChange={(value) => update({ app: APP_PARAM[value], page: null })}
      options={[
        { value: 'all', label: 'Todos', count: total },
        { value: 'Active', label: 'Activos', count: counts.active },
        { value: 'AccessSuspended', label: 'Dados de baja', count: counts.inactive },
      ]} />}
    <SearchField className="grow" label={`Buscar ${nouns}`} placeholder="Buscá por nombre, apellido o DNI" value={draft}
      maxLength={320} onChange={(event) => setDraft(event.target.value)} />
    <FilterMenu label="Cuota" value={fee} onChange={(value) => update({ cuota: FEE_PARAM[value], page: null })}
      options={[
        { value: 'all', label: 'Todas' }, { value: 'expired', label: 'Vencida' }, { value: 'soon', label: 'Por vencer' },
        { value: 'current', label: 'Al día' }, { value: 'none', label: 'Sin pagos' },
      ]} />
    {fichas ? <FilterMenu label="Sistema" icon="smartphone" value={app} onChange={(value) => update({ app: APP_PARAM[value], page: null })}
      options={[
        { value: 'all', label: 'Todas' },
        ...SEGMENT_APP_FILTERS[segment].map((value) => ({ value, label: APP_ACCESS_LABEL[value] })),
      ]} /> : null}
    <FilterMenu label="Rutina" icon="dumbbell" value={routine} onChange={(value) => update({ rutina: ROUTINE_PARAM[value], page: null })}
      options={[{ value: 'all', label: 'Todas' }, { value: 'any', label: 'Con rutina' }, { value: 'none', label: 'Sin rutina' }]} />
    {trainerFilter ? <button type="button" className="sx-filter-chip is-active" aria-label={`Quitar filtro Entrenador: ${filteredTrainerLabel}`}
      title="Quitar filtro" onClick={() => update({ entrenador: null, page: null })}>
      Entrenador: <b>{filteredTrainerLabel}</b><Icon name="close" />
    </button> : null}
    {trainerFilter && otherSegment.data ? <Button size="sm" variant="ghost"
      onClick={() => navigate(`/${fichas ? 'students' : 'fichas'}?entrenador=${encodeURIComponent(trainerFilter)}`)}>
      {fichas ? `Ver ${formatCount(otherSegment.data)} en Alumnos` : `Ver ${formatCount(otherSegment.data)} en Fichas`}
    </Button> : null}
    {reviewsRoutines ? <Button className={styles.reviewAction} size="sm" aria-pressed={routineReviewDue}
      onClick={() => update({ rutinas: routineReviewDue ? null : 'por-revisar', page: null })}>Rutinas por revisar</Button> : null}
  </>;
  const bulkbar = isAdmin && selected > 0 ? (
    <div className="sx-bulkbar" role="region" aria-label="Fichas seleccionadas">
      <span aria-live="polite">{formatCount(selected)} {selected === 1 ? 'seleccionado' : 'seleccionados'}</span>
      {selection.full ? <span className={dt.bulkHint}>Podés invitar o exportar hasta {formatCount(EXPORT_LIMIT)} fichas por vez.</span> : null}
      {fichas ? <Button size="sm" icon="mail" disabled={exporter.isPending} onClick={() => setInviting([...selection.ids].sort((a, b) => a - b))}>Invitar a la app</Button> : null}
      <Button size="sm" icon="sheet" loading={exporter.isPending} onClick={() => void exportSelected()}>
        {exporter.isPending ? 'Exportando…' : 'Exportar a Excel'}
      </Button>
      <Button size="sm" variant="ghost" className={dt.bulkClear} disabled={exporter.isPending} onClick={selection.clear}>Deseleccionar</Button>
    </div>
  ) : null;

  return (
    <>
      <PageHeader title={title} description={summary} actions={canInvite ? <>
        {isAdmin && fichas ? <Button variant="secondary" icon="userPlus" onClick={actions.openCreate}>Nueva ficha</Button> : null}
        <Button variant="primary" icon="mail" onClick={() => setInvitingUser({})}>Invitar usuario</Button>
      </> : undefined} />

      <StudentsTable label={title} variant={segment} trainerName={trainerName} students={data?.items} loading={!data} selection={isAdmin ? selection : undefined} sort={sort} descending={descending}
        toolbar={toolbar} bulkbar={bulkbar} error={error} empty={empty}
        pagination={data ? { page: data.page, pageSize: STUDENT_PAGE_SIZE, totalCount: data.totalCount,
          noun: data.totalCount === 1 ? noun : nouns, onPageChange: (next) => update({ page: next > 1 ? String(next) : null }) } : null}
        onSort={(nextSort) => update({ sort: nextSort === defaultSort ? null : nextSort, descending: nextSort === sort && !descending ? 'true' : null, page: null })}
        {...(can(Module.Payments, Action.Create) ? { onRegister: (student: RosterStudent) => setRegistering({ id: student.id, name: fullName(student) }) } : {})}
        {...(fichas && canInvite ? { onInvite: (student: RosterStudent) => setInvitingUser({ ficha: student }) } : {})}
        {...(isAdmin ? {
          onEdit: actions.openEdit, onDeactivate: actions.openDeactivate,
          onReactivate: (student: RosterStudent) => void actions.reactivate(student), onDelete: actions.openDelete,
          onUnenroll: actions.openUnenroll, onReactivateStudent: actions.openReactivateStudent,
        } : {})} />

      {actions.creating ? <StudentFormModal open mode="create" onClose={actions.closeCreate} onSubmit={actions.submitCreate} /> : null}
      {actions.editing ? (
        <StudentFormModal key={actions.editing.id} open mode="edit" initial={actions.editInitial} dniStudentId={isAdmin ? actions.editing.id : undefined}
          onClose={actions.closeEdit} onSubmit={actions.submitEdit} />
      ) : null}
      <DeactivateStudentDialog student={actions.deactivating} busy={actions.deactivateBusy} error={actions.deactivateError}
        onCancel={actions.closeDeactivate} onConfirm={() => void actions.confirmDeactivate()} />
      <DeleteStudentDialog student={actions.deleting} busy={actions.deleteBusy} error={actions.deleteError}
        onCancel={actions.closeDelete} onConfirm={() => void actions.confirmDelete()} />
      <UnenrollStudentDialog student={actions.unenrolling} busy={actions.unenrollBusy} error={actions.unenrollError}
        onCancel={actions.closeUnenroll} onConfirm={() => void actions.confirmUnenroll()} />
      <ReactivateStudentDialog student={actions.restoring} busy={actions.restoreBusy} error={actions.restoreError}
        onCancel={actions.closeReactivateStudent} onConfirm={() => void actions.confirmReactivateStudent()} />
      {registering ? <RegisterPaymentModal open student={registering} onClose={closeRegister} /> : null}
      {inviting ? <BulkInviteModal studentIds={inviting} onClose={() => { setInviting(null); void queryClient.invalidateQueries({ queryKey: ['students'] }); }} /> : null}
      {invitingUser ? <InviteUserDialog allowTrainer={isAdmin} singleFicha={!isAdmin} initialFicha={invitingUser.ficha} onClose={() => setInvitingUser(null)}
        onSelectFichas={(ids) => { setInvitingUser(null); setInviting(ids); }}
        onInvited={(type, createdFicha) => { setInvitingUser(null); void queryClient.invalidateQueries({ queryKey: ['students'] });
          void queryClient.invalidateQueries({ queryKey: ['invitations'] });
          toast({ tone: 'success', title: 'Invitación enviada', description: type === 'trainer' ? 'Le enviamos la invitación al entrenador.' : createdFicha
            ? 'Creamos la ficha del alumno y le enviamos la invitación.' : 'Le enviamos la invitación al alumno.' }); }} /> : null}
    </>
  );
}
