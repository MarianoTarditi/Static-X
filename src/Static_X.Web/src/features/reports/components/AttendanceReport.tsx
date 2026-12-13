import { useNavigate } from 'react-router-dom';
import { Button, useToast } from '@/components/ui';
import { monthName, monthShort } from '@/lib/dates';
import { saveBlob } from '@/lib/download';
import { formatCount, formatDate } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { useAttendanceExport, type AttendanceReport as Report } from '../api';
import { bucketTotal, percentChange, seriesTotal, share, type ChartBucket, type ChartSeries } from './chart';
import { ReportCard } from './ReportCard';
import { capitalize, toneClass } from './ReportChart';
import styles from './Reports.module.css';

const OTHER_ID = 'other';

/**
 * Monthly series by activity: up to four named activities, or the three busiest plus "Otras clases" so colors stay
 * within chart-1..3 and chart-other.
 */
export function attendanceSeries(months: Report[]): ChartSeries[] {
  const totals = new Map<string, number>();
  months.forEach((month) => month.activities.forEach((item) => totals.set(item.activity, (totals.get(item.activity) ?? 0) + item.presentCount)));
  const ranked = [...totals.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0], 'es-AR')).map(([name]) => name);
  if (!ranked.length) return [{ id: OTHER_ID, name: 'Asistencias', tone: 1, values: months.map(() => 0) }];
  const named = ranked.length <= 4 ? ranked : ranked.slice(0, 3);
  const series: ChartSeries[] = named.map((name, index) => ({
    id: `activity:${name}`, name, tone: (index + 1) as 1 | 2 | 3 | 4,
    values: months.map((month) => month.activities.find((item) => item.activity === name)?.presentCount ?? 0),
  }));
  if (ranked.length > 4) {
    series.push({
      id: OTHER_ID, name: 'Otras clases', tone: 4,
      values: months.map((month) => month.totalPresent - month.activities.filter((item) => named.includes(item.activity)).reduce((sum, item) => sum + item.presentCount, 0)),
    });
  }
  return series;
}

/** "Asistencias por actividad": present marks per month and class name, with a drill-down to that month's agenda. */
export function AttendanceReport({ months }: { months: Report[] }) {
  const navigate = useNavigate();
  const toast = useToast();
  const exporter = useAttendanceExport();
  const buckets: ChartBucket[] = months.map((month) => ({
    short: monthShort(month.from), long: `${monthName(month.from)} de ${month.from.slice(0, 4)}`, from: month.from, to: month.to,
  }));
  const series = attendanceSeries(months);
  const total = series.reduce((sum, item) => sum + seriesTotal(item), 0);
  const leader = series.filter((item) => item.id !== OTHER_ID).sort((a, b) => seriesTotal(b) - seriesTotal(a))[0];

  const download = async () => {
    const from = months[0]?.from;
    const to = months.at(-1)?.to;
    if (!from || !to) return;
    try {
      saveBlob(await exporter.mutateAsync({ from, to }), `resumen-asistencias-${from}-${to}.xlsx`);
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No se pudo descargar el resumen de asistencias' });
    }
  };

  return (
    <>
    <div className="sx-actions">
      <Button size="sm" icon="sheet" loading={exporter.isPending} onClick={() => void download()}>Descargar resumen en Excel</Button>
    </div>
    <ReportCard title="Asistencias por actividad" subtitle="Presentes marcados en clases, por mes y actividad"
      buckets={buckets} series={series} format={formatCount} short={formatCount} integer pieCaption="asistencias"
      pieShareText={(pct) => `Asistencias del período, ${pct} % del total`}
      empty={{ title: 'No hay asistencias en este período', body: 'Cuando se marquen presentes en las clases, aparecen acá por mes y por actividad.', detail: 'Sin asistencias para detallar.' }}
      note={leader && total > 0 ? `${leader.name} es la actividad con más asistencias: ${share(seriesTotal(leader), total)} % del período.` : null}
      renderDetail={(index, visible) => {
        const bucket = buckets[index]!;
        const monthTotal = bucketTotal(visible, index);
        const change = index > 0 ? percentChange(monthTotal, bucketTotal(visible, index - 1)) : null;
        return (
          <>
            <span className="sx-eyebrow">Detalle</span>
            <h4>{capitalize(bucket.long)}</h4>
            <div className={styles.big}>{formatCount(monthTotal)}</div>
            {change ? <p className={`${styles.delta} ${change.up ? styles.up : styles.dn}`}>{change.text} vs. {monthName(buckets[index - 1]!.from)}</p> : null}
            <p className={styles.muted}>Del {formatDate(bucket.from)} al {formatDate(bucket.to)}</p>
            <ul className={styles.rows}>
              {visible.map((item) => (
                <li key={item.id}>
                  <i className={toneClass('b', item.tone)} /><span>{item.name}</span>
                  <strong>{formatCount(item.values[index] ?? 0)}</strong><small>{monthTotal ? `${share(item.values[index] ?? 0, monthTotal)} %` : ''}</small>
                </li>
              ))}
            </ul>
            <details key={bucket.from}>
              <summary>Desglose completo del mes</summary>
              {months[index]!.activities.length ? (
                <ul className={styles.rows}>
                  {months[index]!.activities.map((item) => (
                    <li key={item.activity}><span>{item.activity}</span><strong>{formatCount(item.presentCount)}</strong></li>
                  ))}
                </ul>
              ) : <p>No hay asistencias registradas en este mes.</p>}
            </details>
            <Button size="sm" onClick={() => navigate(`/clases?semana=${bucket.from}`)}>Abrir agenda en la semana del {formatDate(bucket.from)}</Button>
          </>
        );
      }} />
    </>
  );
}
