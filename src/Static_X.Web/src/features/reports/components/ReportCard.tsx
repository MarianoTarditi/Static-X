import { useState, type ReactNode } from 'react';
import { EmptyState, Icon } from '@/components/ui';
import { formatMoney } from '@/lib/format';
import { ReportChart, toneClass } from './ReportChart';
import { seriesTotal, share, shortMoney, type ChartBucket, type ChartSeries, type ChartType } from './chart';
import styles from './Reports.module.css';

const TYPES: Array<{ id: ChartType; label: string }> = [
  { id: 'bar', label: 'Barras' }, { id: 'line', label: 'Líneas' }, { id: 'pie', label: 'Torta' }, { id: 'table', label: 'Tabla' },
];

export interface ReportCardProps {
  title: string;
  subtitle: string;
  buckets: ChartBucket[];
  /** Every series in legend order; the legend hides and shows them. */
  series: ChartSeries[];
  stacked?: boolean;
  format?: (value: number) => string;
  short?: (value: number) => string;
  pieCaption?: string;
  bucketHeader?: string;
  integer?: boolean;
  /** Pie detail line under a slice's total, e.g. "Total del período, 40 % de lo cobrado". */
  pieShareText: (percent: number) => string;
  /** Detail panel content for the selected bucket and the visible series. */
  renderDetail: (index: number, visible: ChartSeries[]) => ReactNode;
  /** Initially selected bucket; defaults to the last one. */
  initialSelected?: number;
  note?: ReactNode;
  /** Shown instead of the plot when every value is zero. */
  empty: { title: string; body: string; detail: string };
}

/**
 * ReportsScreen report shell: chart type switch, toggleable legend, plot, insight note and the detail panel for the
 * selected bucket (or the selected slice's evolution in the donut view).
 */
export function ReportCard({
  title, subtitle, buckets, series: all, stacked = true, format = formatMoney, short = shortMoney, pieCaption, bucketHeader, integer,
  pieShareText, renderDetail, initialSelected, note, empty,
}: ReportCardProps) {
  const [type, setType] = useState<ChartType>('bar');
  const [hidden, setHidden] = useState<Set<string>>(new Set());
  const [selectedRaw, setSelected] = useState<number | null>(initialSelected ?? null);
  const [selectedSeries, setSelectedSeries] = useState<string | null>(null);
  const series = all.filter((item) => !hidden.has(item.id));
  const selected = selectedRaw !== null && selectedRaw < buckets.length ? selectedRaw : buckets.length - 1;
  const total = all.reduce((sum, item) => sum + seriesTotal(item), 0);

  const toggle = (id: string) => {
    setHidden((current) => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id);
      else if (all.length - next.size > 1) next.add(id);
      return next;
    });
  };

  let detail: ReactNode = null;
  if (type === 'pie') {
    const active = series.find((item) => item.id === selectedSeries) ?? series[0];
    if (active) {
      const activeTotal = seriesTotal(active);
      const max = Math.max(1, ...active.values);
      const visibleTotal = series.reduce((sum, item) => sum + seriesTotal(item), 0);
      detail = (
        <>
          <span className="sx-eyebrow">Detalle</span>
          <h4>{active.name}</h4>
          <div className={styles.big}>{format(activeTotal)}</div>
          <p className={styles.muted}>{pieShareText(share(activeTotal, visibleTotal))}</p>
          <ul className={styles.mini}>
            {active.values.map((value, index) => (
              <li key={buckets[index]?.from ?? index}>
                <span>{buckets[index]?.short}</span>
                <span className={styles.mb}><i className={toneClass('b', active.tone)} style={{ width: `${(value / max) * 100}%` }} /></span>
                <strong>{short(value)}</strong>
              </li>
            ))}
          </ul>
          <p className={styles.hint}>Tocá otra porción para ver su detalle.</p>
        </>
      );
    }
  } else if (buckets[selected]) {
    detail = (
      <>
        {renderDetail(selected, series)}
        <p className={styles.hint}>Tocá otra barra para cambiar el detalle.</p>
      </>
    );
  }

  return (
    <div className={`sx-card ${styles.rep}`}>
      <div className={styles.main}>
        <div className={styles.rh}>
          <div><h3>{title}</h3><p>{subtitle}</p></div>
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
        {total === 0 ? (
          <div className={styles.empty}>
            <EmptyState title={empty.title}>{empty.body}</EmptyState>
          </div>
        ) : (
          <ReportChart type={type} buckets={buckets} series={series} selected={selected} selectedSeries={selectedSeries}
            onSelect={setSelected} onSelectSeries={setSelectedSeries} title={title} stacked={stacked} format={format} short={short}
            pieCaption={pieCaption} bucketHeader={bucketHeader} integer={integer} />
        )}
        {note && total > 0 ? <p className={styles.note}><Icon name="infoCircle" /><span>{note}</span></p> : null}
      </div>
      <aside className={styles.detail} aria-live="polite" aria-label="Detalle">{total > 0 ? detail : <p className={styles.muted}>{empty.detail}</p>}</aside>
    </div>
  );
}
