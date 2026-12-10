import { useId, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useCurrentGymName } from '@/features/memberships/api';
import { Button, EmptyState, Icon, MetricCard, Skeleton } from '@/components/ui';
import { businessToday, daysBetween, isIsoDate, monthName, monthShort, monthStart } from '@/lib/dates';
import { formatCount, formatDate, formatMoney, formatPercent, formatTime } from '@/lib/format';
import { errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useCollectionsReport, type CollectionsReport } from '@/features/payments/api';
import { PaymentMethod, methodLabel, type PaymentMethod as Method } from '@/features/payments/fees';
import { CollectionsChart, toneClass } from '../components/CollectionsChart';
import { bucketTotal, seriesTotal, share, shortMoney, type ChartBucket, type ChartSeries, type ChartType } from '../components/chart';
import styles from '../components/Reports.module.css';

const MONTH_OPTIONS = [3, 6, 12] as const;
type Months = (typeof MONTH_OPTIONS)[number];
const MAX_DAYS = 366;
/** Series order and tones from the ReportsScreen "Ingresos por medio de pago" report. */
const SERIES: Array<{ method: Method; tone: 1 | 2 | 3 }> = [
  { method: PaymentMethod.Transfer, tone: 1 }, { method: PaymentMethod.Cash, tone: 2 }, { method: PaymentMethod.Card, tone: 3 },
];
const TYPES: Array<{ id: ChartType; label: string }> = [
  { id: 'bar', label: 'Barras' }, { id: 'line', label: 'Líneas' }, { id: 'pie', label: 'Torta' }, { id: 'table', label: 'Tabla' },
];
const capitalize = (text: string) => text.charAt(0).toLocaleUpperCase('es-AR') + text.slice(1);

/** Signed percent change: "+6,2 %" / "−3,0 %", or null without a base. */
function percentChange(current: number, previous: number): { text: string; up: boolean } | null {
  if (previous <= 0) return null;
  const change = ((current - previous) / previous) * 100;
  return { text: `${change >= 0 ? '+' : ''}${formatPercent(change)}`, up: change >= 0 };
}

interface Period { from: string; to: string; months: Months | null }

/** Reads ?meses= (3, 6 or 12; default 6) or a valid custom ?desde=&hasta= range of at most 366 days. */
function periodFromParams(params: URLSearchParams, today: string): Period {
  const from = params.get('desde');
  const to = params.get('hasta');
  if (isIsoDate(from) && isIsoDate(to) && from <= to && daysBetween(from, to) < MAX_DAYS) return { from, to, months: null };
  const months = Number(params.get('meses'));
  const count: Months = (MONTH_OPTIONS as readonly number[]).includes(months) ? months as Months : 6;
  return { from: monthStart(today, -(count - 1)), to: today, months: count };
}

/** Builds the chart buckets and per-method series from the report's monthly buckets. */
function chartData(report: CollectionsReport) {
  const buckets: ChartBucket[] = report.months.map((month) => ({
    short: monthShort(month.from), long: `${monthName(month.from)} de ${month.from.slice(0, 4)}`, from: month.from, to: month.to,
  }));
  const series: ChartSeries[] = SERIES.map(({ method, tone }) => ({
    id: String(method), name: methodLabel(method), tone,
    values: report.months.map((month) => month.methods.find((item) => item.method === method)?.validCents ?? 0),
  }));
  return { buckets, series };
}

/** Sum of every visible series over the whole period. */
const bucketTotalAll = (series: ChartSeries[]) => series.reduce((sum, item) => sum + seriesTotal(item), 0);

/** Custom range form ("Elegir fechas"): inclusive dates, at most 366 days. */
function CustomRange({ initial, onApply, onCancel }: { initial: Period; onApply: (from: string, to: string) => void; onCancel: () => void }) {
  const id = useId();
  const [from, setFrom] = useState(initial.from);
  const [to, setTo] = useState(initial.to);
  const valid = isIsoDate(from) && isIsoDate(to) && from <= to;
  const tooLong = valid && daysBetween(from, to) >= MAX_DAYS;
  const error = !valid ? 'Elegí una fecha de inicio igual o anterior a la de fin.' : tooLong ? 'El período puede tener hasta 366 días.' : null;
  return (
    <form className={styles.custom} onSubmit={(event) => { event.preventDefault(); if (!error) onApply(from, to); }}>
      <div><label className="sx-label" htmlFor={`${id}-from`}>Desde</label>
        <input id={`${id}-from`} className="sx-input" type="date" value={from} aria-describedby={`${id}-error`} onChange={(event) => setFrom(event.target.value)} /></div>
      <div><label className="sx-label" htmlFor={`${id}-to`}>Hasta</label>
        <input id={`${id}-to`} className="sx-input" type="date" value={to} aria-describedby={`${id}-error`} onChange={(event) => setTo(event.target.value)} /></div>
      <Button type="submit" variant="primary" disabled={Boolean(error)}>Aplicar</Button>
      <Button variant="ghost" onClick={onCancel}>Cancelar</Button>
      <p id={`${id}-error`} className={error ? 'sx-error-text' : 'visually-hidden'} role={error ? 'alert' : undefined}>{error ?? ''}</p>
    </form>
  );
}

