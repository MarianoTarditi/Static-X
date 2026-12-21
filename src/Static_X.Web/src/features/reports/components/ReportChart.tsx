import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { formatMoney } from '@/lib/format';
import { barPath, bucketTotal, niceMax, seriesTotal, share, shortMoney, slicePath, type ChartBucket, type ChartSeries, type ChartType } from './chart';
import styles from './Reports.module.css';
import dt from '@/components/ui/DataTable.module.css';

const HEIGHT = 320;

interface Tip { x: number; y: number; title: string; rows: Array<{ tone: number; name: string; value: string }>; left?: boolean }

/** CSS module class for a series tone: fill (bars, slices, points), stroke (lines) or background (keys). */
export const toneClass = (kind: 'f' | 's' | 'b', tone: number) => styles[`${kind}${tone}`] ?? '';

/** Capitalizes the first letter of a bucket label for headings and table rows. */
export const capitalize = (text: string) => text.charAt(0).toLocaleUpperCase('es-AR') + text.slice(1);

/** Tracks an element's content width; falls back to a desktop width where ResizeObserver is unavailable. */
function useWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [width, setWidth] = useState(640);
  useEffect(() => {
    const node = ref.current;
    if (!node || typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(([entry]) => { if (entry && entry.contentRect.width > 0) setWidth(Math.round(entry.contentRect.width)); });
    observer.observe(node);
    return () => observer.disconnect();
  }, []);
  return { ref, width };
}

const activate = (handler: () => void) => (event: KeyboardEvent) => {
  if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); handler(); }
};

export interface ReportChartProps {
  type: ChartType;
  buckets: ChartBucket[];
  /** Visible series only, in legend order. */
  series: ChartSeries[];
  selected: number;
  selectedSeries: string | null;
  onSelect: (index: number) => void;
  onSelectSeries: (id: string) => void;
  title: string;
  /** Stacked bars with a total (default) or grouped bars side by side. */
  stacked?: boolean;
  /** Full value text for tooltips, tables and labels; defaults to pesos from cents. */
  format?: (value: number) => string;
  /** Compact value text for axes and the donut center; defaults to compact pesos. */
  short?: (value: number) => string;
  /** Text under the donut total. */
  pieCaption?: string;
  /** Header of the table's first column. */
  bucketHeader?: string;
  /** Whole-number axis steps (counts). */
  integer?: boolean;
}

/**
 * ReportsScreen plot: stacked or grouped bars, lines, donut or table over the same numbers. One Y axis from zero,
 * 2px gaps between segments, 4px rounded tops, chart-1..3 and chart-other per series and text always in ink colors.
 */
