import { Link } from 'react-router-dom';
import dt from '@/components/ui/DataTable.module.css';
import { Button, EmptyState, Icon, MetricCard, Person, Skeleton } from '@/components/ui';
import type { IconName } from '@/components/ui/Icon';
import { useCurrentGymName } from '@/features/memberships/api';
import { displayEmail, fullName, useRoster, useRosterCount } from '@/features/students/api';
import { AppAccess } from '@/features/students/components/AppAccess';
import { businessToday, longDate } from '@/lib/dates';
import { formatCount } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useOpenRecord } from '../useOpenRecord';
import styles from './Dashboard.module.css';

const LIST_SIZE = 5;
const QUICK_LINKS: { to: string; icon: IconName; label: string; detail: string }[] = [
  { to: '/students', icon: 'users', label: 'Mis alumnos', detail: 'Fichas, rutinas y estado en el sistema' },
  { to: '/videos', icon: 'video', label: 'Biblioteca de videos', detail: 'Videos para sumar a las rutinas' },
  { to: '/recepcion', icon: 'scan', label: 'Check-in', detail: 'Registrar la entrada de un alumno' },
];

/** Trainer panel: assigned-student aggregates from the trainer-scoped roster (GET /api/students/roster); no payment data. */
export function TrainerDashboardScreen() {
  usePageTitle('Panel');
  const today = businessToday();
  const gymName = useCurrentGymName();
  const openRecord = useOpenRecord();
  const active = useRosterCount('active');
  const review = useRoster({ page: 1, pageSize: LIST_SIZE, filter: 'active', routineReviewDue: true });
  const noApp = useRoster({ page: 1, pageSize: LIST_SIZE, filter: 'active', appAccess: 'NoAccount' });

  const count = (value: number | undefined) => (value !== undefined ? formatCount(value) : <Skeleton width={80} height={28} />);
  const reviewTotal = review.data?.totalCount;
  const noAppTotal = noApp.data?.totalCount;
  const failed = active.isError && review.isError && noApp.isError;

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Panel</h1><p>{longDate(today)}.{gymName ? ` Tus alumnos en ${gymName}.` : ''}</p></div>
      </div>

      {failed ? (
        <div className="sx-card">
          <EmptyState title="No pudimos cargar el panel" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => { void active.refetch(); void review.refetch(); void noApp.refetch(); }}>Probar de nuevo</Button>}>
            Revisá tu conexión y probá de nuevo. Tus datos están bien.
          </EmptyState>
        </div>
      ) : null}

      <section className={styles.g3} aria-label="Resumen de tus alumnos">
        <MetricCard brand label="Alumnos activos asignados" value={count(active.data)}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/students?estado=activas">Ver alumnos<Icon name="chevronRight" /></Link></small>} />
        <MetricCard label="Rutinas por revisar" value={count(reviewTotal)}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/students?rutinas=por-revisar">Ver la lista<Icon name="chevronRight" /></Link></small>} />
        <MetricCard label="Sin cuenta en la app" value={count(noAppTotal)}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/students?estado=activas&app=sin-cuenta">Ver la lista<Icon name="chevronRight" /></Link></small>} />
      </section>

      <section className={styles.grid2b}>
        <div className="sx-card">
          <div className="sx-card-head">
            <div><h3>Rutinas por revisar</h3><p>Alumnos activos con la fecha de revisión cumplida.</p></div>
            {reviewTotal ? <Link className={`sx-link ${styles.link}`} to="/students?rutinas=por-revisar">{reviewTotal === 1 ? 'Ver la lista' : `Ver las ${formatCount(reviewTotal)}`}<Icon name="chevronRight" /></Link> : null}
          </div>
          {review.isError ? <p className={styles.empty} role="alert">No pudimos cargar las rutinas por revisar. Probá de nuevo en un momento.</p>
            : !review.data ? <PanelSkeleton />
              : review.data.items.length === 0 ? (
                <p className={styles.empty}>
                  {active.data === 0 ? 'Todavía no tenés alumnos asignados. El administrador del gimnasio te los asigna desde la ficha de cada uno.' : 'No tenés rutinas por revisar. Todas están al día.'}
                </p>
              ) : (
                <div className="sx-table-scroll">
                  <table className={`sx-table ${dt.table} ${dt.fixed} ${styles.panelTable}`}>
                    <colgroup><col /><col className={styles.colAction} /></colgroup>
                    <thead><tr><th scope="col">Alumno</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
                    <tbody>
                      {review.data.items.map((student) => {
                        const name = fullName(student);
                        return (
                          <tr key={student.id} className={styles.row} onClick={(event) => openRecord(event, student.id)} onAuxClick={(event) => openRecord(event, student.id)}>
                            <td className={dt.account}>
                              <Link to={`/students/${student.id}`} className={dt.personLink} aria-label={`Ver la ficha de ${name}`}>
                                <Person name={name} detail={displayEmail(student.email)} />
                              </Link>
                            </td>
                            <td className={dt.act}>
                              <Link className="sx-btn sx-btn--secondary sx-btn--sm" to={`/students/${student.id}/rutina`} aria-label={`Editar la rutina de ${name}`}>
                                <Icon name="dumbbell" /><span className={styles.actionText}>Editar rutina</span>
                              </Link>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
        </div>
        <div className="sx-card">
          <div className="sx-card-head"><div><h3>Accesos rápidos</h3><p>Lo que más usás en el día.</p></div></div>
          <ul className={styles.quickLinks}>
            {QUICK_LINKS.map((link) => (
              <li key={link.to}>
                <Link to={link.to} className={styles.quickLink}>
                  <Icon name={link.icon} />
                  <span><strong>{link.label}</strong><small>{link.detail}</small></span>
                  <Icon name="chevronRight" />
                </Link>
              </li>
            ))}
          </ul>
        </div>
      </section>

      <div className={`sx-card ${styles.inlineHead}`}>
        <div className="sx-card-head">
          <div><h3>Alumnos sin cuenta en la app</h3><p>Todavía no pueden ver su rutina desde el celular.</p></div>
          {noAppTotal ? <Link className={`sx-link ${styles.link}`} to="/students?estado=activas&app=sin-cuenta">{noAppTotal === 1 ? 'Ver la lista' : `Ver los ${formatCount(noAppTotal)}`}<Icon name="chevronRight" /></Link> : null}
        </div>
        {noApp.isError ? <p className={styles.empty} role="alert">No pudimos cargar a los alumnos sin cuenta. Probá de nuevo en un momento.</p>
          : !noApp.data ? <PanelSkeleton />
            : noApp.data.items.length === 0 ? <p className={styles.empty}>Todos tus alumnos activos ya tienen cuenta o una invitación en curso.</p>
              : (
                <div className="sx-table-scroll">
                  <table className={`sx-table ${dt.table} ${dt.fixed} ${styles.panelTable}`}>
                    <colgroup><col /><col className={styles.colState} /></colgroup>
                    <thead><tr><th scope="col">Alumno</th><th scope="col">Estado en sistema</th></tr></thead>
                    <tbody>
                      {noApp.data.items.map((student) => {
                        const name = fullName(student);
                        return (
                          <tr key={student.id} className={styles.row} onClick={(event) => openRecord(event, student.id)} onAuxClick={(event) => openRecord(event, student.id)}>
                            <td className={dt.account}>
                              <Link to={`/students/${student.id}`} className={dt.personLink} aria-label={`Ver la ficha de ${name}`}>
                                <Person name={name} detail={displayEmail(student.email)} />
                              </Link>
                            </td>
                            <td><AppAccess state={student.appAccessState} /></td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
      </div>
    </>
  );
}

function PanelSkeleton() {
  return (
    <div className={styles.skelRows} aria-hidden="true">
      {[0, 1, 2].map((row) => <Skeleton key={row} width="100%" height={32} />)}
    </div>
  );
}
