import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui';
import { businessToday, monthName, monthShort } from '@/lib/dates';
import { formatCount, formatDate } from '@/lib/format';
import type { MovementsReport as Report } from '../api';
import { share, signedCount, type ChartBucket, type ChartSeries } from './chart';
import { ReportCard } from './ReportCard';
import { capitalize, toneClass } from './ReportChart';
import styles from './Reports.module.css';

/** Business date on which movement recording started, or null without coverage. */
export const recordingStartDate = (recordingStartedAt: string | null) => (recordingStartedAt ? businessToday(new Date(recordingStartedAt)) : null);

/** "Altas y bajas de alumnos": grouped monthly registrations, reactivations and deactivations with the net change. */
export function MovementsReport({ report }: { report: Report }) {
  const navigate = useNavigate();
  const buckets: ChartBucket[] = report.months.map((month) => ({
    short: monthShort(month.from), long: `${monthName(month.from)} de ${month.from.slice(0, 4)}`, from: month.from, to: month.to,
  }));
  const series: ChartSeries[] = [
    { id: 'registrations', name: 'Altas', tone: 1, values: report.months.map((month) => month.registrations) },
    { id: 'reactivations', name: 'Reactivaciones', tone: 2, values: report.months.map((month) => month.reactivations) },
    { id: 'deactivations', name: 'Bajas', tone: 3, values: report.months.map((month) => month.deactivations) },
  ];
  const started = recordingStartDate(report.recordingStartedAt);
  const empty = started
    ? { title: 'No hubo altas ni bajas en este período', body: 'Cuando des de alta, des de baja o reactives fichas, aparecen acá por mes.' }
    : { title: 'Todavía no hay historial de altas y bajas', body: 'Los movimientos se cuentan desde que se activa su registro; las fichas anteriores no se cuentan.' };

  return (
    <ReportCard title="Altas y bajas de alumnos" subtitle="Fichas nuevas, reactivadas y dadas de baja, por mes"
      buckets={buckets} series={series} stacked={false} format={formatCount} short={formatCount} integer pieCaption="movimientos"
      pieShareText={(pct) => `Total del período, ${pct} % de los movimientos`}
      empty={{ ...empty, detail: 'Sin movimientos para detallar.' }}
      note={started && started > report.from ? `El registro de altas y bajas empieza el ${formatDate(started)}: antes no hay movimientos contados.` : null}
      renderDetail={(index, visible) => {
        const bucket = buckets[index]!;
        const month = report.months[index]!;
        const monthTotal = month.registrations + month.reactivations + month.deactivations;
        return (
          <>
            <span className="sx-eyebrow">Detalle</span>
            <h4>{capitalize(bucket.long)}</h4>
            <div className={styles.big}>{signedCount(month.netActiveChange)}</div>
            <p className={styles.muted}>alumnos netos en el mes, del {formatDate(bucket.from)} al {formatDate(bucket.to)}</p>
            <ul className={styles.rows}>
              {visible.map((item) => (
                <li key={item.id}>
                  <i className={toneClass('b', item.tone)} /><span>{item.name}</span>
                  <strong>{formatCount(item.values[index] ?? 0)}</strong><small>{monthTotal ? `${share(item.values[index] ?? 0, monthTotal)} %` : ''}</small>
                </li>
              ))}
            </ul>
            {month.deactivations > 0 ? <Button size="sm" onClick={() => navigate('/students?estado=inactivas')}>Ver alumnos inactivos</Button> : null}
          </>
        );
      }} />
  );
}
