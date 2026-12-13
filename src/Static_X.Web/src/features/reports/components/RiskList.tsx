import { useId, useState } from 'react';
import { Link } from 'react-router-dom';
import { Avatar, Button, EmptyState, FeeBadge, FeeStatus, Icon, Pagination, Skeleton } from '@/components/ui';
import { businessToday, daysBetween } from '@/lib/dates';
import { formatCount, formatDate } from '@/lib/format';
import { errorMessage } from '@/lib/http';
import { paidThroughFrom } from '@/features/payments/fees';
import { useDropoutRisk, type DropoutRiskItem } from '../api';
import styles from './Reports.module.css';

const PREVIEW_SIZE = 5;
const PAGE_SIZE = 20;

/** "hace 19 días", "Ayer", "Hoy" or "Sin ingresos". */
function lastVisit(value: string | null, today: string): string {
  if (!value) return 'Sin ingresos';
  const days = daysBetween(value, today);
  if (days <= 0) return 'Hoy';
  if (days === 1) return 'Ayer';
  return `hace ${formatCount(days)} días`;
}

/** Fixed explanation from the server's risk policy, plus the coverage end when the cuota needs attention. */
function reason(item: DropoutRiskItem): string {
  const base = item.riskLevel === 'high'
    ? 'No registró ingresos en los últimos 14 días completos.'
    : 'Sus ingresos bajaron al menos a la mitad respecto de los 14 días anteriores.';
  const covered = item.coverageEndExclusive && (item.paymentStatus === FeeStatus.Expired || item.paymentStatus === FeeStatus.ExpiringSoon)
    ? ` Cuota cubierta hasta el ${formatDate(paidThroughFrom(item.coverageEndExclusive), { short: true })}.`
    : '';
  return base + covered;
}

/** Four weekly bars (oldest first) scaled to the student's own busiest week, with the counts as text. */
function WeeklySignal({ weeks }: { weeks: number[] }) {
  const max = Math.max(1, ...weeks);
  return (
    <span className={styles.sigc}>
      <span className={styles.sig} aria-hidden="true">
        {weeks.map((value, index) => <span key={index} style={{ height: `${Math.max(2, Math.round((value / max) * 20))}px`, opacity: 0.4 + index * 0.2 }} />)}
      </span>
      <span className={`sx-meta ${styles.sigText}`}>
        <span className="visually-hidden">Ingresos por semana, de la más antigua a la más reciente: </span>{weeks.map(formatCount).join(', ')}
      </span>
    </span>
  );
}

/**
 * "Riesgo de baja": active fichas whose admitted visits dropped over the last 28 completed days
 * (GET /api/students/dropout-risk/report), high alerts first, each linking to the student's ficha.
 */
export function RiskList() {
  const titleId = useId();
  const [expanded, setExpanded] = useState(false);
  const [page, setPage] = useState(1);
  const pageSize = expanded ? PAGE_SIZE : PREVIEW_SIZE;
  const query = useDropoutRisk(expanded ? page : 1, pageSize);
  const data = query.data;
  const today = businessToday();
  const total = data?.totalCount ?? 0;

  return (
    <section className={`sx-table-wrap ${styles.risk}`} aria-labelledby={titleId}>
      <div className="sx-card-head">
        <div>
          <h3 id={titleId}>Riesgo de baja</h3>
          <p>{data
            ? total ? `${formatCount(total)} ${total === 1 ? 'alumno viene' : 'alumnos vienen'} menos o dejaron de venir. ` : ''
            : ''}Compara los ingresos de los últimos 14 días completos con los 14 anteriores.</p>
          {data ? <p>Período evaluado: del {formatDate(data.from)} al {formatDate(data.to)}.</p> : null}
        </div>
      </div>
      {query.isError && !data ? (
        <EmptyState title="No pudimos cargar el riesgo de baja" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void query.refetch()}>Probar de nuevo</Button>}>{errorMessage(query.error)}</EmptyState>
      ) : !data ? (
        <div className={styles.riskLoading} aria-busy="true">{[0, 1, 2].map((row) => <Skeleton key={row} width="100%" height={36} />)}</div>
      ) : !data.items.length ? (
        <EmptyState title="Nadie viene menos por ahora">Cuando un alumno deje de venir o baje sus ingresos a la mitad, aparece acá.</EmptyState>
      ) : (
        <>
          <div className="sx-table-scroll">
            <table className="sx-table">
              <caption className="visually-hidden">Alumnos con riesgo de baja</caption>
              <thead>
                <tr><th scope="col">Alumno</th><th scope="col">Riesgo</th><th scope="col">Último ingreso</th><th scope="col">Ingresos por semana</th>
                  <th scope="col">Cuota</th><th scope="col">Por qué</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr>
              </thead>
              <tbody>
                {data.items.map((item) => (
                  <tr key={item.studentId}>
                    <td>
                      <span className="sx-person"><Avatar name={item.studentName} size="sm" />
                        <span><strong><Link to={`/students/${item.studentId}`} className={styles.personLink}>{item.studentName}</Link></strong></span></span>
                    </td>
                    <td>
                      <span className={`${styles.lvl} ${item.riskLevel === 'high' ? styles.hi : styles.md}`}>
                        <Icon name={item.riskLevel === 'high' ? 'alert' : 'triangle'} />{item.riskLevel === 'high' ? 'Alto' : 'Medio'}
                      </span>
                    </td>
                    <td className="sx-num">{lastVisit(item.lastVisitDate, today)}</td>
                    <td><WeeklySignal weeks={item.weeklyVisits} /></td>
                    <td><FeeBadge status={item.paymentStatus} /></td>
                    <td className={styles.why}>{reason(item)}</td>
                    <td className={styles.act}>
                      <Link className="sx-btn sx-btn--secondary sx-btn--sm" to={`/students/${item.studentId}`} aria-label={`Ver la ficha de ${item.studentName}`}>Ver ficha</Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {expanded ? (
            total > PAGE_SIZE ? <div className="sx-card-foot"><Pagination page={page} pageSize={PAGE_SIZE} totalCount={total} noun="alumnos" onPageChange={setPage} /></div> : null
          ) : total > PREVIEW_SIZE ? (
            <div className="sx-card-foot">
              <span className="sx-meta">Mostrando {formatCount(data.items.length)} de {formatCount(total)}</span>
              <Button variant="ghost" size="sm" onClick={() => { setPage(1); setExpanded(true); }}>Ver todos<Icon name="chevronRight" /></Button>
            </div>
          ) : null}
        </>
      )}
    </section>
  );
}