/** "Ingresos por medio de pago": chart type switch, toggleable legend, plot, insight and the selected-month detail. */
function IncomeReport({ report }: { report: CollectionsReport }) {
  const navigate = useNavigate();
  const [type, setType] = useState<ChartType>('bar');
  const [hidden, setHidden] = useState<Set<string>>(new Set());
  const [selectedRaw, setSelected] = useState<number | null>(null);
  const [selectedSeries, setSelectedSeries] = useState<string | null>(null);
  const { buckets, series: all } = chartData(report);
  const series = all.filter((item) => !hidden.has(item.id));
  const selected = selectedRaw !== null && selectedRaw < buckets.length ? selectedRaw : buckets.length - 1;
  const periodTotal = all.reduce((sum, item) => sum + seriesTotal(item), 0);
  const leader = [...all].sort((a, b) => seriesTotal(b) - seriesTotal(a))[0];

  const toggle = (id: string) => {
    setHidden((current) => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id);
      else if (all.length - next.size > 1) next.add(id);
      return next;
    });
  };

  let detail;
  if (type === 'pie') {
    const active = series.find((item) => item.id === selectedSeries) ?? series[0];
    if (active) {
      const total = seriesTotal(active);
      const max = Math.max(1, ...active.values);
      detail = (
        <>
          <span className="sx-eyebrow">Detalle</span>
          <h4>{active.name}</h4>
          <div className={styles.big}>{formatMoney(total)}</div>
          <p className={styles.muted}>Total del período, {share(total, bucketTotalAll(series))} % de lo cobrado</p>
          <ul className={styles.mini}>
            {active.values.map((value, index) => (
              <li key={buckets[index]?.from ?? index}>
                <span>{buckets[index]?.short}</span>
                <span className={styles.mb}><i className={toneClass('b', active.tone)} style={{ width: `${(value / max) * 100}%` }} /></span>
                <strong>{shortMoney(value)}</strong>
              </li>
            ))}
          </ul>
          <p className={styles.hint}>Tocá otra porción para ver su detalle.</p>
        </>
      );
    }
  } else if (buckets[selected]) {
    const bucket = buckets[selected];
    const total = bucketTotal(series, selected);
    const previous = selected > 0 ? bucketTotal(series, selected - 1) : null;
    const change = previous !== null ? percentChange(total, previous) : null;
    detail = (
      <>
        <span className="sx-eyebrow">Detalle</span>
        <h4>{capitalize(bucket.long)}</h4>
        <div className={styles.big}>{formatMoney(total)}</div>
        {change ? <p className={`${styles.delta} ${change.up ? styles.up : styles.dn}`}>{change.text} vs. {monthName(buckets[selected - 1]!.from)}</p> : null}
        <p className={styles.muted}>Del {formatDate(bucket.from)} al {formatDate(bucket.to)}</p>
        <ul className={styles.rows}>
          {series.map((item) => (
            <li key={item.id}>
              <i className={toneClass('b', item.tone)} /><span>{item.name}</span>
              <strong>{formatMoney(item.values[selected] ?? 0)}</strong><small>{total ? `${share(item.values[selected] ?? 0, total)} %` : ''}</small>
            </li>
          ))}
        </ul>
        <Button size="sm" onClick={() => navigate(`/payments?desde=${bucket.from}&hasta=${bucket.to}`)}>Ver los pagos de {monthName(bucket.from)}</Button>
        <p className={styles.hint}>Tocá otra barra o mes para cambiar el detalle.</p>
      </>
    );
  }

  return (
    <div className={`sx-card ${styles.rep}`}>
      <div className={styles.main}>
        <div className={styles.rh}>
          <div><h3>Ingresos por medio de pago</h3><p>Cuotas cobradas por mes según la fecha de pago, en pesos, sin anulados</p></div>
          <div className="sx-segmented" role="group" aria-label="Tipo de gráfico">
            {TYPES.map((option) => (
              <button key={option.id} type="button" className={option.id === type ? 'is-active' : undefined} aria-pressed={option.id === type}
                onClick={() => setType(option.id)}>{option.label}</button>
            ))}
          </div>
        </div>
        <div className={styles.lgrow} role="group" aria-label="Series">
          {all.map((item) => {
            const on = !hidden.has(item.id);
            return (
              <button key={item.id} type="button" className={on ? styles.lg : `${styles.lg} ${styles.off}`} aria-pressed={on} onClick={() => toggle(item.id)}>
                <i className={`${toneClass('b', item.tone)}${type === 'line' ? ` ${styles.ln2}` : ''}`} />{item.name}
              </button>
            );
          })}
        </div>
        {periodTotal === 0 ? (
          <div className={styles.empty}>
            <EmptyState title="No hay cobros en este período">Cuando registres pagos con fecha dentro del período, aparecen acá por mes y por medio.</EmptyState>
          </div>
        ) : (
          <CollectionsChart type={type} buckets={buckets} series={series} selected={selected} selectedSeries={selectedSeries}
            onSelect={setSelected} onSelectSeries={setSelectedSeries} title="Ingresos por medio de pago" />
        )}
        {leader && periodTotal > 0 ? (
          <p className={styles.note}><Icon name="infoCircle" />
            <span>{leader.name} es el medio más usado: {share(seriesTotal(leader), periodTotal)} % de lo cobrado en el período.</span></p>
        ) : null}
      </div>
      <aside className={styles.detail} aria-live="polite" aria-label="Detalle">{periodTotal > 0 ? detail : <p className={styles.muted}>Sin cobros para detallar.</p>}</aside>
    </div>
  );
}

