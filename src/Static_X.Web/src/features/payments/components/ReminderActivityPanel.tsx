import { useState } from 'react';
import { Badge, Button, EmptyState } from '@/components/ui';
import { formatDate } from '@/lib/format';
import { useReminderActivity, type ReminderActivityStatus, type ReminderDeliveryEvidence, type ReminderPhase } from '../api';

const statusLabels: Record<ReminderActivityStatus, string> = {
  pending: 'Pendiente', simulated: 'Simulado', omitted: 'Omitido', uncertain: 'Incierto',
  accepted: 'Aceptado por WhatsApp', rejected: 'Rechazado por WhatsApp', ambiguous: 'Sin confirmar',
};

const deliveryLabels: Record<ReminderDeliveryEvidence, string> = {
  sent: 'Enviado', delivered: 'Entregado', read: 'Leído', failed: 'Falló la entrega', conflict: 'Datos de entrega inconsistentes',
};

const stageLabels: Record<ReminderPhase, string> = {
  before: 'Tres días antes', due: 'Día del vencimiento', overdue: 'Después del vencimiento',
};

function omissionLabel(reason: unknown): string {
  switch (reason) {
    case 'scheduleChanged': return 'La etapa está desactivada';
    case 'coverageChanged': return 'Cambió la cobertura de la cuota';
    case 'verificationChanged': return 'La autorización o la verificación ya no están vigentes';
    case 'recipientUnavailable': return 'No se pudo validar el destino';
    case 'expired': return 'Terminó el día previsto';
    default: return '—';
  }
}

export function ReminderActivityPanel() {
  const [status, setStatus] = useState<ReminderActivityStatus | ''>('');
  const [page, setPage] = useState(1);
  const activity = useReminderActivity(page, status);
  const data = activity.data;

  return (
    <section className="sx-card" aria-label="Actividad de recordatorios">
      <div className="sx-card-head"><div><h2>Actividad de recordatorios</h2>
        <p>Incluye intentos simulados y envíos por WhatsApp. Un mensaje aceptado no confirma la entrega; los intentos sin confirmar no se reenvían.</p></div></div>
      <div className="sx-card-body">
        <div className="sx-actions">
          <label>Estado del intento{' '}
            <select value={status} onChange={(event) => { setStatus(event.target.value as ReminderActivityStatus | ''); setPage(1); }}>
              <option value="">Todos</option>
              {Object.entries(statusLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </label>
          <Button size="sm" disabled={activity.isFetching} onClick={() => void activity.refetch()}>Actualizar actividad</Button>
        </div>
        {activity.isError ? <p role="alert">No se pudo cargar la actividad. Vuelva a intentarlo.</p>
          : !data ? <p role="status">Cargando actividad…</p>
          : !data.items.length ? <EmptyState title={status ? 'No hay intentos para este estado' : 'No hay intentos en esta página'} />
          : <div className="sx-table-scroll"><table className="sx-table" aria-label="Intentos de recordatorio">
            <thead><tr><th scope="col">Fecha</th><th scope="col">Alumno</th><th scope="col">Etapa</th><th scope="col">Estado</th><th scope="col">Motivo de omisión</th><th scope="col">Entrega</th></tr></thead>
            <tbody>{data.items.map((item) => <tr key={`${item.businessDate}:${item.phase}:${item.studentId}`}>
              <td><time dateTime={item.businessDate}>{formatDate(item.businessDate)}</time></td>
              <td>{item.studentName}</td><td>{stageLabels[item.phase]}</td>
              <td><Badge tone={item.status === 'simulated' || item.status === 'accepted' ? 'success' : 'neutral'}>{statusLabels[item.status]}</Badge></td>
              <td>{omissionLabel(item.omissionReason)}</td>
              <td>{item.deliveryEvidence ? deliveryLabels[item.deliveryEvidence] : '—'}</td>
            </tr>)}</tbody>
          </table></div>}
        {data && (page > 1 || data.totalCount > data.pageSize) ? <nav className="sx-pagination" aria-label="Paginación de actividad">
          <Button size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Página anterior</Button><span>Página {data.page}</span>
          <Button size="sm" disabled={page * data.pageSize >= data.totalCount} onClick={() => setPage(page + 1)}>Página siguiente</Button>
        </nav> : null}
      </div>
    </section>
  );
}
