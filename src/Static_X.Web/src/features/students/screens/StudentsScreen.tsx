import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Button, EmptyState, Pagination, SearchField, Segmented } from '@/components/ui';
import { useCurrentGymName } from '@/features/memberships/api';
import { formatCount } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { STUDENT_PAGE_SIZE, useStudentCount, useStudents, type StudentFilter } from '../api';
import { DeactivateStudentModal } from '../components/DeactivateStudentModal';
import { StudentFormModal } from '../components/StudentFormModal';
import { StudentsTable } from '../components/StudentsTable';
import styles from '../components/Students.module.css';
import { useStudentActions } from '../useStudentActions';

const FILTERS: Record<string, StudentFilter> = { activas: 'active', inactivas: 'inactive', todas: 'all' };
const FILTER_PARAM: Record<StudentFilter, string> = { active: 'activas', inactive: 'inactivas', all: 'todas' };

/** Student directory: state filter, search, pagination and ficha actions (GET/POST/PUT/PATCH /api/students). */
export function StudentsScreen() {
  usePageTitle('Alumnos');
  const [params, setParams] = useSearchParams();
  const filter = FILTERS[params.get('estado') ?? ''] ?? 'active';
  const search = params.get('search') ?? '';
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  const [draft, setDraft] = useState(search);
  const gymName = useCurrentGymName();
  const list = useStudents({ page, search, filter });
  const active = useStudentCount('active');
  const inactive = useStudentCount('inactive');
  const actions = useStudentActions();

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

  const counts = { active: active.data, inactive: inactive.data };
  const total = counts.active !== undefined && counts.inactive !== undefined ? counts.active + counts.inactive : undefined;
  const summary = counts.active !== undefined && counts.inactive !== undefined
    ? `${formatCount(counts.active)} ${counts.active === 1 ? 'ficha activa' : 'fichas activas'} y ${formatCount(counts.inactive)} ${counts.inactive === 1 ? 'inactiva' : 'inactivas'}${gymName ? ` en ${gymName}` : ''}.`
    : 'Cargando fichas…';

  const data = list.data;
  let body;
  if (list.isError && !data) {
    body = (
      <div className={styles.tableError}>
        <EmptyState title="No pudimos cargar los alumnos" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Tus datos están bien.
        </EmptyState>
      </div>
    );
  } else if (data && data.totalCount === 0) {
    body = search ? (
      <EmptyState title="Sin resultados" art="search"
        action={<Button onClick={() => { setDraft(''); update({ search: null, page: null }); }}>Limpiar búsqueda</Button>}>
        No encontramos alumnos con “{search}”. Revisá cómo lo escribiste o probá con el email.
      </EmptyState>
    ) : filter === 'inactive' ? (
      <EmptyState title="No hay fichas inactivas">Cuando desactives una ficha, la vas a encontrar acá.</EmptyState>
    ) : (
      <EmptyState title="Todavía no hay alumnos" action={<Button variant="primary" icon="plus" onClick={actions.openCreate}>Nueva ficha</Button>}>
        Cargá el primero para empezar a registrar cuotas y asistencias.
      </EmptyState>
    );
  } else {
    body = (
      <>
        <StudentsTable students={data?.items} loading={!data} onEdit={actions.openEdit}
          onDeactivate={actions.openDeactivate} onReactivate={(student) => void actions.reactivate(student)} />
        {data ? (
          <Pagination className={styles.pagination} page={data.page} pageSize={STUDENT_PAGE_SIZE} totalCount={data.totalCount}
            noun={data.totalCount === 1 ? 'alumno' : 'alumnos'} onPageChange={(next) => update({ page: next > 1 ? String(next) : null })} />
        ) : null}
      </>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Alumnos</h1><p>{summary}</p></div>
        <div className="sx-actions">
          <Button variant="primary" icon="userPlus" onClick={actions.openCreate}>Nueva ficha</Button>
        </div>
      </div>

      <div className="sx-table-wrap">
        <div className={`sx-filterbar ${styles.filters}`}>
          <Segmented label="Estado de la ficha" value={filter} onChange={(value) => update({ estado: value === 'active' ? null : FILTER_PARAM[value], page: null })}
            options={[
              { value: 'active', label: 'Activas', count: counts.active },
              { value: 'inactive', label: 'Inactivas', count: counts.inactive },
              { value: 'all', label: 'Todas', count: total },
            ]} />
          <SearchField className="grow" label="Buscar alumnos" placeholder="Nombre, apellido o email" value={draft}
            maxLength={320} onChange={(event) => setDraft(event.target.value)} />
        </div>
        {body}
      </div>

      {actions.creating ? <StudentFormModal open mode="create" onClose={actions.closeCreate} onSubmit={actions.submitCreate} /> : null}
      {actions.editing ? (
        <StudentFormModal key={actions.editing.id} open mode="edit" initial={actions.editInitial} onClose={actions.closeEdit} onSubmit={actions.submitEdit} />
      ) : null}
      <DeactivateStudentModal student={actions.deactivating} busy={actions.deactivateBusy}
        onCancel={actions.closeDeactivate} onConfirm={() => void actions.confirmDeactivate()} />
    </>
  );
}