/**
 * Reportes (GymAdmin): collections by payment method from GET /api/payments/collections/report, with the period
 * selector, the comparison against the equal-length previous period and the interactive monthly chart.
 */
export function ReportsScreen() {
  usePageTitle('Reportes');
  const gymName = useCurrentGymName();
  const [params, setParams] = useSearchParams();
  const today = businessToday();
  const period = periodFromParams(params, today);
  const [customOpen, setCustomOpen] = useState(false);
  const report = useCollectionsReport(period.from, period.to);
  const data = report.data;
  const periodText = period.months ? `los últimos ${period.months} meses` : `del ${formatDate(period.from)} al ${formatDate(period.to)}`;

  const choose = (changes: Record<string, string | null>) => {
    setParams((current) => {
      const next = new URLSearchParams(current);
      Object.entries(changes).forEach(([key, value]) => { if (value === null) next.delete(key); else next.set(key, value); });
      return next;
    }, { replace: true });
  };

  const change = data ? percentChange(data.current.validCents, data.previous.validCents) : null;
  const countChange = data ? percentChange(data.current.validCount, data.previous.validCount) : null;
  const updated = report.dataUpdatedAt ? new Date(report.dataUpdatedAt) : null;

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Reportes</h1><p>Cómo vienen los cobros de {gymName ?? 'tu gimnasio'}.</p></div>
      </div>

      <div className={styles.filters}>
        <span className="sx-label">Período</span>
        <div className="sx-segmented" role="group" aria-label="Período">
          {MONTH_OPTIONS.map((months) => (
            <button key={months} type="button" className={period.months === months ? 'is-active' : undefined} aria-pressed={period.months === months}
              onClick={() => { setCustomOpen(false); choose({ meses: months === 6 ? null : String(months), desde: null, hasta: null }); }}>{months} meses</button>
          ))}
        </div>
        <button type="button" className="sx-filter-chip" aria-expanded={customOpen} aria-pressed={period.months === null}
          onClick={() => setCustomOpen((open) => !open)}>
          <Icon name="calendar" />{period.months === null ? `Del ${formatDate(period.from, { short: true })} al ${formatDate(period.to, { short: true })}` : 'Elegir fechas'}<Icon name="chevronDown" />
        </button>
        {updated ? <span className="sx-meta">Datos al {formatDate(updated)}, {formatTime(updated)}</span> : null}
      </div>
      {customOpen ? (
        <CustomRange initial={period} onCancel={() => setCustomOpen(false)}
          onApply={(from, to) => { setCustomOpen(false); choose({ meses: null, desde: from, hasta: to }); }} />
      ) : null}

      <section className={styles.g3} aria-label="Resumen del período">
        <MetricCard brand icon="cash" label={`Cobrado en ${periodText}`} value={data ? shortMoney(data.current.validCents) : <Skeleton width={120} height={28} />}
          context={data ? <small>{change ? `${change.text} vs. ${period.months ? `los ${period.months} meses anteriores` : 'el período anterior'}` : 'Sin cobros en el período anterior para comparar'}</small> : undefined} />
        <MetricCard icon="receipt" label="Pagos cobrados" value={data ? formatCount(data.current.validCount) : <Skeleton width={80} height={28} />}
          delta={countChange ? (countChange.up ? 'up' : 'down') : undefined}
          context={data ? <small>{countChange ? `${countChange.text} vs. el período anterior` : `${formatCount(data.previous.validCount)} en el período anterior`}</small> : undefined} />
        <MetricCard icon="ban" label="Pagos anulados" value={data ? formatCount(data.current.voidCount) : <Skeleton width={80} height={28} />}
          context={data ? <small>{data.current.voidCount ? `${formatMoney(data.current.voidCents)}, fuera de lo cobrado` : 'Ninguno en el período'}</small> : undefined} />
      </section>
      {data ? <p className="sx-meta">Se compara con el período anterior de igual duración: del {formatDate(data.previous.from)} al {formatDate(data.previous.to)}.</p> : null}

      {report.isError && !data ? (
        <div className="sx-card">
          <EmptyState title="No pudimos cargar el reporte" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => void report.refetch()}>Probar de nuevo</Button>}>
            {errorMessage(report.error)}
          </EmptyState>
        </div>
      ) : data ? (
        <IncomeReport key={`${period.from}|${period.to}`} report={data} />
      ) : (
        <div className="sx-card" aria-busy="true"><div className={styles.main}><Skeleton width="40%" height={20} /><Skeleton width="100%" height={280} /></div></div>
      )}
    </>
  );
}
