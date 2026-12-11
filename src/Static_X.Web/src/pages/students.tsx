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
const invitationLabels = { Queued: 'Invitación en cola', Unavailable: 'Ficha no disponible', InvalidEmail: 'Correo electrónico no válido', Conflict: 'La ficha ya tiene una cuenta o una invitación, o requiere revisión' };
type InvitationResult = { studentId: number; status: keyof typeof invitationLabels };
const previewLabels = { Ready: 'Lista para enviar', AlreadyInvited: 'Ya tiene cuenta o invitación', InvalidEmail: invitationLabels.InvalidEmail, Unavailable: invitationLabels.Unavailable };
type PreviewRow = { studentId: number; name: string | null; email: string | null; status: keyof typeof previewLabels };
type InvitationPreview = { batchId: string; previewToken: string; rows: PreviewRow[] };

function StudentDirectory({ account, session }: { account: Account; session: Session }) {
  const [draft, setDraft] = useState('');
  const [filters, setFilters] = useState<StudentFilters>({ page: 1, search: '', state: '' });
  const [selected, setSelected] = useState<Set<number>>(() => new Set());
  const [downloading, setDownloading] = useState(false);
  const [inviting, setInviting] = useState(false);
  const [invitationResults, setInvitationResults] = useState<InvitationResult[]>([]);
  const [invitationError, setInvitationError] = useState('');
  const [preview, setPreview] = useState<InvitationPreview | null>(null);
  const readyIds = preview?.rows.filter(row => row.status === 'Ready').map(row => row.studentId) ?? [];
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
    setPreview(null);
    setInvitationError('');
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

  async function reviewInvitations() {
    if (!canExport || selected.size === 0 || inviting || downloading) return;
    const studentIds = [...selected].sort((a, b) => a - b);
    const batchId = crypto.randomUUID();
    const epoch = session.getEpoch();
    setInviting(true);
    setPreview(null);
    setInvitationError('');
    setInvitationResults([]);
    try {
      const value = await session.privatePost('/accounts/invitations/students/bulk/preview', { studentIds, batchId });
      if (session.getEpoch() !== epoch) return;
      const response = value as Partial<InvitationPreview> | null;
      if (!response || typeof response.previewToken !== 'string' || !response.previewToken || !Array.isArray(response.rows) ||
        response.rows.length !== studentIds.length || response.rows.some((row, index) => !row || row.studentId !== studentIds[index] ||
          !Object.hasOwn(previewLabels, row.status) || (row.name !== null && typeof row.name !== 'string') ||
          (row.email !== null && typeof row.email !== 'string') || (row.status === 'Ready' && (!row.name || !row.email)))) throw new Error('Invalid invitation preview');
      setPreview({ batchId, previewToken: response.previewToken, rows: response.rows });
    } catch (error) {
      if (session.getEpoch() === epoch) setInvitationError(safeError(error, 'No se pudo revisar la selección. Intente nuevamente.'));
    } finally { setInviting(false); }
  }

  async function inviteStudents() {
    if (!canExport || !preview || readyIds.length === 0 || inviting || downloading) return;
    const epoch = session.getEpoch();
    setInviting(true);
    setInvitationError('');
    try {
      const response = await session.privatePost('/accounts/invitations/students/bulk', {
        studentIds: readyIds, batchId: preview.batchId, previewToken: preview.previewToken,
      });
      if (session.getEpoch() !== epoch) return;
      if (!Array.isArray(response) || response.length !== readyIds.length || response.some((row, index) =>
        !row || row.studentId !== readyIds[index] || !Object.hasOwn(invitationLabels, row.status))) throw new Error('Invalid invitation results');
      setInvitationResults(response as InvitationResult[]);
      setPreview(null);
    } catch (error) {
      if (session.getEpoch() !== epoch) return;
      if (error instanceof ApiError && error.status === 409) {
        setPreview(null);
        setInvitationError('La revisión ya no está disponible. Vuelva a revisar las invitaciones.');
      } else setInvitationError(safeError(error, 'No se pudo confirmar el resultado del lote. Reintente con la misma selección.'));
    } finally { setInviting(false); }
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
          <Button variant="outline" disabled={downloading || inviting} onClick={() => { setSelected(new Set()); setPreview(null); setExportError(''); setInvitationError(''); }}>Limpiar selección</Button>
          <Button variant="outline" disabled={downloading || inviting} onClick={() => { void exportStudents(); }}>{downloading ? 'Preparando archivo…' : 'Exportar a Excel'}</Button>
          <Button disabled={downloading || inviting || preview !== null} onClick={() => { void reviewInvitations(); }}>Invitar a la app</Button>
        </div> : null}
        {exportError ? <ErrorNotice message={exportError} /> : null}
        {invitationError ? <ErrorNotice message={invitationError} /> : null}
        {preview ? <section aria-labelledby="invitation-preview-title">
          <div className="directory-toolbar"><h2 id="invitation-preview-title">Revisar invitaciones</h2><span role="status">Listas para enviar: {readyIds.length} de {preview.rows.length}.</span></div>
          <div className="table-scroll" tabIndex={0} role="region" aria-label="Destinatarios de invitaciones">
            <table><thead><tr><th scope="col">N.º de ficha</th><th scope="col">Alumno</th><th scope="col">Correo electrónico</th><th scope="col">Estado</th></tr></thead><tbody>
              {preview.rows.map(row => <tr key={row.studentId}><th scope="row">{row.studentId}</th><td>{row.name ?? '—'}</td><td>{row.email || '—'}</td><td>{previewLabels[row.status]}</td></tr>)}
            </tbody></table>
          </div>
          <div className="directory-toolbar">
            <Button variant="outline" disabled={inviting} onClick={() => { setPreview(null); setInvitationError(''); }}>Cancelar revisión</Button>
            <Button disabled={inviting || downloading || readyIds.length === 0} onClick={() => { void inviteStudents(); }}>
              {inviting ? 'Solicitando invitaciones…' : 'Confirmar envío'}
            </Button>
          </div>
        </section> : null}
        {invitationResults.length > 0 ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Resultados de invitaciones">
          <p className="directory-summary" role="status">Invitaciones en cola: {invitationResults.filter(row => row.status === 'Queued').length} de {invitationResults.length}.</p>
          <table><thead><tr><th scope="col">N.º de ficha</th><th scope="col">Resultado</th></tr></thead><tbody>
            {invitationResults.map(row => <tr key={row.studentId}><th scope="row">{row.studentId}</th><td>{invitationLabels[row.status]}</td></tr>)}
          </tbody></table>
        </div> : null}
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
                      checked={selected.has(student.id)} disabled={downloading || inviting || (!selected.has(student.id) && selected.size >= exportLimit)}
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
      <p className="directory-footnote">{canExport ? 'Puede seleccionar fichas de distintas páginas para exportarlas o invitar a sus alumnos a la app.' : 'Se muestran los alumnos que tiene asignados en el gimnasio actual.'}</p>
    </section>
  );
}
