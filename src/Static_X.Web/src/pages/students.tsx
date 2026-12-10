import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { accountKey, isStaff, type Account, type Session } from '@/auth/session';
import { parseStudentPage, studentsPath, type StudentFilters } from '@/features/students/api';
import { ApiError, safeError } from '@/lib/api';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { ErrorNotice, Loading } from '@/components/feedback';

export default function StudentsPage() {
  const { session, state } = useSession();
  if (state.status !== 'authenticated' || state.busy || !isStaff(state.account)) return null;
  return <StudentDirectory key={JSON.stringify(accountKey(state.account))} account={state.account} session={session} />;
}

const exportLimit = 200;
const spreadsheetType = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

function StudentDirectory({ account, session }: { account: Account; session: Session }) {
  const [draft, setDraft] = useState('');
  const [filters, setFilters] = useState<StudentFilters>({ page: 1, search: '', state: '' });
  const [selected, setSelected] = useState<Set<number>>(() => new Set());
  const [downloading, setDownloading] = useState(false);
  const [exportError, setExportError] = useState('');
  const canExport = account.role === 1;
  const query = useQuery({
    queryKey: ['students', ...accountKey(account), filters],
    queryFn: async ({ signal }) => parseStudentPage(await session.privateGet(studentsPath(filters), signal)),
  });
  const data = query.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  function search(event: FormEvent) {
    event.preventDefault();
    setFilters((previous) => ({ ...previous, search: draft.trim(), page: 1 }));
  }

  function toggle(id: number, checked: boolean) {
    setSelected(previous => {
      const next = new Set(previous);
      if (!checked) next.delete(id);
      else if (next.size < exportLimit) next.add(id);
      return next;
    });
  }

  async function exportStudents() {
    if (!canExport || selected.size === 0 || downloading) return;
    const epoch = session.getEpoch();
    setDownloading(true);
    setExportError('');
    try {
      const file = await session.privateDownload('/students/export', { studentIds: [...selected] });
      if (session.getEpoch() !== epoch) return;
      if (!(file instanceof Blob) || file.type !== spreadsheetType || file.size === 0) throw new Error('Invalid spreadsheet response');
      const url = URL.createObjectURL(file);
      const download = document.createElement('a');
      download.href = url;
      download.download = 'alumnos.xlsx';
      try { download.click(); }
      finally { window.setTimeout(() => URL.revokeObjectURL(url), 1000); }
    } catch (error) {
      if (session.getEpoch() === epoch) setExportError(error instanceof ApiError && error.status === 404
        ? 'Una o más fichas seleccionadas ya no están disponibles. Revise la selección.'
        : safeError(error, 'No se pudo descargar el archivo de alumnos. Intente nuevamente.'));
    } finally { setDownloading(false); }
  }

  return (
    <section className="page-content" aria-labelledby="students-title">
      <div className="page-heading">
        <div>
          <p className="eyebrow">PERSONAS / DIRECTORIO</p>
          <h1 id="students-title">Alumnos<span className="heading-dot">.</span></h1>
          <p className="page-description">Las personas detrás del progreso. El directorio de alumnos de su gimnasio.</p>
        </div>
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
        {canExport && selected.size > 0 ? <div className="directory-toolbar">
          <span role="status">Fichas seleccionadas: {selected.size} de {exportLimit}</span>
          <Button variant="outline" disabled={downloading} onClick={() => { setSelected(new Set()); setExportError(''); }}>Limpiar selección</Button>
          <Button disabled={downloading} onClick={() => { void exportStudents(); }}>{downloading ? 'Preparando archivo…' : 'Exportar a Excel'}</Button>
        </div> : null}
        {exportError ? <ErrorNotice message={exportError} /> : null}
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
              <thead><tr>{canExport ? <th scope="col">Selección</th> : null}<th scope="col">Alumno</th><th scope="col">Correo electrónico</th><th scope="col">Estado</th></tr></thead>
              <tbody>
                {data.items.map((student) => (
                  <tr key={student.id}>
                    {canExport ? <td><input type="checkbox" aria-label={`Seleccionar ficha de ${student.nombre} ${student.apellido}`}
                      checked={selected.has(student.id)} disabled={downloading || (!selected.has(student.id) && selected.size >= exportLimit)}
                      onChange={(event) => toggle(student.id, event.target.checked)} /></td> : null}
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
      <p className="directory-footnote">{canExport ? 'Puede seleccionar fichas de distintas páginas del gimnasio actual para exportarlas juntas.' : 'Se muestran los alumnos que tiene asignados en el gimnasio actual.'}</p>
    </section>
  );
}