export function ReportChart({
  type, buckets, series, selected, selectedSeries, onSelect, onSelectSeries, title,
  stacked = true, format = formatMoney, short = shortMoney, pieCaption = 'en el período', bucketHeader = 'Mes', integer = false,
}: ReportChartProps) {
  const { ref, width } = useWidth<HTMLDivElement>();
  const [tip, setTip] = useState<Tip | null>(null);
  const [hover, setHover] = useState<number | null>(null);
  const summary = `${title}. ${series.map((item) => `${item.name}: ${item.values.map((value, index) => `${buckets[index]?.long ?? ''} ${format(value)}`).join(', ')}`).join('. ')}`;

  if (type === 'table') {
    return (
      <div className={styles.table}>
        <table className={`sx-table ${dt.table}`}>
          <caption className="visually-hidden">{title}</caption>
          <thead>
            <tr>
              <th scope="col">{bucketHeader}</th>{series.map((item) => <th key={item.id} scope="col" className={styles.n}>{item.name}</th>)}
              {stacked ? <th scope="col" className={styles.n}>Total</th> : null}
            </tr>
          </thead>
          <tbody>
            {buckets.map((bucket, index) => (
              <tr key={bucket.from} className={index === selected ? styles.sel : undefined} onClick={() => onSelect(index)}>
                <th scope="row" className={styles.rowHead}>{capitalize(bucket.long)}</th>
                {series.map((item) => <td key={item.id} className={styles.n}>{format(item.values[index] ?? 0)}</td>)}
                {stacked ? <td className={`${styles.n} ${styles.strong}`}>{format(bucketTotal(series, index))}</td> : null}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    );
  }

  const W = Math.max(280, width);
  const rowsFor = (index: number) => {
    const rows: Tip['rows'] = series.map((item) => ({ tone: item.tone, name: item.name, value: format(item.values[index] ?? 0) }));
    if (stacked && series.length > 1) rows.push({ tone: 0, name: 'Total', value: format(bucketTotal(series, index)) });
    return rows;
  };

  let content;
  if (type === 'pie') {
    const totals = series.map(seriesTotal);
    const sum = totals.reduce((a, b) => a + b, 0);
    const compact = W < 520;
    const outer = compact ? Math.min(118, W / 2 - 16) : 128;
    const inner = outer * 0.6;
    const cx = compact ? W / 2 : W / 2 - 120;
    const cy = HEIGHT / 2;
    // Cumulative start angle of each slice, clockwise from 12 o'clock.
    const starts = totals.map((_, k) => -Math.PI / 2 + (sum > 0 ? (Math.PI * 2 * totals.slice(0, k).reduce((a, b) => a + b, 0)) / sum : 0));
    const active = series.find((item) => item.id === selectedSeries)?.id ?? series[0]?.id;
    content = (
      <>
        {series.map((item, k) => {
          const portion = sum > 0 ? (totals[k] ?? 0) / sum : 0;
          const start = starts[k] ?? -Math.PI / 2;
          const a1 = start + Math.PI * 2 * portion;
          const mid = (start + a1) / 2;
          const isSel = item.id === active;
          const dx = isSel ? Math.cos(mid) * 8 : 0;
          const dy = isSel ? Math.sin(mid) * 8 : 0;
          const pct = share(totals[k] ?? 0, sum);
          if (portion <= 0) return null;
          const show = () => setTip({
            x: cx + dx + Math.cos(mid) * (outer + 12), y: cy + dy + Math.sin(mid) * (outer + 12) - 30, title: item.name, left: Math.cos(mid) < 0,
            rows: [{ tone: item.tone, name: `${pct} % del total`, value: format(totals[k] ?? 0) }],
          });
          return (
            <g key={item.id}>
              <path d={slicePath(cx + dx, cy + dy, outer, inner, start, a1)} className={`${styles.slice} ${toneClass('f', item.tone)}${isSel ? ` ${styles.isSel}` : ''}`} tabIndex={0} role="button" aria-pressed={isSel}
                aria-label={`${item.name}: ${format(totals[k] ?? 0)}, ${pct} % del total`}
                onClick={() => onSelectSeries(item.id)} onKeyDown={activate(() => onSelectSeries(item.id))}
                onPointerEnter={show} onFocus={show} onPointerLeave={() => setTip(null)} onBlur={() => setTip(null)} />
              {pct >= 6 ? (
                <text x={cx + dx + Math.cos(mid) * ((outer + inner) / 2)} y={cy + dy + Math.sin(mid) * ((outer + inner) / 2) + 4}
                  className={styles.pl} textAnchor="middle" aria-hidden="true">{pct} %</text>
              ) : null}
            </g>
          );
        })}
        <text x={cx} y={cy - 4} className={styles.ct1} textAnchor="middle">{short(sum)}</text>
        <text x={cx} y={cy + 16} className={styles.ct2} textAnchor="middle">{pieCaption}</text>
        {!compact ? series.map((item, k) => {
          const y = cy - series.length * 26 + k * 52 + 20;
          const lx = cx + outer + 56;
          return (
            <g key={item.id} aria-hidden="true">
              <rect x={lx} y={y - 10} width={12} height={12} rx={3} className={toneClass('f', item.tone)} />
              <text x={lx + 20} y={y} className={styles.pn}>{item.name}</text>
              <text x={lx + 20} y={y + 20} className={styles.pv}>{format(totals[k] ?? 0)}, {share(totals[k] ?? 0, sum)} %</text>
            </g>
          );
        }) : null}
      </>
    );
  } else {
    const left = W < 480 ? 56 : 64;
    const right = 12;
    const top = 20;
    const bottom = 30;
    const innerW = W - left - right;
    const innerH = HEIGHT - top - bottom;
    const count = Math.max(1, buckets.length);
    const max = niceMax(type === 'bar' && stacked
      ? Math.max(0, ...buckets.map((_, index) => bucketTotal(series, index)))
      : Math.max(0, ...series.flatMap((item) => item.values)), integer);
    const y = (value: number) => top + innerH - (innerH * value) / max;
    const step = innerW / count;
    const cx = (index: number) => left + step * index + step / 2;
    const barWidth = Math.min(48, step * 0.56);
    const thin = step < 34;
    // Grouped bars share the slot: up to 20px each with a 2px gap between neighbours.
    const groupWidth = Math.min(step * 0.7, series.length * 20 + (series.length - 1) * 2);
    const groupBar = series.length ? Math.max(1, (groupWidth - (series.length - 1) * 2) / series.length) : 0;
    let bars;
    if (type !== 'bar') bars = null;
    else if (stacked) {
      bars = buckets.map((bucket, index) => {
        let acc = 0;
        const visible = series.filter((item) => (item.values[index] ?? 0) > 0);
        return (
          <g key={bucket.from}>
            {visible.map((item, k) => {
              const value = item.values[index] ?? 0;
              const y0 = y(acc);
              const y1 = y(acc + value);
              acc += value;
              const gap = k ? 2 : 0;
              const height = Math.max(0, y0 - y1 - gap);
              if (height <= 0) return null;
              return <path key={item.id} d={barPath(cx(index) - barWidth / 2, y0 - gap - height, barWidth, height, k === visible.length - 1)} className={toneClass('f', item.tone)} />;
            })}
          </g>
        );
      });
    } else {
      bars = buckets.map((bucket, index) => (
        <g key={bucket.from}>
          {series.map((item, k) => {
            const value = item.values[index] ?? 0;
            const height = y(0) - y(value);
            if (height <= 0) return null;
            return <path key={item.id} d={barPath(cx(index) - groupWidth / 2 + k * (groupBar + 2), y(value), groupBar, height, true)} className={toneClass('f', item.tone)} />;
          })}
        </g>
      ));
    }
    content = (
      <>
        <rect x={left + step * selected} y={top - 8} width={step} height={innerH + 8} rx={6} className={styles.band} />
        {[0, 1, 2, 3, 4].map((g) => {
          const value = (max * g) / 4;
          return (
            <g key={g}>
              <line x1={left} x2={W - right} y1={y(value)} y2={y(value)} className={g ? styles.grid : styles.base} />
              <text x={left - 10} y={y(value) + 4} className={styles.axis} textAnchor="end">{short(value)}</text>
            </g>
          );
        })}
        {buckets.map((bucket, index) => (thin && index !== selected && index % 2 === 1) ? null : (
          <text key={bucket.from} x={cx(index)} y={HEIGHT - 8} className={index === selected ? `${styles.axis} ${styles.on}` : styles.axis} textAnchor="middle">{bucket.short}</text>
        ))}
        {type === 'bar' ? bars : series.map((item) => (
          <g key={item.id}>
            <path d={`M${item.values.map((value, index) => `${cx(index).toFixed(1)} ${y(value).toFixed(1)}`).join(' L')}`} className={`${styles.ln} ${toneClass('s', item.tone)}`} />
            {item.values.map((value, index) => (
              <circle key={index} cx={cx(index)} cy={y(value)} r={index === selected ? 5.5 : 4} className={`${styles.pt} ${toneClass('f', item.tone)}`} />
            ))}
            {series.length <= 4 && W >= 480 ? (
              <text x={cx(buckets.length - 1) - 8} y={y(item.values[buckets.length - 1] ?? 0) - 10} className={styles.dl} textAnchor="end">{item.name}</text>
            ) : null}
          </g>
        ))}
        {type === 'bar' && stacked && buckets.length ? (
          <text x={cx(selected)} y={y(bucketTotal(series, selected)) - 8} className={styles.val} textAnchor="middle">{short(bucketTotal(series, selected))}</text>
        ) : null}
        {type === 'line' && hover !== null ? <line x1={cx(hover)} x2={cx(hover)} y1={top} y2={top + innerH} className={styles.cross} /> : null}
        {buckets.map((bucket, index) => {
          const show = () => { setHover(index); setTip({ x: cx(index), y: 40, title: capitalize(bucket.long), rows: rowsFor(index) }); };
          const hide = () => { setHover(null); setTip(null); };
          return (
            <rect key={bucket.from} x={left + step * index} y={top} width={step} height={innerH + bottom} className={styles.hit}
              tabIndex={0} role="button" aria-pressed={index === selected} aria-label={`Ver el detalle de ${bucket.long}`}
              onClick={() => onSelect(index)} onKeyDown={activate(() => onSelect(index))}
              onPointerEnter={show} onFocus={show} onPointerLeave={hide} onBlur={hide} />
          );
        })}
      </>
    );
  }

  const tipLeft = tip ? (tip.left || tip.x + 200 > W ? Math.max(0, tip.x - 184) : tip.x + 14) : 0;
  return (
    <div ref={ref} className={styles.plot}>
      <svg className={styles.chart} viewBox={`0 0 ${W} ${HEIGHT}`} width={W} height={HEIGHT} role="group" aria-label={summary}>{content}</svg>
      {tip ? (
        <div className={styles.tip} role="status" style={{ left: tipLeft, top: Math.max(0, tip.y - 10) }}>
          <div className={styles.tt}>{tip.title}</div>
          {tip.rows.map((row) => (
            <div key={row.name} className={styles.tr}><i className={toneClass('b', row.tone)} /><strong>{row.value}</strong><span>{row.name}</span></div>
          ))}
        </div>
      ) : null}
    </div>
  );
}
