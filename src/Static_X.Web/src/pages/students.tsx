import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { isStaff } from '@/auth/session';
import { parseStudentPage, studentsPath, type StudentFilters } from '@/features/students/api';
import { safeError } from '@/lib/api';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { ErrorNotice, Loading } from '@/components/feedback';

export default function StudentsPage() {
  const { session, state } = useSession();
  const [draft, setDraft] = useState('');
  const [filters, setFilters] = useState<StudentFilters>({ page: 1, search: '', state: '' });
  const account = state.status === 'authenticated' ? state.account : null;
  const allowed = !!account && isStaff(account) && state.status === 'authenticated' && !state.busy;
  const query = useQuery({
    queryKey: ['students', account?.id, account?.gymId, filters],
    enabled: allowed,
    queryFn: async ({ signal }) => parseStudentPage(await session.privateGet(studentsPath(filters), signal)),
  });
  if (!allowed) return null;
  const data = query.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  function search(event: FormEvent) {
    event.preventDefault();
    setFilters((previous) => ({ ...previous, search: draft.trim(), page: 1 }));
  }

  return (
    <section className="page-content" aria-labelledby="students-title">
      <div className="page-heading">
        <div>
          <p className="eyebrow">PERSONAS / DIRECTORIO</p>
          <h1 id="students-title">Alumnos<span className="heading-dot">.</span></h1>
          <p className="page-description">Las personas detrás del progreso. El directorio de alumnos de su gimnasio.</p>
        </div>
        <span className="readonly-label">ACCESO DE SOLO LECTURA</span>
      </div>
      <div className="directory-panel">
        <div className="directory-toolbar">
          <form className="search-form" onSubmit={search}>
            <label className="sr-only" htmlFor="search">Buscar alumnos</label>
            <Input
              id="search" value={draft} maxLength={320} type="search"
              onChange={(event) => setDraft(event.target.value)}
              placeholder="Buscar por nombre o correo electrónico"
            />
            <Button variant="outline" type="submit">Buscar</Button>
          </form>
          <div className="state-filter">
            <label htmlFor="student-state">Estado del alumno</label>
            <select
              id="student-state" value={filters.state}
              onChange={(event) => {
                const value = event.target.value;
                setFilters((previous) => ({ ...previous, state: value, page: 1 }));
              }}
            >
              <option value="">Todos los estados</option>
              <option value="true">Activo</option>
              <option value="false">Inactivo</option>
            </select>
          </div>
        </div>
        <div className="directory-summary">
          <span>{filters.search ? `Resultados para “${filters.search}”` : 'Directorio de alumnos'}</span>
          <span>{query.isFetching ? 'Actualizando…' : data && !query.isError
            ? `${new Intl.NumberFormat('es-AR').format(data.totalCount)} ${data.totalCount === 1 ? 'alumno' : 'alumnos'}` : '—'}</span>
        </div>
        {query.isPending ? (
          <Loading>Cargando alumnos…</Loading>
        ) : query.isError ? (
          <ErrorNotice
            message={safeError(query.error, 'No se pudieron cargar los alumnos. Revise su conexión e intente nuevamente.')}
            retry={() => { void query.refetch(); }}
          />
        ) : data && data.items.length === 0 ? (
          <div className="empty-state">
            <span aria-hidden="true">↗</span>
            <h2>No se encontraron alumnos</h2>
            <p>{filters.search || filters.state
              ? 'Pruebe con otra búsqueda o estado del alumno.'
              : 'Los alumnos registrados en su gimnasio aparecerán aquí.'}</p>
          </div>
        ) : data ? (
          <div className="table-scroll" role="region" aria-label="Resultados de alumnos" tabIndex={0}>
            <table>
              <caption className="sr-only">Alumnos de su gimnasio</caption>
              <thead><tr><th scope="col">Alumno</th><th scope="col">Correo electrónico</th><th scope="col">Estado</th></tr></thead>
              <tbody>
                {data.items.map((student) => (
                  <tr key={student.id}>
                    <th scope="row">
                      <span className="student-avatar" aria-hidden="true">
                        {student.nombre.charAt(0)}{student.apellido.charAt(0)}
                      </span>
                      <span>{student.nombre} {student.apellido}</span>
                    </th>
                    <td>{student.email}</td>
                    <td>
                      <span className={`state-badge ${student.activo ? 'is-active' : ''}`}>
                        <span aria-hidden="true" />{student.activo ? 'Activo' : 'Inactivo'}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
        <div className="pagination">
          <p aria-live="polite">{data && !query.isError ? `Página ${new Intl.NumberFormat('es-AR').format(data.page)} de ${new Intl.NumberFormat('es-AR').format(totalPages)}` : `Página ${new Intl.NumberFormat('es-AR').format(filters.page)}`}</p>
          <div>
            <Button
              variant="outline" aria-label="Página anterior"
              disabled={query.isFetching || filters.page <= 1}
              onClick={() => setFilters((previous) => ({ ...previous, page: previous.page - 1 }))}
            >←<span>Anterior</span></Button>
            <Button
              variant="outline" aria-label="Página siguiente"
              disabled={query.isFetching || query.isError || !data || filters.page >= totalPages}
              onClick={() => setFilters((previous) => ({ ...previous, page: previous.page + 1 }))}
            ><span>Siguiente</span>→</Button>
          </div>
        </div>
      </div>
      <p className="directory-footnote">Solo se muestran alumnos de su gimnasio actual. El acceso a la cuenta y el estado del alumno se administran por separado.</p>
    </section>
  );
}
