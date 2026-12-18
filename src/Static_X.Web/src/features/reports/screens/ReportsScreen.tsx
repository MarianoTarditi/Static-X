import { useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useCurrentGymName } from '@/features/memberships/api';
import { Button, EmptyState, Icon, MetricCard, Skeleton, useToast } from '@/components/ui';
import type { IconName } from '@/components/ui/Icon';
import { businessToday, daysBetween, isIsoDate } from '@/lib/dates';
import { saveBlob } from '@/lib/download';
import { formatCount, formatDate, formatPercent, formatTime } from '@/lib/format';
import { errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useCollectionsReport } from '@/features/payments/api';
import { useMovementsReport, usePeakHoursExport, usePeakHoursReport, useRetentionReport, type PeakHoursReport as PeakHoursData } from '../api';
import { IncomeReport } from '../components/IncomeReport';
import { MovementsReport } from '../components/MovementsReport';
import { PeakHoursReport } from '../components/PeakHoursReport';
import { percentChange, shortMoney, signedCount } from '../components/chart';
import { MAX_DAYS, MONTH_OPTIONS, completedRange, periodFromParams, type Period } from '../period';
import styles from '../components/Reports.module.css';

type ReportId = 'ingresos' | 'altas' | 'horas';
const REPORTS: Array<{ id: ReportId; label: string; icon: IconName }> = [
  { id: 'ingresos', label: 'Ingresos', icon: 'cash' },
  { id: 'altas', label: 'Altas y bajas', icon: 'users' },
  { id: 'horas', label: 'Horas pico', icon: 'clock' },
];
const isReport = (value: string | null): value is ReportId => REPORTS.some((report) => report.id === value);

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

/** Report tabs with icons (ReportsScreen "rtabs"), roving focus with the arrow keys. */
function ReportTabs({ active, onChange, idFor }: { active: ReportId; onChange: (id: ReportId) => void; idFor: (id: ReportId) => string }) {
  const refs = useRef<Array<HTMLButtonElement | null>>([]);
  const onKeyDown = (event: KeyboardEvent, index: number) => {
    const delta = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (!delta) return;
    event.preventDefault();
    const next = (index + delta + REPORTS.length) % REPORTS.length;
    refs.current[next]?.focus();
    onChange(REPORTS[next]!.id);
  };
  return (
    <div className={styles.rtabs} role="tablist" aria-label="Tipo de reporte">
      {REPORTS.map((report, index) => {
        const selected = report.id === active;
        return (
          <button key={report.id} ref={(node) => { refs.current[index] = node; }} type="button" role="tab" id={`${idFor(report.id)}-tab`}
            aria-controls={selected ? `${idFor(report.id)}-panel` : undefined} aria-selected={selected} tabIndex={selected ? 0 : -1}
            className={selected ? `${styles.rtab} ${styles.active}` : styles.rtab} onClick={() => onChange(report.id)} onKeyDown={(event) => onKeyDown(event, index)}>
            <Icon name={report.icon} />{report.label}
          </button>
        );
      })}
    </div>
  );
}

