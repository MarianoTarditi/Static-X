import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { ActionMenu, Badge, Button, EmptyState, MetricCard, Pagination, Person, SkeletonRows, useRowContextMenu } from '@/components/ui';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { longDate } from '@/lib/dates';
import { formatCount, formatTime } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { HISTORY_PAGE_SIZE, useReceptionHistory, useReceptionSummary, useTodayReport, type ReceptionSummary } from '../api';
import { resultBadge, resultDetail } from '../labels';
import { ManualEntryModal } from '../components/ManualEntryModal';
import { HoursCard, RulesCard } from '../components/ReceptionCards';
import { useReceptionWindow } from '../floating/ReceptionWindowProvider';
import styles from './Reception.module.css';
import dt from '@/components/ui/DataTable.module.css';
import { usePageReserve } from '@/components/ui/usePageReserve';

const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;

function Metrics({ summary }: { summary: ReceptionSummary | undefined }) {
  const value = (render: (s: ReceptionSummary) => string) => (summary ? render(summary) : '—');
  const denied = summary ? summary.coverageExpiredDenials + summary.noPaymentDenials + summary.coverageNotStartedDenials : 0;
  const deniedDetail = summary
    ? [
      summary.coverageExpiredDenials ? plural(summary.coverageExpiredDenials, 'vencida', 'vencidas') : null,
      summary.noPaymentDenials ? plural(summary.noPaymentDenials, 'sin pagos', 'sin pagos') : null,
      summary.coverageNotStartedDenials ? plural(summary.coverageNotStartedDenials, 'sin empezar', 'sin empezar') : null,
      summary.inactiveStudentDenials ? plural(summary.inactiveStudentDenials, 'ficha inactiva', 'fichas inactivas') : null,
    ].filter(Boolean).join(', ')
    : '';
  return (
    <section className={styles.g4} aria-label="Resumen de hoy">
      <MetricCard label="Ingresos hoy" icon="success" value={value((s) => formatCount(s.admittedAttempts))} />
      <MetricCard label="Frenados por cuota" icon="lock" value={value(() => formatCount(denied))}
        context={deniedDetail ? <small>{deniedDetail}</small> : undefined} />
    </section>
  );
}

function HistoryTable() {
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number.parseInt(params.get('pagina') ?? '1', 10) || 1);
  const history = useReceptionHistory(page);
  const data = history.data;
  const navigate = useNavigate();
  const contextMenu = useRowContextMenu();
  // Several pages keep the table at a full page's height so the pagination bar never moves on the last page.
  const { attach: attachReserve, style: reserveStyle } = usePageReserve({ enabled: !!data && data.totalCount > HISTORY_PAGE_SIZE, pageSize: HISTORY_PAGE_SIZE, rowCount: data?.items.length, rowHeight: 57, headerHeight: 41 });
  return (
    <div className="sx-table-wrap">
      <div className="sx-card-head">
        <div><h3>Ingresos de hoy</h3><p>{data ? longDate(data.businessDate) : 'Cargando…'}</p></div>
      </div>
      {history.isError && !data ? (
        <EmptyState title="No pudimos cargar los ingresos de hoy" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void history.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo.
        </EmptyState>
      ) : data && data.totalCount === 0 ? (
        <EmptyState title="Todavía no hubo ingresos hoy">Cada intento que registre la tablet o el ingreso manual aparece acá.</EmptyState>
      ) : (
        <>
          <div ref={attachReserve} style={reserveStyle}>
            <div className="sx-table-scroll">
              <table className={`sx-table ${styles.table} ${dt.table} ${dt.fixed}`} style={{ minWidth: 720 }}>
                <colgroup><col style={{ width: 96 }} /><col style={{ width: 260 }} /><col style={{ width: 168 }} /><col /><col className={dt.colActions} /></colgroup>
                <thead><tr><th scope="col">Hora</th><th scope="col">Alumno</th><th scope="col">Resultado</th><th scope="col">Detalle</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
                <tbody aria-busy={!data || undefined}>
                  {data ? data.items.map((item) => {
                    const badge = resultBadge(item);
                    return (
                      <tr key={item.id} {...contextMenu.rowProps(item.id)}>
                        <td className={`sx-num ${styles.muted}`}>{formatTime(item.occurredAt)}</td>
                        <td className={dt.account}><Link to={`/students/${item.studentId}`} className={dt.personLink} aria-label={`Ver la ficha de ${item.studentName}`}><Person name={item.studentName} /></Link></td>
                        <td><Badge tone={badge.tone}>{badge.label}</Badge></td>
                        <td className={styles.det}>{resultDetail(item)}</td>
                        <td className={dt.act}>
                          <ActionMenu portal openAt={contextMenu.openAt(item.id)} label={`Más acciones para ${item.studentName}`} actions={[{ label: 'Ver ficha', icon: 'user', onSelect: () => navigate(`/students/${item.studentId}`) }]} />
                        </td>
                      </tr>
                    );
                  }) : <SkeletonRows rows={5} columns={5} />}
                </tbody>
              </table>
            </div>
          </div>
          {data && data.totalCount > HISTORY_PAGE_SIZE ? (
            <Pagination className={styles.pagination} page={data.page} pageSize={HISTORY_PAGE_SIZE} totalCount={data.totalCount} noun="intentos"
              onPageChange={(next) => setParams((current) => { const nextParams = new URLSearchParams(current); if (next > 1) nextParams.set('pagina', String(next)); else nextParams.delete('pagina'); return nextParams; }, { replace: true })} />
          ) : null}
        </>
      )}
    </div>
  );
}

/**
 * Check-in and access control. The route needs Reception:View, which shows the daily history, summary, hourly report and rules;
 * recording entries needs Reception:Create and changing the rules Reception:Update.
 */
export function ReceptionScreen() {
  usePageTitle('Check-in');
  const { can } = useCan();
  const canRecord = can(Module.Reception, Action.Create);
  const summary = useReceptionSummary();
  const report = useTodayReport();
  const [manual, setManual] = useState(false);
  const { openWindow } = useReceptionWindow();

  return (
    <>
      <div className="sx-page-head">
        <div>
          <h1>Check-in y control de acceso</h1>
          <p>Quién entró hoy y a quién frenó la tablet.</p>
        </div>
        {canRecord ? (
          <div className="sx-actions">
            <Button icon="search" onClick={() => setManual(true)}>Ingreso manual</Button>
            <Button variant="primary" icon="scan" onClick={openWindow}>Abrir modo recepción</Button>
          </div>
        ) : null}
      </div>

      <div className={styles.stack}>
        <Metrics summary={summary.data} />
        {summary.isError ? <p className={styles.err} role="alert">No pudimos cargar el resumen de hoy.</p> : null}
        <div className={styles.lay}>
          <div className={styles.left}>
            <HistoryTable />
          </div>
          <aside className={styles.side} aria-label="Reglas y horarios">
            <RulesCard canEdit={can(Module.Reception, Action.Update)} />
            <HoursCard report={report.data} error={report.isError} />
          </aside>
        </div>
      </div>

      {manual ? <ManualEntryModal onClose={() => setManual(false)} /> : null}
    </>
  );
}
