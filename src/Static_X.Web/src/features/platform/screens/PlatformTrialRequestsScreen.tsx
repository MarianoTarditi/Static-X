import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, EmptyState } from '@/components/ui';
import { usePageTitle } from '@/lib/usePageTitle';
import { useTrialRequests } from '../api';

const receivedTime = new Intl.DateTimeFormat('es-AR', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Argentina/Buenos_Aires', hourCycle: 'h23',
});

export function PlatformTrialRequestsScreen() {
  usePageTitle('Solicitudes de prueba');
  const [page, setPage] = useState(1);
  const query = useTrialRequests(page);
  const data = query.data;
  return (
    <>
      <div className="sx-page-head"><div><h1>Solicitudes de prueba</h1><p>Consulte los datos para contactar manualmente a cada gimnasio.</p></div>
        <Link to="/gyms">Volver a Gimnasios</Link></div>
      {query.isError ? <EmptyState title="No se pudieron cargar las solicitudes" role="alert"
        action={<Button onClick={() => void query.refetch()}>Reintentar</Button>}>Compruebe la conexión y vuelva a intentarlo.</EmptyState>
        : !data ? <p role="status">Cargando solicitudes…</p>
          : <div className="sx-table-wrap">
              {data.items.length ? <div className="sx-table-scroll"><table className="sx-table" aria-label="Solicitudes de prueba">
                <thead><tr><th scope="col">Gimnasio</th><th scope="col">WhatsApp</th><th scope="col">Fecha de solicitud</th></tr></thead>
                <tbody>{data.items.map((item) => <tr key={item.id}><td>{item.gymName}</td><td>{item.whatsApp}</td>
                  <td><time dateTime={item.createdAt}>{receivedTime.format(new Date(item.createdAt))}</time></td></tr>)}</tbody>
              </table></div> : <EmptyState title="No hay solicitudes en esta página" />}
              {page > 1 || data.totalCount > data.pageSize ? <nav className="sx-pagination" aria-label="Paginación de solicitudes">
                <Button size="sm" disabled={page === 1} onClick={() => setPage(page - 1)}>Página anterior</Button>
                <span>Página {data.page}</span>
                <Button size="sm" disabled={page * data.pageSize >= data.totalCount} onClick={() => setPage(page + 1)}>Página siguiente</Button>
              </nav> : null}
            </div>}
    </>
  );
}
