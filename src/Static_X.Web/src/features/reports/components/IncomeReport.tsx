import { Link, useNavigate } from 'react-router-dom';
import { Button, useToast } from '@/components/ui';
import { monthName, monthShort } from '@/lib/dates';
import { saveBlob } from '@/lib/download';
import { isAbort } from '@/lib/http';
import { formatDate, formatMoney } from '@/lib/format';
import { useCollectionsExport, type CollectionsReport } from '@/features/payments/api';
import { PaymentMethod, methodLabel, type PaymentMethod as Method } from '@/features/payments/fees';
import { bucketTotal, percentChange, seriesTotal, share, type ChartBucket, type ChartSeries } from './chart';
import { ReportCard } from './ReportCard';
import { capitalize, toneClass } from './ReportChart';
import styles from './Reports.module.css';

/** Series order and tones from the ReportsScreen "Ingresos por medio de pago" report. */
const SERIES: Array<{ method: Method; tone: 1 | 2 | 3 }> = [
  { method: PaymentMethod.Transfer, tone: 1 }, { method: PaymentMethod.Cash, tone: 2 }, { method: PaymentMethod.Card, tone: 3 },
];
const METHOD_FILTER: Record<string, string> = {
  [PaymentMethod.Cash]: 'cash', [PaymentMethod.Transfer]: 'transfer', [PaymentMethod.Card]: 'card',
};

function paymentsPath(bucket: ChartBucket, methodId?: string) {
  const params = new URLSearchParams({ desde: bucket.from, hasta: bucket.to });
  if (methodId) params.set('medio', METHOD_FILTER[methodId]!);
  return `/payments?${params}`;
}

/** Builds the chart buckets and per-method series from the report's monthly buckets. */
function chartData(report: CollectionsReport) {
  const buckets: ChartBucket[] = report.months.map((month) => ({
    short: monthShort(month.from), long: `${monthName(month.from)} de ${month.from.slice(0, 4)}`, from: month.from, to: month.to,
  }));
  // Card is retired: it only appears when the period still holds historical card payments.
  const hasHistoricalCard = report.months.some((month) => month.methods.some((item) => item.method === PaymentMethod.Card && item.validCents > 0));
  const series: ChartSeries[] = SERIES.filter(({ method }) => method !== PaymentMethod.Card || hasHistoricalCard).map(({ method, tone }) => ({
    id: String(method), name: methodLabel(method), tone,
    values: report.months.map((month) => month.methods.find((item) => item.method === method)?.validCents ?? 0),
  }));
  return { buckets, series };
}

/** "Ingresos por medio de pago": monthly collected cents per method, with a drill-down to the month's payments. */
export function IncomeReport({ report }: { report: CollectionsReport }) {
  const navigate = useNavigate();
  const toast = useToast();
  const exporter = useCollectionsExport();
  const { buckets, series } = chartData(report);
  const periodTotal = series.reduce((sum, item) => sum + seriesTotal(item), 0);
  const leader = [...series].sort((a, b) => seriesTotal(b) - seriesTotal(a))[0];

  const download = async () => {
    try {
      const { from, to } = report.current;
      const file = await exporter.mutateAsync({ from, to });
      saveBlob(file, `resumen-ingresos-${from}-${to}.xlsx`);
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos descargar el resumen de ingresos' });
    }
  };

  return (
    <>
    <div className="sx-actions">
      <Button size="sm" icon="sheet" loading={exporter.isPending} onClick={() => void download()}>Descargar resumen en Excel</Button>
    </div>
    <ReportCard title="Ingresos por medio de pago" subtitle="Cuotas cobradas por mes según la fecha de pago, en pesos, sin anulados"
      buckets={buckets} series={series} pieShareText={(pct) => `Total del período, ${pct} % de lo cobrado`}
      empty={{ title: 'No hay cobros en este período', body: 'Cuando registres pagos con fecha dentro del período, aparecen acá por mes y por medio.', detail: 'Sin cobros para detallar.' }}
      note={leader && periodTotal > 0 ? `${leader.name} es el medio más usado: ${share(seriesTotal(leader), periodTotal)} % de lo cobrado en el período.` : null}
      renderDetail={(index, visible) => {
        const bucket = buckets[index]!;
        const total = bucketTotal(visible, index);
        const change = index > 0 ? percentChange(total, bucketTotal(visible, index - 1)) : null;
        return (
          <>
            <span className="sx-eyebrow">Detalle</span>
            <h4>{capitalize(bucket.long)}</h4>
            <div className={styles.big}>{formatMoney(total)}</div>
            {change ? <p className={`${styles.delta} ${change.up ? styles.up : styles.dn}`}>{change.text} vs. {monthName(buckets[index - 1]!.from)}</p> : null}
            <p className={styles.muted}>Del {formatDate(bucket.from)} al {formatDate(bucket.to)}</p>
            <ul className={styles.rows}>
              {visible.map((item) => (
                <li key={item.id}>
                  <i className={toneClass('b', item.tone)} /><Link className="sx-link" to={paymentsPath(bucket, item.id)}>{item.name}</Link>
                  <strong>{formatMoney(item.values[index] ?? 0)}</strong><small>{total ? `${share(item.values[index] ?? 0, total)} %` : ''}</small>
                </li>
              ))}
            </ul>
            {visible.length === 1 || visible.length === SERIES.length ? (
              <Button size="sm" onClick={() => navigate(paymentsPath(bucket, visible.length === 1 ? visible[0]?.id : undefined))}>
                Ver los pagos de {monthName(bucket.from)}
              </Button>
            ) : null}
          </>
        );
      }} />
    </>
  );
}
