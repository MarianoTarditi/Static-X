import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Button, EmptyState, FeeStatus, FilterMenu, Pagination, SearchField, Segmented, useToast } from '@/components/ui';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import type { PaymentStudent } from '@/features/payments/components/RegisterPaymentModal';
import { useCurrentGymName } from '@/features/memberships/api';
import { saveBlob } from '@/lib/download';
import { formatCount } from '@/lib/format';
import { ApiError, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import {
  EXPORT_FILE_NAME, EXPORT_LIMIT, STUDENT_PAGE_SIZE, exportError, fullName, useRoster, useRosterCount, useStudentExport,
  type AppAccessState, type RosterSort, type RosterStudent, type StudentFilter,
} from '../api';
import { APP_ACCESS_LABEL } from '../components/AppAccess';
import { DeactivateStudentDialog, RestoreAccessDialog } from '../components/StudentConfirmDialogs';
import { BulkInviteModal } from '../components/BulkInviteModal';
import { InviteUserDialog } from '@/features/invitations/components/InviteUserDialog';
import { StudentFormModal } from '../components/StudentFormModal';
import { StudentsTable } from '../components/StudentsTable';
import styles from '../components/Students.module.css';
import { useStudentActions } from '../useStudentActions';

const FILTERS: Record<string, StudentFilter> = { activas: 'active', inactivas: 'inactive', todas: 'all' };
const FILTER_PARAM: Record<StudentFilter, string> = { active: 'activas', inactive: 'inactivas', all: 'todas' };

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

/** Student roster: ficha state, cuota and app filters, name search, pagination, export and ficha actions (GET /api/students/roster). */
export function StudentsScreen() {
  usePageTitle('Alumnos');
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const filter = FILTERS[params.get('estado') ?? ''] ?? 'all';
  const fee = FEE_FROM_PARAM[params.get('cuota') ?? ''] ?? 'all';
  const app = APP_FROM_PARAM[params.get('app') ?? ''] ?? 'all';
  const sort = (['Student', 'CoverageEnd', 'LastPayment'] as const).includes(params.get('sort') as RosterSort)
    ? params.get('sort') as RosterSort : 'CoverageEnd';
  const descending = params.get('descending') === 'true';
  const isTrainer = access.trainer(account);
  const routineReviewDue = isTrainer && params.get('rutinas') === 'por-revisar';
  const search = params.get('search') ?? '';
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  const [draft, setDraft] = useState(search);
  const gymName = useCurrentGymName();
  const list = useRoster({ page, search, filter, paymentStatus: fee === 'all' ? null : FEE_STATUS[fee], appAccess: app === 'all' ? null : app, routineReviewDue, sort, descending });
  const active = useRosterCount('active');
  const inactive = useRosterCount('inactive');
  const actions = useStudentActions();
  const selection = useExportSelection(accountKey(account).join('|'));
  const exporter = useStudentExport();
  const [registering, setRegistering] = useState<PaymentStudent | null>(null);
  const [inviting, setInviting] = useState<number[] | null>(null);
  const [invitingUser, setInvitingUser] = useState(false);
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
  const total = counts.active !== undefined && counts.inactive !== undefined ? counts.active + counts.inactive : undefined;
  const where = gymName ? ` en ${gymName}` : '';
  const summary = counts.active === undefined || counts.inactive === undefined ? 'Cargando fichas…'
    : isAdmin
      ? `${formatCount(counts.active)} ${counts.active === 1 ? 'ficha activa' : 'fichas activas'} y ${formatCount(counts.inactive)} ${counts.inactive === 1 ? 'inactiva' : 'inactivas'}${where}.`
      : `Tenés ${formatCount(counts.active)} ${counts.active === 1 ? 'alumno asignado activo' : 'alumnos asignados activos'} y ${formatCount(counts.inactive)} ${counts.inactive === 1 ? 'inactivo' : 'inactivos'}${where}.`;

  const filtered = Boolean(search) || fee !== 'all' || app !== 'all' || routineReviewDue;
  const data = list.data;
  let body;
  if (list.isError && !data) {
    const denied = list.error instanceof ApiError && list.error.status === 403;
    body = (
      <div className={styles.tableError}>
        {denied ? (
          <EmptyState title="No tenés acceso a este listado" art="error" role="alert">
            Tu acceso a este gimnasio cambió. Volvé a elegir el gimnasio o pedile ayuda al administrador.
          </EmptyState>
        ) : (
          <EmptyState title="No pudimos cargar los alumnos" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
            Revisá tu conexión y probá de nuevo. Tus datos están bien.
          </EmptyState>
        )}
      </div>
    );
  } else if (data && data.totalCount === 0) {
    body = filtered ? (
      <EmptyState title="Sin resultados" art="search"
        action={<Button onClick={() => { setDraft(''); update({ search: null, cuota: null, app: null, rutinas: null, page: null }); }}>Limpiar filtros</Button>}>
        {search ? `No encontramos alumnos con “${search}” y esos filtros. La búsqueda usa el nombre y el apellido.` : 'No encontramos alumnos con esos filtros.'}
      </EmptyState>
    ) : !isAdmin && filter !== 'inactive' ? (
      <EmptyState title="Todavía no tenés alumnos asignados">
        Acá vas a ver solo a los alumnos que el administrador del gimnasio te asigne desde la ficha de cada uno.
      </EmptyState>
    ) : filter === 'inactive' ? (
      <EmptyState title="No hay fichas inactivas">Cuando se desactive una ficha, la vas a encontrar acá.</EmptyState>
    ) : (
      <EmptyState title="Todavía no hay alumnos" action={<Button variant="primary" icon="plus" onClick={actions.openCreate}>Nueva ficha</Button>}>
        Cargá el primero para empezar a registrar cuotas y asistencias.
      </EmptyState>
    );
  } else {
    body = (
      <>
        <StudentsTable students={data?.items} loading={!data} selection={isAdmin ? selection : undefined} sort={sort} descending={descending}
          onSort={(nextSort) => update({ sort: nextSort === 'CoverageEnd' ? null : nextSort, descending: nextSort === sort && !descending ? 'true' : null, page: null })}
          onRegister={(student) => setRegistering({ id: student.id, name: fullName(student) })}
          {...(isAdmin ? {
            onEdit: actions.openEdit, onDeactivate: actions.openDeactivate,
            onReactivate: (student: RosterStudent) => void actions.reactivate(student),
            onRestoreAccess: actions.openRestoreAccess,
          } : {})} />
        {data ? (
          <Pagination className={styles.pagination} page={data.page} pageSize={STUDENT_PAGE_SIZE} totalCount={data.totalCount}
            noun={data.totalCount === 1 ? 'alumno' : 'alumnos'} onPageChange={(next) => update({ page: next > 1 ? String(next) : null })} />
        ) : null}
      </>
    );
  }

  const selected = selection.ids.size;
  return (
    <>
      <div className="sx-page-head">
        <div><h1>Alumnos</h1><p>{summary}</p></div>
        {isAdmin || isTrainer ? (
          <div className="sx-actions">
            {isAdmin ? <Button variant="secondary" icon="userPlus" onClick={actions.openCreate}>Nueva ficha</Button> : null}
            <Button variant="primary" icon="mail" onClick={() => setInvitingUser(true)}>Invitar alumno</Button>
          </div>
        ) : null}
      </div>

      <div className="sx-table-wrap">
        <div className={`sx-filterbar ${styles.filters}`}>
          <Segmented label="Estado de la ficha" value={filter} onChange={(value) => update({ estado: value === 'all' ? null : FILTER_PARAM[value], page: null })}
            options={[
              { value: 'all', label: 'Todos', count: total },
              { value: 'active', label: 'Activos', count: counts.active },
              { value: 'inactive', label: 'Inactivos', count: counts.inactive },
            ]} />
          <SearchField className="grow" label="Buscar alumnos" placeholder="Buscá por nombre, apellido o DNI" value={draft}
            maxLength={320} onChange={(event) => setDraft(event.target.value)} />
          <FilterMenu label="Cuota" value={fee} onChange={(value) => update({ cuota: FEE_PARAM[value], page: null })}
            options={[
              { value: 'all', label: 'Todas' }, { value: 'expired', label: 'Vencida' }, { value: 'soon', label: 'Por vencer' },
              { value: 'current', label: 'Al día' }, { value: 'none', label: 'Sin pagos' },
            ]} />
          <FilterMenu label="Sistema" icon="smartphone" value={app} onChange={(value) => update({ app: APP_PARAM[value], page: null })}
            options={[
              { value: 'all', label: 'Todas' },
              ...(['Active', 'PendingInvitation', 'InvitationExpired', 'AccessSuspended', 'NoAccount', 'InactiveFicha'] as const).map((value) => ({ value, label: APP_ACCESS_LABEL[value] })),
            ]} />
          {isTrainer ? <Button className={styles.reviewAction} size="sm" aria-pressed={routineReviewDue}
            onClick={() => update({ rutinas: routineReviewDue ? null : 'por-revisar', page: null })}>Rutinas por revisar</Button> : null}
        </div>
        {isAdmin && selected > 0 ? (
          <div className="sx-bulkbar" role="region" aria-label="Fichas seleccionadas">
            <span aria-live="polite">{formatCount(selected)} {selected === 1 ? 'seleccionado' : 'seleccionados'}</span>
            {selection.full ? <span className={styles.bulkHint}>Podés invitar o exportar hasta {formatCount(EXPORT_LIMIT)} fichas por vez.</span> : null}
            <Button size="sm" icon="mail" disabled={exporter.isPending} onClick={() => setInviting([...selection.ids].sort((a, b) => a - b))}>Invitar a la app</Button>
            <Button size="sm" icon="sheet" loading={exporter.isPending} onClick={() => void exportSelected()}>
              {exporter.isPending ? 'Exportando…' : 'Exportar a Excel'}
            </Button>
            <Button size="sm" variant="ghost" className={styles.bulkClear} disabled={exporter.isPending} onClick={selection.clear}>Deseleccionar</Button>
          </div>
        ) : null}
        {body}
      </div>

      {actions.creating ? <StudentFormModal open mode="create" onClose={actions.closeCreate} onSubmit={actions.submitCreate} /> : null}
      {actions.editing ? (
        <StudentFormModal key={actions.editing.id} open mode="edit" initial={actions.editInitial} onClose={actions.closeEdit} onSubmit={actions.submitEdit} />
      ) : null}
      <DeactivateStudentDialog student={actions.deactivating} busy={actions.deactivateBusy} error={actions.deactivateError}
        onCancel={actions.closeDeactivate} onConfirm={() => void actions.confirmDeactivate()} />
      <RestoreAccessDialog student={actions.restoring} busy={actions.restoreBusy} error={actions.restoreError}
        onCancel={actions.closeRestoreAccess} onConfirm={() => void actions.confirmRestoreAccess()} />
      {registering ? <RegisterPaymentModal open student={registering} onClose={closeRegister} /> : null}
      {inviting ? <BulkInviteModal studentIds={inviting} onClose={() => setInviting(null)} /> : null}
      {invitingUser ? <InviteUserDialog allowTrainer={false} singleFicha={!isAdmin} onClose={() => setInvitingUser(false)}
        onSelectFichas={(ids) => { setInvitingUser(false); setInviting(ids); }}
        onInvited={(_type, createdFicha) => { setInvitingUser(false); void queryClient.invalidateQueries({ queryKey: ['students'] });
          toast({ tone: 'success', title: 'Invitación enviada', description: createdFicha
            ? 'Creamos la ficha del alumno y le enviamos la invitación.' : 'Le enviamos la invitación al alumno.' }); }} /> : null}
    </>
  );
}
