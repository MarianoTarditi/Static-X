import { Button, useToast } from '@/components/ui';
import { saveBlob } from '@/lib/download';
import { formatCount } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { usePeakHoursExport, type PeakHoursReport as Report, type WeekdayHour } from '../api';
import { bucketTotal, formatAverage, share, type ChartBucket, type ChartSeries } from './chart';
import { ReportCard } from './ReportCard';
import { capitalize, toneClass } from './ReportChart';
import styles from './Reports.module.css';

/** ISO weekdays 1 (Monday) to 7 (Sunday). */
const WEEKDAYS = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'];
/** Time bands covering the whole day so every admitted visit lands in one of them. */
const BANDS: Array<{ id: string; name: string; tone: 1 | 2 | 3; from: number; to: number }> = [
  { id: 'morning', name: 'Mañana (hasta las 12 h)', tone: 1, from: 0, to: 12 },
  { id: 'afternoon', name: 'Tarde (12 a 18 h)', tone: 2, from: 12, to: 18 },
  { id: 'night', name: 'Noche (desde las 18 h)', tone: 3, from: 18, to: 24 },
];

const hourRange = (hour: number) => `de ${hour} a ${hour + 1} h`;
const startTime = (hour: number) => `${String(hour).padStart(2, '0')}:00`;
const cellsOf = (report: Report, weekday: number) => report.weekdayHours.filter((cell) => cell.isoWeekday === weekday);

/** Busiest weekday-hour by average, or null when nothing was admitted. */
export function peakCell(cells: WeekdayHour[]): WeekdayHour | null {
  return cells.reduce<WeekdayHour | null>((best, cell) => ((cell.averageAdmittedVisits ?? 0) > (best?.averageAdmittedVisits ?? 0) ? cell : best), null);
}

/** "Horas pico": average admitted visits per weekday split in morning, afternoon and night bands. */
export function PeakHoursReport({ report }: { report: Report }) {
  const toast = useToast();
  const exporter = usePeakHoursExport();
  const buckets: ChartBucket[] = WEEKDAYS.map((day, index) => ({ short: capitalize(day).slice(0, 3), long: day, from: `d${index + 1}`, to: `d${index + 1}` }));
  const series: ChartSeries[] = BANDS.map((band) => ({
    id: band.id, name: band.name, tone: band.tone,
    values: WEEKDAYS.map((_, index) => cellsOf(report, index + 1)
      .filter((cell) => cell.hour >= band.from && cell.hour < band.to)
      .reduce((sum, cell) => sum + (cell.averageAdmittedVisits ?? 0), 0)),
  }));
  const peak = peakCell(report.weekdayHours);

  const download = async () => {
    const { from, to } = report;
    try {
      saveBlob(await exporter.mutateAsync({ from, to }), `resumen-horas-pico-${from}-${to}.xlsx`);
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No se pudo descargar el resumen de horas pico' });
    }
  };

  return (
    <>
    <div className="sx-actions">
      <Button size="sm" icon="sheet" loading={exporter.isPending} onClick={() => void download()}>Descargar resumen en Excel</Button>
    </div>
    <ReportCard title="Horas pico" subtitle="Promedio de ingresos por día de la semana y franja horaria"
      buckets={buckets} series={series} format={formatAverage} short={formatAverage} pieCaption="por semana, en promedio" bucketHeader="Día"
      initialSelected={peak ? peak.isoWeekday - 1 : undefined}
      pieShareText={(pct) => `Ingresos por semana en esta franja, en promedio: ${pct} % del total`}
      empty={{ title: 'No hay ingresos en este período', body: 'Cuando recepción registre ingresos, aparecen acá por día de la semana y franja horaria.', detail: 'Sin ingresos para detallar.' }}
      note={peak ? `${capitalize(WEEKDAYS[peak.isoWeekday - 1]!)} ${hourRange(peak.hour)} es el pico de la semana: ${formatAverage(peak.averageAdmittedVisits ?? 0)} ingresos en promedio.` : null}
      renderDetail={(index, visible) => {
        const cells = cellsOf(report, index + 1);
        const total = bucketTotal(visible, index);
        const dayPeak = peakCell(cells);
        const day = WEEKDAYS[index]!;
        return (
          <>
            <span className="sx-eyebrow">Detalle</span>
            <h4>{capitalize(day)}</h4>
            {cells[0]?.dateCount ? (
              <>
                <div className={styles.big}>{formatAverage(total)}</div>
                <p className={styles.muted}>ingresos por {day} en promedio, sobre {cells[0].dateCount === 1 ? `1 ${day}` : `${cells[0].dateCount} ${day === 'sábado' || day === 'domingo' ? `${day}s` : day}`} del período</p>
              </>
            ) : <p className={styles.muted}>El período no incluye ningún {day}.</p>}
            <ul className={styles.rows}>
              {visible.map((item) => (
                <li key={item.id}>
                  <i className={toneClass('b', item.tone)} /><span>{item.name}</span>
                  <strong>{formatAverage(item.values[index] ?? 0)}</strong><small>{total ? `${share(item.values[index] ?? 0, total)} %` : ''}</small>
                </li>
              ))}
            </ul>
            {dayPeak ? <p className={styles.muted}>Hora pico: {hourRange(dayPeak.hour)}, {formatAverage(dayPeak.averageAdmittedVisits ?? 0)} ingresos en promedio.</p> : null}
            {cells[0]?.dateCount ? (
              <details key={day}>
                <summary>Desglose por hora</summary>
                <table aria-label={`Ingresos por hora: ${day}`}>
                  <thead><tr><th scope="col">Hora</th><th scope="col">Ingresos</th><th scope="col">Promedio</th></tr></thead>
                  <tbody>{cells.map((cell) => (
                    <tr key={cell.hour}>
                      <th scope="row">{startTime(cell.hour)}</th>
                      <td>{formatCount(cell.admittedVisits)}</td>
                      <td>{cell.averageAdmittedVisits === null ? '—' : formatAverage(cell.averageAdmittedVisits)}</td>
                    </tr>
                  ))}</tbody>
                </table>
              </details>
            ) : null}
          </>
        );
      }} />
    </>
  );
}
