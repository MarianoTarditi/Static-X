import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, EmptyState, Pagination, SkeletonRows } from '@/components/ui';
import dt from '@/components/ui/DataTable.module.css';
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
      <div className="sx-table-wrap">
        {query.isError && !data ? <EmptyState title="No pudimos cargar las solicitudes" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void query.refetch()}>Probar de nuevo</Button>}>Revisá la conexión y probá de nuevo.</EmptyState>
          : data && data.items.length === 0 ? <EmptyState title="No hay solicitudes en esta página" />
            : <div className="sx-table-scroll"><table className={`sx-table ${dt.table} ${dt.fixed}`} style={{ minWidth: 560 }} aria-label="Solicitudes de prueba">
              <colgroup><col /><col style={{ width: 200 }} /><col style={{ width: 180 }} /></colgroup>
              <thead><tr><th scope="col">Gimnasio</th><th scope="col">WhatsApp</th><th scope="col">Fecha de solicitud</th></tr></thead>
              <tbody aria-busy={!data || undefined}>{!data ? <SkeletonRows rows={6} columns={3} /> : data.items.map((item) => <tr key={item.id}>
                <td className={dt.ellipsis} title={item.gymName}><strong>{item.gymName}</strong></td>
                <td className="sx-num">{item.whatsApp}</td>
                <td className={`sx-num ${dt.muted}`}><time dateTime={item.createdAt}>{receivedTime.format(new Date(item.createdAt))}</time></td>
              </tr>)}</tbody>
            </table></div>}
        {data && (page > 1 || data.totalCount > data.pageSize) ? <Pagination className={dt.pagination} page={data.page} pageSize={data.pageSize}
          totalCount={data.totalCount} noun={data.totalCount === 1 ? 'solicitud' : 'solicitudes'} onPageChange={setPage} /> : null}
      </div>
    </>
  );
}
