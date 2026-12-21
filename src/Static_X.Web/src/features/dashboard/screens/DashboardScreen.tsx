import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Badge, Button, EmptyState, FeeStatus, Icon, MetricCard, Person, Segmented, Skeleton } from '@/components/ui';
import { useCurrentGymName } from '@/features/memberships/api';
import { useCollectionRanges, useCollections, useCoverageList, usePaymentSummary, useRecentPayments, type Collections, type PaymentSummary, type RecentPayment } from '@/features/payments/api';
import { MethodLabel } from '@/features/payments/components/MethodLabel';
import { RegisterPaymentModal, type PaymentStudent } from '@/features/payments/components/RegisterPaymentModal';
import { feeContext } from '@/features/payments/fees';
import { changeText, monthRanges, previousStretch } from '@/features/payments/periods';
import { StudentFormModal } from '@/features/students/components/StudentFormModal';
import { useStudentActions } from '@/features/students/useStudentActions';
import { businessToday, longDate, monthName, monthShort, monthStart, monthTitle } from '@/lib/dates';
import { formatCount, formatDate, formatMillions, formatMoney, formatTime, wholePercent } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useDashboard } from '../api';
import dt from '@/components/ui/DataTable.module.css';
import { useOpenRecord } from '../useOpenRecord';
import styles from './Dashboard.module.css';