/** Loading and error states shared by every report card. */
function ReportFallback({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  if (error) {
    return (
      <div className="sx-card">
        <EmptyState title="No pudimos cargar el reporte" art="error" role="alert"
          action={<Button icon="refresh" onClick={onRetry}>Probar de nuevo</Button>}>{errorMessage(error)}</EmptyState>
      </div>
    );
  }
  return <div className="sx-card" aria-busy="true"><div className={styles.main}><Skeleton width="40%" height={20} /><Skeleton width="100%" height={280} /></div></div>;
}

/** Metric value while its report loads ("—" when it failed). */
const pending = (isError: boolean, width = 80): ReactNode => (isError ? '—' : <Skeleton width={width} height={28} />);
const FAILED = <small>No pudimos cargar este dato</small>;

/** Horas pico tab: weekday and hour averages plus the comparison with the previous period. */
function PeakHoursPanel({ period, data, error, onRetry }: { period: Period; data: PeakHoursData | undefined; error: unknown; onRetry: () => void }) {
  if (!data) return <ReportFallback error={error} onRetry={onRetry} />;
  const change = percentChange(data.totalAdmittedVisits, data.previousTotalAdmittedVisits);
  return (
    <>
      <PeakHoursReport key={`${period.from}|${period.to}`} report={data} />
      <p className="sx-meta">
        {formatCount(data.totalAdmittedVisits)} ingresos admitidos en el período, {signedCount(data.admittedVisitsChange)}{change ? ` (${change.text})` : ''} contra
        el período anterior, del {formatDate(data.previousFrom)} al {formatDate(data.previousTo)}.
      </p>
    </>
  );
}

/**
 * Reportes (GymAdmin): period selector synced to the URL, summary metrics (collections, net students
 * and retention), plus the Ingresos / Altas y bajas / Horas pico reports.
 */
export function ReportsScreen() {
  usePageTitle('Reportes');
  const toast = useToast();
  const gymName = useCurrentGymName();
  const [params, setParams] = useSearchParams();
  const today = businessToday();
  const period = periodFromParams(params, today);
  const tab: ReportId = isReport(params.get('reporte')) ? params.get('reporte') as ReportId : 'ingresos';
  const [customOpen, setCustomOpen] = useState(false);
  const baseId = useId();
  const idFor = (id: ReportId) => `${baseId}-${id}`;

  const collections = useCollectionsReport(period.from, period.to);
  const movements = useMovementsReport(period.from, period.to);
  const completed = completedRange(period, today);
  const retention = useRetentionReport(completed?.from ?? period.from, completed?.to ?? period.to, completed !== null);
  const peakHours = usePeakHoursReport(period.from, period.to, tab === 'horas');
  const peakExport = usePeakHoursExport();
  const data = collections.data;
  const periodText = period.months ? `los últimos ${period.months} meses` : `del ${formatDate(period.from)} al ${formatDate(period.to)}`;

  const choose = (changes: Record<string, string | null>) => {
    setParams((current) => {
      const next = new URLSearchParams(current);
      Object.entries(changes).forEach(([key, value]) => { if (value === null) next.delete(key); else next.set(key, value); });
      return next;
    }, { replace: true });
  };

  const change = data ? percentChange(data.current.validCents, data.previous.validCents) : null;
  const updated = collections.dataUpdatedAt ? new Date(collections.dataUpdatedAt) : null;
  const moves = movements.data;
  const moveTotals = moves?.months.reduce((sum, month) => ({
    registrations: sum.registrations + month.registrations, deactivations: sum.deactivations + month.deactivations, reactivations: sum.reactivations + month.reactivations,
  }), { registrations: 0, deactivations: 0, reactivations: 0 });
  const kept = retention.data?.current;

  const downloadPeakHours = async () => {
    try {
      saveBlob(await peakExport.mutateAsync({ from: period.from, to: period.to }), `resumen-horas-pico-${period.from}-${period.to}.xlsx`);
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No se pudo descargar el resumen de horas pico' });
    }
  };

  let panel: ReactNode;
  if (tab === 'ingresos') {
    panel = data ? <IncomeReport key={`${period.from}|${period.to}`} report={data} />
      : <ReportFallback error={collections.isError ? collections.error : null} onRetry={() => void collections.refetch()} />;
  } else if (tab === 'altas') {
    panel = moves ? <MovementsReport key={`${period.from}|${period.to}`} report={moves} />
      : <ReportFallback error={movements.isError ? movements.error : null} onRetry={() => void movements.refetch()} />;
  } else {
    panel = <PeakHoursPanel period={period} data={peakHours.data} error={peakHours.isError ? peakHours.error : null}
      onRetry={() => void peakHours.refetch()} />;
  }

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Reportes</h1><p>Cómo viene {gymName ?? 'tu gimnasio'}: cobros, alumnos y horarios.</p></div>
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

      <section className={styles.g4} aria-label="Resumen del período">
        <MetricCard brand icon="cash" label={`Cobrado en ${periodText}`} value={data ? shortMoney(data.current.validCents) : pending(collections.isError, 120)}
          context={data ? <small>{change ? `${change.text} vs. ${period.months ? `los ${period.months} meses anteriores` : 'el período anterior'}` : 'Sin cobros en el período anterior para comparar'}</small>
            : collections.isError ? FAILED : undefined} />
        <MetricCard icon="users" label="Alumnos netos"
          value={moves ? (moves.recordingStartedAt ? signedCount(moves.netActiveChange) : '—') : pending(movements.isError)}
          delta={moves?.recordingStartedAt && moves.netActiveChange !== 0 ? (moves.netActiveChange > 0 ? 'up' : 'down') : undefined}
          context={moves && moveTotals ? <small>{moves.recordingStartedAt
            ? `${formatCount(moveTotals.registrations)} altas, ${formatCount(moveTotals.deactivations)} bajas${moveTotals.reactivations ? `, ${formatCount(moveTotals.reactivations)} reactivaciones` : ''}`
            : 'Todavía no hay historial de altas y bajas'}</small> : movements.isError ? FAILED : undefined} />
        <MetricCard icon="rotate" label="Retención"
          value={!completed ? '—' : kept ? (kept.retentionPercent !== null ? formatPercent(kept.retentionPercent) : '—') : pending(retention.isError)}
          context={!completed ? <small>Se calcula cuando termine el primer día del período</small>
            : kept ? <small>{kept.retentionPercent === null
              ? (kept.openingActive === 0 ? 'No había alumnos activos al inicio' : 'Sin historial suficiente para el período')
              : `${formatCount(kept.retainedActive ?? 0)} de ${formatCount(kept.openingActive ?? 0)} siguen activos al ${formatDate(kept.to, { short: true })}`}</small>
              : retention.isError ? FAILED : undefined} />
      </section>

      <div className={styles.tabsRow}>
        <ReportTabs active={tab} idFor={idFor} onChange={(id) => choose({ reporte: id === 'ingresos' ? null : id })} />
        {tab === 'horas' && peakHours.data ? <Button size="sm" icon="sheet" loading={peakExport.isPending}
          onClick={() => void downloadPeakHours()}>Descargar resumen en Excel</Button> : null}
      </div>
      <div className={styles.panel} role="tabpanel" id={`${idFor(tab)}-panel`} aria-labelledby={`${idFor(tab)}-tab`}>{panel}</div>

    </>
  );
}
