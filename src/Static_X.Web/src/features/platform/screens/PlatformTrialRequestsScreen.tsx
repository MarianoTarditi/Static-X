import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, DataTable, EmptyState, PageHeader } from '@/components/ui';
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
      <PageHeader title="Solicitudes de prueba" description="Consultá los datos para contactar manualmente a cada gimnasio."
        actions={<Link className="sx-btn sx-btn--secondary" to="/gyms">Volver a Gimnasios</Link>} />
      <DataTable label="Solicitudes de prueba" rows={data?.items} rowKey={(item) => item.id} skeletonRows={6}
        columns={[
          { key: 'gym', header: 'Gimnasio', className: dt.ellipsis, title: (item) => item.gymName, cell: (item) => <strong>{item.gymName}</strong> },
          { key: 'whatsApp', header: 'WhatsApp', width: '200px', numeric: true, cell: (item) => item.whatsApp },
          { key: 'date', header: 'Fecha de solicitud', width: '180px', numeric: true, className: dt.muted,
            cell: (item) => <time dateTime={item.createdAt}>{receivedTime.format(new Date(item.createdAt))}</time> },
        ]}
        error={query.isError && !data ? <EmptyState title="No pudimos cargar las solicitudes" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void query.refetch()}>Probar de nuevo</Button>}>Revisá la conexión y probá de nuevo.</EmptyState> : undefined}
        empty={<EmptyState title="No hay solicitudes en esta página" />}
        pagination={data && (page > 1 || data.totalCount > data.pageSize) ? { page: data.page, pageSize: data.pageSize, totalCount: data.totalCount,
          noun: data.totalCount === 1 ? 'solicitud' : 'solicitudes', onPageChange: setPage } : null} />
    </>
  );
}