const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;
const decimal2 = new Intl.NumberFormat('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const axisNumber = new Intl.NumberFormat('es-AR', { maximumFractionDigits: 2 });
const NBSP = '\u00a0';
/** Rows fetched for the panel lists; about five fit the fixed card height and the rest scroll inside the card. */
const PANEL_FETCH = 20;
/** The "Últimos pagos" card always shows exactly this many registrations, across days. */
const RECENT_COUNT = 6;

/** Large amounts in millions ("$ 7,22 M"); smaller ones as plain pesos. */
const bigMoney = (cents: number) => (cents >= 100_000_000 ? `$ ${formatMillions(cents / 100)}` : formatMoney(cents));

/** Rounds a step up to 1, 2, 2.5, 3 or 5 × 10^k so three grid steps cover the maximum. */
function niceStep(max: number) {
  if (max <= 0) return 1;
  const raw = max / 3;
  const power = 10 ** Math.floor(Math.log10(raw));
  const nice = [1, 2, 2.5, 3, 5, 10].find((factor) => factor * power >= raw) ?? 10;
  return nice * power;
}

interface Bar { label: string; cents: number; current: boolean }

/** Bar chart of monthly collections (chart-1); the current month is translucent and labelled "(en curso)". */
function CollectionsChart({ bars, longLabels }: { bars: Bar[]; longLabels: boolean }) {
  const millions = bars.map((bar) => bar.cents / 100 / 1_000_000);
  const step = niceStep(Math.max(...millions));
  const top = step * 3;
  const y = (value: number) => 236 - (value / top) * 220;
  const slot = 516 / bars.length;
  const width = Math.min(44, slot * 0.5);
  const description = `Cobros mensuales en millones de pesos: ${bars.map((bar, index) => `${bar.label}${bar.current ? ' (en curso)' : ''}, ${decimal2.format(millions[index] ?? 0)} millones`).join('; ')}`;
  return (
    <svg viewBox="0 0 560 270" role="img" aria-label={description}>
      {[0, 1, 2, 3].map((tick) => (
        <g key={tick}>
          <line className="grid" x1="44" x2="560" y1={y(step * tick)} y2={y(step * tick)} />
          <text className="axis" x="36" y={y(step * tick) + 4} textAnchor="end">{axisNumber.format(step * tick)} M</text>
        </g>
      ))}
      {bars.map((bar, index) => {
        const value = millions[index] ?? 0;
        const x = 44 + slot * index + (slot - width) / 2;
        const barTop = y(value);
        const radius = Math.min(4, (236 - barTop) / 2);
        return (
          <g key={bar.label + index}>
            {value > 0 ? (
              <path className="s1" opacity={bar.current ? 0.45 : undefined}
                d={`M${x} 236 V${barTop + radius} q0 -${radius} ${radius} -${radius} h${width - 2 * radius} q${radius} 0 ${radius} ${radius} V236 Z`} />
            ) : null}
            <text className="val" x={x + width / 2} y={barTop - 12} textAnchor="middle">{decimal2.format(value)}</text>
            <text className="axis" x={x + width / 2} y="254" textAnchor="middle">{bar.label}{bar.current && longLabels ? <tspan className={styles.ongoing}> (en curso)</tspan> : null}</text>
          </g>
        );
      })}
    </svg>
  );
}

const SKELETON_HEIGHTS = [55, 70, 45, 80, 60, 75];

function ChartCard({ today }: { today: string }) {
  const [months, setMonths] = useState<3 | 6 | 12>(6);
  const ranges = monthRanges(today, months);
  const queries = useCollectionRanges(ranges);
  const previous = previousStretch(today);
  const previousQuery = useCollections(previous.from, previous.to);
  const failed = queries.some((query) => query.isError);
  const data = queries.every((query) => query.data) ? queries.map((query) => query.data as Collections) : null;
  const bars: Bar[] | null = data ? data.map((item, index) => ({ label: monthShort(item.from), cents: item.validCents, current: index === data.length - 1 })) : null;
  const complete = bars ? bars.slice(0, -1) : [];
  const average = complete.length ? complete.reduce((sum, bar) => sum + bar.cents, 0) / complete.length : 0;
  const best = complete.reduce<Bar | null>((winner, bar) => (!winner || bar.cents > winner.cents ? bar : winner), null);
  const last = complete[complete.length - 1];
  const beforeLast = complete[complete.length - 2];
  const growth = last && beforeLast && beforeLast.cents > 0 ? ((last.cents - beforeLast.cents) / beforeLast.cents) * 100 : null;
  const currentCents = bars ? bars[bars.length - 1]!.cents : 0;
  const change = bars && previousQuery.data ? changeText(currentCents, previousQuery.data.validCents) : null;

  return (
    <figure className={`sx-card sx-chart ${styles.chart}`}>
      <div className="sx-chart-head">
        <div>
          <h3 className={`sx-subtitle ${styles.chartTitle}`}>Cobros de los últimos {months} meses</h3>
          <p>
            {bars ? `En millones de pesos. ${monthTitle(today)} va ${formatMoney(currentCents)}${change ? `, ${change.text} mismo tramo de ${monthName(previous.from)}` : ''}.` : 'En millones de pesos.'}
          </p>
        </div>
        <Segmented label="Período" value={String(months) as '3' | '6' | '12'} onChange={(value) => setMonths(value === '12' ? 12 : value === '3' ? 3 : 6)}
          options={[{ value: '3', label: '3 meses' }, { value: '6', label: '6 meses' }, { value: '12', label: '12 meses' }]} />
      </div>
      {failed ? (
        <EmptyState title="No pudimos cargar los cobros" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => queries.forEach((query) => { if (query.isError) void query.refetch(); })}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo.
        </EmptyState>
      ) : bars ? <CollectionsChart bars={bars} longLabels={months <= 6} /> : (
        <div className={styles.chartSkel} aria-hidden="true">
          {Array.from({ length: months }, (_, index) => <Skeleton key={index} width="100%" height={`${SKELETON_HEIGHTS[index % SKELETON_HEIGHTS.length]}%`} />)}
        </div>
      )}
      <div className={styles.chartFoot}>
        <div><span>Promedio mensual</span><strong>{bars ? bigMoney(average) : <Skeleton width={96} height={20} />}</strong></div>
        <div><span>Mejor mes</span><strong>{bars ? (best && best.cents > 0 ? `${best.label}, ${bigMoney(best.cents)}` : '—') : <Skeleton width={96} height={20} />}</strong></div>
        <div>
          <span>{last ? `${last.label} contra ${beforeLast?.label ?? 'el mes anterior'}` : 'Crecimiento'}</span>
          <strong className={growth === null ? undefined : growth >= 0 ? styles.up : styles.down}>
            {bars ? (growth === null ? '—' : wholePercent(growth, true)) : <Skeleton width={72} height={20} />}
          </strong>
        </div>
        <Link className={`sx-link ${styles.link} ${styles.footLink}`} to="/reportes">Ver reportes<Icon name="chevronRight" /></Link>
      </div>
    </figure>
  );
}

