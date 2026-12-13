import { Button, useToast } from '@/components/ui';
import { saveBlob } from '@/lib/download';
import { formatCount, formatDate, formatPercent } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { useRetentionExport, type RetentionReport } from '../api';
import { formatPoints } from './chart';

export function RetentionComparison({ report }: { report: RetentionReport }) {
  const toast = useToast();
  const exporter = useRetentionExport();
  const periods = [report.current, report.previous];
  const download = async () => {
    const { from, to } = report.current;
    try {
      saveBlob(await exporter.mutateAsync({ from, to }), `resumen-retencion-${from}-${to}.xlsx`);
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No se pudo descargar el comparativo de retención' });
    }
  };

  return (
    <details className="sx-card">
      <summary>Ver comparativo de retención</summary>
      <div className="sx-table-scroll">
        <table className="sx-table" aria-label="Comparativo de retención">
          <thead><tr><th scope="col">Indicador</th><th scope="col">Período seleccionado</th><th scope="col">Período anterior</th></tr></thead>
          <tbody>
            <tr><th scope="row">Fechas evaluadas</th>{periods.map(({ from, to }) => <td key={from}>{formatDate(from)} al {formatDate(to)}</td>)}</tr>
            <tr><th scope="row">Activos al inicio</th>{periods.map((period) => <td key={period.from}>{period.openingActive === null ? '—' : formatCount(period.openingActive)}</td>)}</tr>
            <tr><th scope="row">Activos al cierre del grupo inicial</th>{periods.map((period) => <td key={period.from}>{period.retainedActive === null ? '—' : formatCount(period.retainedActive)}</td>)}</tr>
            <tr><th scope="row">Retención</th>{periods.map((period) => <td key={period.from}>{period.retentionPercent !== null ? formatPercent(period.retentionPercent)
              : period.openingActive === 0 ? 'Sin alumnos activos al inicio' : 'Sin historial suficiente'}</td>)}</tr>
          </tbody>
        </table>
      </div>
      {report.changePercentagePoints !== null ? <p>Variación: {formatPoints(report.changePercentagePoints)}.</p> : null}
      <div className="sx-actions">
        <Button size="sm" icon="sheet" loading={exporter.isPending} onClick={() => void download()}>Descargar retención en Excel</Button>
      </div>
    </details>
  );
}
