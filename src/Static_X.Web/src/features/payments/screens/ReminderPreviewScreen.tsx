import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Badge, Button, EmptyState } from '@/components/ui';
import { daysBetween } from '@/lib/dates';
import { formatDate } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useReminderPreview, useReminderSimulation, type ReminderPhase } from '../api';
import { ReminderScheduleForm } from '../components/ReminderScheduleForm';
import { ReminderActivityPanel } from '../components/ReminderActivityPanel';

const stages = [
  { value: 'before', label: 'Tres días antes' },
  { value: 'due', label: 'Día del vencimiento' },
  { value: 'overdue', label: 'Después del vencimiento' },
] as const;

const deliveryLabels = {
  eligible: 'Cumple los requisitos',
  noConsent: 'Sin autorización vigente',
  unverifiedWhatsApp: 'WhatsApp sin verificar',
  renewed: 'Cuota renovada',
};

export function ReminderPreviewScreen() {
  usePageTitle('Recordatorios de cuota');
  const [phase, setPhase] = useState<ReminderPhase>('before');
  const [page, setPage] = useState(1);
  const [historyPage, setHistoryPage] = useState(1);
  const [showHistory, setShowHistory] = useState(false);
  const [showActivity, setShowActivity] = useState(false);
  const preview = useReminderPreview(phase, page);
  const { history, run } = useReminderSimulation(historyPage, showHistory);
  const data = preview.data;

  return (
    <>
      <div className="sx-page-head"><div><h1>Recordatorios de cuota</h1><p>Simulación según el vencimiento, la autorización y la verificación de WhatsApp. No se programan ni se envían mensajes.</p></div></div>
      <ReminderScheduleForm />
      <section className="sx-card" aria-label="Vista previa de vencimientos">
        <div className="sx-card-head"><div><h2>Vista previa de vencimientos</h2>
          <p>{data ? `Fecha de referencia en Buenos Aires: ${formatDate(data.businessDate)}.` : 'Seleccione una etapa del recordatorio.'}</p></div></div>
        <div className="sx-card-body">
          <div className="sx-segmented" role="group" aria-label="Etapa del recordatorio">
            {stages.map((stage) => <button key={stage.value} type="button" aria-pressed={phase === stage.value}
              className={phase === stage.value ? 'is-active' : undefined} onClick={() => { setPhase(stage.value); setPage(1); }}>{stage.label}</button>)}
          </div>
          <p className="sx-hint">Las renovaciones se evalúan con el nuevo vencimiento; el vencimiento anterior deja de aparecer.</p>
          <div className="sx-actions">
            <Button size="sm" disabled={!data?.scheduledTime || preview.isFetching || preview.isError} loading={run.isPending} onClick={() => {
              if (!data) return;
              run.mutate({ phase, businessDate: data.businessDate }, { onSuccess: () => { setHistoryPage(1); setShowHistory(true); } });
            }}>Guardar simulación</Button>
            <Button size="sm" aria-expanded={showHistory} onClick={() => setShowHistory(!showHistory)}>{showHistory ? 'Ocultar historial' : 'Ver historial'}</Button>
            <Button size="sm" aria-expanded={showActivity} onClick={() => setShowActivity(!showActivity)}>{showActivity ? 'Ocultar actividad' : 'Ver actividad'}</Button>
          </div>
          {data ? <p className="sx-hint">{data.scheduledTime ? `Horario previsto: ${data.scheduledTime} (Buenos Aires).` : 'La etapa seleccionada está desactivada.'}</p> : null}
          {run.isSuccess ? <p role="status">{run.data === 0 ? 'No se agregaron resultados nuevos.' : `Resultados nuevos guardados: ${run.data}.`}</p> : null}
          {run.isError ? <p role="alert">No se pudo guardar la simulación. Actualice la vista previa y vuelva a intentarlo.</p> : null}
          {phase === 'overdue' ? <p className="sx-hint">La vista previa incluye cuotas que vencieron hace 2, 7 o 12 días.</p> : null}
          {preview.isError ? <EmptyState title="No se pudo cargar la vista previa" role="alert"
            action={<Button onClick={() => void preview.refetch()}>Reintentar</Button>}>Revisá la conexión y probá de nuevo.</EmptyState>
            : !data ? <p role="status">Cargando vista previa…</p> : data.items.length ? (
              <div className="sx-table-scroll"><table className="sx-table" aria-label="Candidatos a recordatorio">
                <thead><tr><th scope="col">Alumno</th><th scope="col">Vencimiento</th>{phase === 'overdue' ? <th scope="col">Días de atraso</th> : null}<th scope="col">Resultado de la simulación</th></tr></thead>
                <tbody>{data.items.map((item) => <tr key={item.studentId}>
                  <td><Link to={`/students/${item.studentId}`}>{item.studentName}</Link></td>
                  <td><time dateTime={item.dueOn}>{formatDate(item.dueOn)}</time></td>
                  {phase === 'overdue' ? <td>{daysBetween(item.dueOn, data.businessDate)}</td> : null}
                  <td><Badge tone={item.deliveryStatus === 'eligible' ? 'success' : 'neutral'}>{deliveryLabels[item.deliveryStatus]}</Badge></td>
                </tr>)}</tbody>
              </table></div>
            ) : <EmptyState title="No hay alumnos para esta etapa" />}
          {data && (page > 1 || data.totalCount > data.pageSize) ? <nav className="sx-pagination" aria-label="Paginación de recordatorios">
            <Button size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Página anterior</Button><span>Página {data.page}</span>
            <Button size="sm" disabled={page * data.pageSize >= data.totalCount} onClick={() => setPage(page + 1)}>Página siguiente</Button>
          </nav> : null}
        </div>
      </section>
      {showHistory ? <section className="sx-card" aria-label="Historial de simulaciones">
        <div className="sx-card-head"><div><h2>Historial de simulaciones</h2><p>Se conserva el primer resultado de cada alumno, etapa y día.</p></div></div>
        <div className="sx-card-body">
          {history.isError ? <p role="alert">No se pudo cargar el historial. <Button size="sm" onClick={() => void history.refetch()}>Reintentar</Button></p>
            : !history.data ? <p role="status">Cargando historial…</p> : !history.data.items.length ? <EmptyState title="No hay resultados en esta página" /> : (
              <div className="sx-table-scroll"><table className="sx-table" aria-label="Resultados guardados">
                <thead><tr><th scope="col">Fecha</th><th scope="col">Hora prevista</th><th scope="col">Alumno</th><th scope="col">Etapa</th><th scope="col">Vencimiento</th><th scope="col">Resultado</th></tr></thead>
                <tbody>{history.data.items.map((item) => <tr key={`${item.businessDate}:${item.phase}:${item.studentId}`}>
                  <td>{formatDate(item.businessDate)}</td><td>{item.scheduledTime ?? '—'}</td><td>{item.studentName}</td><td>{stages.find((stage) => stage.value === item.phase)?.label}</td>
                  <td>{formatDate(item.dueOn)}</td><td>{deliveryLabels[item.deliveryStatus]}</td>
                </tr>)}</tbody>
              </table></div>
            )}
          {history.data && (historyPage > 1 || history.data.totalCount > history.data.pageSize) ? <nav className="sx-pagination" aria-label="Paginación del historial">
            <Button size="sm" disabled={historyPage <= 1} onClick={() => setHistoryPage(historyPage - 1)}>Página anterior</Button><span>Página {history.data.page}</span>
            <Button size="sm" disabled={historyPage * history.data.pageSize >= history.data.totalCount} onClick={() => setHistoryPage(historyPage + 1)}>Página siguiente</Button>
          </nav> : null}
        </div>
      </section> : null}
      {showActivity ? <ReminderActivityPanel /> : null}
    </>
  );
}