const STATES: Array<{ key: keyof Pick<PaymentSummary, 'current' | 'dueSoon' | 'expired' | 'noValidPayment'>; label: string; color: string }> = [
  { key: 'current', label: 'Al día', color: 'var(--status-success)' },
  { key: 'dueSoon', label: 'Por vencer', color: 'var(--status-warning)' },
  { key: 'expired', label: 'Vencida', color: 'var(--status-danger)' },
  { key: 'noValidPayment', label: 'Sin pagos', color: 'var(--chart-other)' },
];

function FeeStateCard({ summary, month }: { summary?: PaymentSummary; month?: Collections }) {
  const total = summary?.activeStudents ?? 0;
  const pct = (value: number) => wholePercent(total ? (value / total) * 100 : 0);
  const methods = month ? [...month.methods].filter((item) => item.validCount > 0).sort((a, b) => b.validCents - a.validCents) : [];
  return (
    <div className="sx-card">
      <div className="sx-card-head">
        <div><h3>Estado de las cuotas</h3><p>{summary ? plural(total, 'alumno activo', 'alumnos activos') : 'Cargando…'}</p></div>
        <Link className={`sx-link ${styles.link}`} to="/payments?vista=cuotas">Ver alumnos<Icon name="chevronRight" /></Link>
      </div>
      <div className="sx-card-body">
        {summary ? (
          <>
            <div className="sx-stack" role="img" aria-label={`${plural(total, 'alumno activo', 'alumnos activos')}: ${STATES.map((state) => `${formatCount(summary[state.key])} ${state.label.toLocaleLowerCase('es-AR')} (${pct(summary[state.key])})`).join(', ')}`}>
              {total ? STATES.map((state) => <span key={state.key} style={{ width: `${(summary[state.key] / total) * 100}%`, background: state.color }} />) : null}
            </div>
            <dl className="sx-keyvals" style={{ marginTop: 16 }}>
              {STATES.map((state) => (
                <div key={state.key}><dt><i style={{ background: state.color }} />{state.label}</dt><dd>{formatCount(summary[state.key])}</dd><dd className={`pct ${styles.wide}`}>{pct(summary[state.key])}</dd></div>
              ))}
            </dl>
          </>
        ) : <div className={styles.skelRows} style={{ padding: 0 }} aria-hidden="true"><Skeleton width="100%" height={12} /><Skeleton width="80%" height={12} /><Skeleton width="70%" height={12} /></div>}
      </div>
      <div className={`sx-card-head ${styles.split}`}>
        <div><h3>Medios de pago</h3><p>{month ? `${monthTitle(month.from)}, ${plural(month.validCount, 'pago', 'pagos')}` : 'Cargando…'}</p></div>
        <Link className={`sx-link ${styles.link}`} to="/payments?periodo=mes" aria-label="Ver todos los pagos del mes por medio de pago">Ver todos<Icon name="chevronRight" /></Link>
      </div>
      <div className={`sx-card-body ${styles.splitBody} ${styles.methodsArea}`} data-testid="methods-list">
        {month ? (methods.length ? (
          <dl className="sx-keyvals">
            {methods.map((item) => (
              <div key={item.method}><dt><MethodLabel method={item.method} /></dt><dd>{formatMoney(item.validCents)}</dd>
                <dd className={`pct ${styles.wide}`}>{plural(item.validCount, 'pago', 'pagos')}</dd></div>
            ))}
          </dl>
        ) : <p className={`sx-hint ${styles.centered}`} style={{ margin: 0 }}>Todavía no hay pagos este mes.</p>) : <div className={styles.skelStack} aria-hidden="true">{[0, 1, 2].map((row) => <Skeleton key={row} width="100%" height={12} />)}</div>}
      </div>
    </div>
  );
}

function SkeletonList() {
  return (
    <div className={`${styles.skelRows} ${styles.listArea}`} aria-hidden="true">
      {[0, 1, 2, 3].map((row) => <Skeleton key={row} width="100%" height={32} />)}
    </div>
  );
}

/** "Hoy 10:15 · recibo N° 12" or "18/12 10:15 · recibo N° 12": business-zone registration date and time; the receipt number never wraps. */
function recentDetail(item: RecentPayment, businessDate: string) {
  const registered = new Date(item.registeredAt);
  const day = businessToday(registered) === businessDate ? 'Hoy' : formatDate(registered, { short: true });
  return `${day} ${formatTime(registered)} · recibo${NBSP}N°${NBSP}${item.id}`;
}

