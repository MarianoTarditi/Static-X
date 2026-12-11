import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { accountKey, type Account, type Session } from '@/auth/session';
import { ErrorNotice, Loading } from '@/components/feedback';
import { Button } from '@/components/ui/button';
import { ApiError, safeError } from '@/lib/api';

type SessionRow = { id: string; createdAt: string; expiresAt: string; isCurrent: boolean };
const dateFormat = new Intl.DateTimeFormat('es-AR', { dateStyle: 'short', timeStyle: 'medium', timeZone: 'America/Argentina/Buenos_Aires' });

function parseSessions(value: unknown): SessionRow[] {
  if (!Array.isArray(value) || value.some(row => !row || typeof row.id !== 'string' ||
    !/^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(row.id) || typeof row.isCurrent !== 'boolean' ||
    [row.createdAt, row.expiresAt].some(date => typeof date !== 'string' || !Number.isFinite(Date.parse(date)))))
    throw new Error('Invalid account sessions');
  return value;
}

export function AccountSessions({ account, session }: { account: Account; session: Session }) {
  const [page, setPage] = useState(1);
  const [closing, setClosing] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const key = ['account-sessions', ...accountKey(account)];
  const query = useQuery({ queryKey: [...key, page], queryFn: async ({ signal }) =>
    parseSessions(await session.privateGet(`/account/sessions?page=${page}`, signal)) });

  async function close(row: SessionRow) {
    if (closing) return;
    const epoch = session.getEpoch();
    setClosing(row.id);
    setError('');
    setMessage('');
    try {
      await session.privateMutation(`/account/sessions/${row.id}`, { method: 'DELETE' });
      if (session.getEpoch() !== epoch) return;
      if (row.isCurrent) await session.restore();
      else {
        await session.queryClient.invalidateQueries({ queryKey: key });
        if (session.getEpoch() === epoch) setMessage('Sesión cerrada.');
      }
    } catch (failure) {
      if (session.getEpoch() !== epoch) return;
      if (failure instanceof ApiError && failure.status === 404) {
        setError('La sesión ya no está disponible.');
        void query.refetch();
      } else setError(safeError(failure, 'No se pudo cerrar la sesión. Intente nuevamente.'));
    } finally { setClosing(null); }
  }

  return <section className="setup-panel" aria-labelledby="account-sessions-title">
    <h2 id="account-sessions-title">Sesiones activas</h2>
    <p>Las horas se muestran según la zona horaria de Buenos Aires.</p>
    {query.isPending ? <Loading>Cargando sesiones…</Loading> : null}
    {query.isError ? <ErrorNotice message={safeError(query.error, 'No se pudieron cargar las sesiones.')} retry={() => { void query.refetch(); }} /> : null}
    {query.data?.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Sesiones de su cuenta">
      <table><thead><tr><th scope="col">Inicio</th><th scope="col">Vencimiento</th><th scope="col">Sesión</th><th scope="col">Acción</th></tr></thead>
        <tbody>{query.data.map(row => <tr key={row.id}>
          <th scope="row"><time dateTime={row.createdAt}>{dateFormat.format(new Date(row.createdAt))}</time></th>
          <td><time dateTime={row.expiresAt}>{dateFormat.format(new Date(row.expiresAt))}</time></td>
          <td>{row.isCurrent ? 'Actual' : 'Otra sesión'}</td>
          <td><Button variant="outline" disabled={closing !== null} onClick={() => { void close(row); }}>
            {closing === row.id ? 'Cerrando…' : row.isCurrent ? 'Cerrar sesión actual' : 'Cerrar esta sesión'}</Button></td>
        </tr>)}</tbody>
      </table>
    </div> : query.data ? <p>No hay sesiones en esta página.</p> : null}
    {page > 1 || query.data?.length === 20 ? <div className="setup-actions">
      <Button variant="outline" disabled={page === 1 || closing !== null} onClick={() => setPage(page - 1)}>Anterior</Button>
      <Button variant="outline" disabled={query.data?.length !== 20 || closing !== null} onClick={() => setPage(page + 1)}>Siguiente</Button>
    </div> : null}
    {error ? <ErrorNotice message={error} /> : null}
    {message ? <p role="status">{message}</p> : null}
  </section>;
}