/** GymAdmin panel: student and payment aggregates from /api/dashboard and /api/payments (summary, collections, coverage, recent). */
export function DashboardScreen() {
  usePageTitle('Panel');
  const today = businessToday();
  const gymName = useCurrentGymName();
  const dashboard = useDashboard();
  const summary = usePaymentSummary();
  const month = useCollections(monthStart(today), today);
  const overdue = useCoverageList({ status: FeeStatus.Expired, active: true, pageSize: PANEL_FETCH });
  const latest = useRecentPayments(RECENT_COUNT, true, 'latest');
  const actions = useStudentActions();
  const openRecord = useOpenRecord();
  const [registering, setRegistering] = useState<{ student: PaymentStudent | null } | null>(null);

  const students = dashboard.data;
  const s = summary.data;
  const m = month.data;
  const overdueRows = overdue.data?.items ?? [];
  const overdueTotal = overdue.data?.totalCount ?? 0;
  const value = (ready: boolean, content: () => string) => (ready ? content() : <Skeleton width={120} height={28} />);

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Panel</h1><p>{longDate(today)}.{gymName ? ` Así viene ${gymName}.` : ''}</p></div>
        <div className="sx-actions">
          <Button icon="userPlus" onClick={actions.openCreate}>Nueva ficha</Button>
          <Button variant="primary" icon="card" onClick={() => setRegistering({ student: null })}>Registrar pago</Button>
        </div>
      </div>

      {dashboard.isError && summary.isError ? (
        <div className="sx-card">
          <EmptyState title="No pudimos cargar el panel" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => { void dashboard.refetch(); void summary.refetch(); }}>Probar de nuevo</Button>}>
            Revisá tu conexión y probá de nuevo. Tus datos están bien.
          </EmptyState>
        </div>
      ) : null}

      <section className={styles.g4} aria-label="Resumen del gimnasio">
        <MetricCard brand label="Alumnos activos" value={value(Boolean(students), () => formatCount(students!.active))}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/students?estado=activas">Ver alumnos<Icon name="chevronRight" /></Link></small>} />
        <MetricCard label={`Cobrado en ${monthName(today)}`} value={value(Boolean(m), () => formatMoney(m!.validCents))}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/payments?periodo=mes">Ver la lista<Icon name="chevronRight" /></Link></small>} />
        <MetricCard label="Cuotas vencidas" value={value(Boolean(s), () => formatCount(s!.expired))}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/payments?vista=cuotas&cuota=vencidas">Ver la lista<Icon name="chevronRight" /></Link></small>} />
        <MetricCard label="Renovaciones del mes" value={value(Boolean(s), () => (s!.estimatedRenewalCents !== null ? formatMoney(s!.estimatedRenewalCents) : '—'))}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/payments?vista=cuotas&cuota=por-vencer">Ver la lista<Icon name="chevronRight" /></Link></small>} />
      </section>

      <section className={styles.grid2}>
        <ChartCard today={today} />
        <FeeStateCard summary={s} month={m} />
      </section>

      <section className={styles.grid2b}>
        <div className={`sx-card ${styles.fixedCard}`}>
          <div className="sx-card-head">
            <div><h3>Cuotas vencidas</h3><p>Alumnos activos. El monto es la tarifa general vigente.</p></div>
            <Link className={`sx-link ${styles.link}`} to="/payments?vista=cuotas&cuota=vencidas"
              aria-label={overdueTotal > 0 ? `Ver todas las cuotas vencidas (${formatCount(overdueTotal)})` : 'Ver todas las cuotas vencidas'}>Ver todos<Icon name="chevronRight" /></Link>
          </div>
          {overdue.isError ? <p className={`${styles.empty} ${styles.listArea} ${styles.centered}`} role="alert">No pudimos cargar las cuotas vencidas. Probá de nuevo en un momento.</p>
            : !overdue.data ? <SkeletonList />
              : overdueRows.length === 0 ? <p className={`${styles.empty} ${styles.listArea} ${styles.centered}`}>No hay cuotas vencidas. Todos los alumnos activos están al día o por vencer.</p>
                : (
                  <div className={`sx-table-scroll ${styles.listArea}`} data-testid="panel-list" tabIndex={0} role="region" aria-label="Lista de cuotas vencidas">
                    <table className={`sx-table ${dt.table} ${dt.fixed} ${styles.panelTable}`}>
                      <colgroup><col /><col className={styles.colAmount} /><col className={styles.colAction} /></colgroup>
                      <thead><tr><th scope="col">Alumno</th><th scope="col" className="sx-num">Tarifa</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
                      <tbody>
                        {overdueRows.map((row) => (
                          <tr key={row.studentId} className={styles.row} onClick={(event) => openRecord(event, row.studentId)} onAuxClick={(event) => openRecord(event, row.studentId)}>
                            <td className={dt.account}>
                              <Link to={`/students/${row.studentId}`} className={dt.personLink} aria-label={`Ver la ficha de ${row.fullName}`}>
                                <Person name={row.fullName} detail={feeContext(row.status, row.paidThrough, today)} />
                              </Link>
                            </td>
                            <td className="sx-num">{row.pricePer30DaysCents !== null ? <span className="sx-amount">{formatMoney(row.pricePer30DaysCents)}</span> : <span className={dt.muted}>—</span>}</td>
                            <td className={dt.act}>
                              <Button size="sm" icon="card" aria-label={`Registrar pago de ${row.fullName}`}
                                onClick={() => setRegistering({ student: { id: row.studentId, name: row.fullName } })}><span className={styles.actionText}>Registrar pago</span></Button>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
        </div>
        <div className={`sx-card ${styles.fixedCard}`}>
          <div className="sx-card-head">
            <div><h3>Últimos pagos</h3><p>Los {RECENT_COUNT} más recientes</p></div>
            <Link className={`sx-link ${styles.link}`} to="/payments?periodo=mes" aria-label="Ver todos los pagos del mes">Ver todos<Icon name="chevronRight" /></Link>
          </div>
          {latest.isError ? <p className={`${styles.empty} ${styles.listArea} ${styles.centered}`} role="alert">No pudimos cargar los últimos pagos. Probá de nuevo en un momento.</p>
            : !latest.data ? <SkeletonList />
              : latest.data.items.length === 0 ? <p className={`${styles.empty} ${styles.listArea} ${styles.centered}`}>Todavía no hay pagos registrados.</p>
                : (
                  <div className={`sx-table-scroll ${styles.listArea}`} data-testid="panel-list" tabIndex={0} role="region" aria-label="Lista de los últimos pagos">
                    <table className={`sx-table ${dt.table} ${dt.fixed} ${styles.panelTable} ${styles.recentTable}`}>
                      <colgroup><col /><col className={styles.colMethod} /><col className={styles.colAmount} /></colgroup>
                      <thead><tr><th scope="col">Alumno</th><th scope="col">Medio</th><th scope="col" className="sx-num">Monto</th></tr></thead>
                      <tbody>
                        {latest.data.items.map((item) => (
                          <tr key={item.id} className={styles.row} onClick={(event) => openRecord(event, item.studentId)} onAuxClick={(event) => openRecord(event, item.studentId)}>
                            <td className={styles.wrapPerson}>
                              <Link to={`/students/${item.studentId}`} className={dt.personLink} aria-label={`Ver la ficha de ${item.studentName}`}>
                                <Person name={item.studentName} detail={recentDetail(item, latest.data.businessDate)} />
                              </Link>
                            </td>
                            <td>{item.isVoid ? <Badge tone="danger">Anulado</Badge> : <MethodLabel method={item.method} />}</td>
                            <td className="sx-num"><span className="sx-amount">{formatMoney(item.amountCents)}</span></td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
        </div>
      </section>

      {students && students.activeWithoutAccount > 0 ? (
        <div className="sx-callout">
          <Icon name="infoCircle" />
          <span>
            <strong>{students.activeWithoutAccount === 1 ? '1 alumno activo todavía no usa la app.' : `${formatCount(students.activeWithoutAccount)} alumnos activos todavía no usan la app.`}</strong>{' '}
            Invitalos para que vean su rutina y el vencimiento de su cuota desde el celular. <Link className={`sx-link ${styles.link}`} to="/invitaciones">Ir a Invitaciones<Icon name="chevronRight" /></Link>
          </span>
        </div>
      ) : null}

      {actions.creating ? <StudentFormModal open mode="create" onClose={actions.closeCreate} onSubmit={actions.submitCreate} /> : null}
      {registering ? <RegisterPaymentModal open student={registering.student} onClose={() => setRegistering(null)} /> : null}
    </>
  );
}
