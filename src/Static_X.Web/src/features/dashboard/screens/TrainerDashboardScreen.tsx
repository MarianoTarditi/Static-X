import { Link } from 'react-router-dom';
import dt from '@/components/ui/DataTable.module.css';
import { Button, EmptyState, Icon, MetricCard, Person, Skeleton } from '@/components/ui';
import type { IconName } from '@/components/ui/Icon';
import { Action, Module } from '@/features/access-control/api';
import { PermissionsError } from '@/features/access-control/components/RequirePermission';
import { useCan, type Permissions } from '@/features/access-control/useCan';
import { useCurrentGymName } from '@/features/memberships/api';
import { displayEmail, fullName, useRoster, useRosterCount } from '@/features/students/api';
import { AppAccess } from '@/features/students/components/AppAccess';
import { businessToday, longDate } from '@/lib/dates';
import { formatCount } from '@/lib/format';
import { usePageTitle } from '@/lib/usePageTitle';
import { useOpenRecord } from '../useOpenRecord';
import styles from './Dashboard.module.css';

const LIST_SIZE = 5;

/** Sections the trainer can open, described by what they can do there. */
function quickLinks(can: Permissions['can']): { to: string; icon: IconName; label: string; detail: string }[] {
  const links: { to: string; icon: IconName; label: string; detail: string; module: number }[] = [
    { to: '/students', icon: 'users', label: 'Alumnos', module: Module.Students, detail: 'Fichas y estado en el sistema' },
    { to: '/recepcion', icon: 'scan', label: 'Check-in', module: Module.Reception,
      detail: can(Module.Reception, Action.Create) ? 'Registrar la entrada de un alumno' : 'Quién entró hoy' },
    { to: '/payments', icon: 'card', label: 'Cobros', module: Module.Payments,
      detail: can(Module.Payments, Action.Create) ? 'Cuotas y registro de pagos' : 'Estado de las cuotas' },
    { to: '/invitaciones', icon: 'userCheck', label: 'Invitaciones', module: Module.Invitations, detail: 'Cuentas e invitaciones de los alumnos' },
    { to: '/auditoria', icon: 'eye', label: 'Auditoría', module: Module.Audit, detail: 'Cobros, sesiones y eventos' },
  ];
  return links.filter((link) => can(link.module, Action.View));
}

/** Trainer panel: only the sections their permissions allow. Student aggregates come from the staff roster (GET /api/students/roster); no payment data. */
export function TrainerDashboardScreen() {
  usePageTitle('Panel');
  const today = businessToday();
  const gymName = useCurrentGymName();
  const openRecord = useOpenRecord();
  const { can, pending, failed: permissionsFailed, retry } = useCan();
  const students = can(Module.Students, Action.View);
  const routines = students && can(Module.Routines, Action.View);
  const links = quickLinks(can);
  const active = useRosterCount('active', undefined, undefined, undefined, students);
  const review = useRoster({ page: 1, pageSize: LIST_SIZE, filter: 'active', routineReviewDue: true }, routines);
  const noApp = useRoster({ page: 1, pageSize: LIST_SIZE, filter: 'active', appAccess: 'NoAccount' }, students);

  const count = (value: number | undefined) => (value !== undefined ? formatCount(value) : <Skeleton width={80} height={28} />);
  const reviewTotal = review.data?.totalCount;
  const noAppTotal = noApp.data?.totalCount;
  const failed = active.isError && (!routines || review.isError) && noApp.isError;

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Panel</h1><p>{longDate(today)}.{gymName ? students ? ` Los alumnos de ${gymName}.` : ` ${gymName}.` : ''}</p></div>
      </div>

      {failed ? (
        <div className="sx-card">
          <EmptyState title="No pudimos cargar el panel" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => { void active.refetch(); void review.refetch(); void noApp.refetch(); }}>Probar de nuevo</Button>}>
            Revisá tu conexión y probá de nuevo. Tus datos están bien.
          </EmptyState>
        </div>
      ) : null}

      {pending ? <div className="sx-card" role="status" aria-label="Cargando el panel"><PanelSkeleton /></div>
        : permissionsFailed ? <PermissionsError onRetry={retry} />
          : links.length === 0 ? (
            <div className="sx-card">
              <EmptyState title="Todavía no tenés secciones habilitadas">
                Pedile a un administrador del gimnasio que te asigne un grupo con los permisos que necesitás.
              </EmptyState>
            </div>
          ) : null}

      {students ? <section className={routines ? styles.g3 : styles.g2} aria-label="Resumen de los alumnos">
        <MetricCard brand label="Alumnos activos" value={count(active.data)}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/students?estado=activas">Ver alumnos<Icon name="chevronRight" /></Link></small>} />
        {routines ? <MetricCard label="Rutinas por revisar" value={count(reviewTotal)}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/students?rutinas=por-revisar">Ver la lista<Icon name="chevronRight" /></Link></small>} /> : null}
        <MetricCard label="Sin cuenta en la app" value={count(noAppTotal)}
          context={<small><Link className={`sx-link ${styles.link} ${styles.metricLink}`} to="/fichas?estado=activas&app=sin-cuenta">Ver la lista<Icon name="chevronRight" /></Link></small>} />
      </section> : null}

      {links.length > 0 ? <section className={routines ? styles.grid2b : undefined}>
        {routines ? <div className="sx-card">
          <div className="sx-card-head">
            <div><h3>Rutinas por revisar</h3><p>Alumnos activos con la fecha de revisión cumplida.</p></div>
            {reviewTotal ? <Link className={`sx-link ${styles.link}`} to="/students?rutinas=por-revisar">{reviewTotal === 1 ? 'Ver la lista' : `Ver las ${formatCount(reviewTotal)}`}<Icon name="chevronRight" /></Link> : null}
          </div>
          {review.isError ? <p className={styles.empty} role="alert">No pudimos cargar las rutinas por revisar. Probá de nuevo en un momento.</p>
            : !review.data ? <PanelSkeleton />
              : review.data.items.length === 0 ? (
                <p className={styles.empty}>
                  {active.data === 0 ? 'Todavía no hay alumnos activos en el gimnasio.' : 'No tenés rutinas por revisar. Todas están al día.'}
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
                              <Link className="sx-btn sx-btn--secondary sx-btn--sm" to={`/students/${student.id}?tab=rutina`} aria-label={`Ver las rutinas de ${name}`}>
                                <Icon name="dumbbell" /><span className={styles.actionText}>Ver rutinas</span>
                              </Link>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
        </div> : null}
        <div className="sx-card">
          <div className="sx-card-head"><div><h3>Accesos rápidos</h3><p>Las secciones que tenés habilitadas.</p></div></div>
          <ul className={styles.quickLinks}>
            {links.map((link) => (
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
      </section> : null}

      {students ? <div className={`sx-card ${styles.inlineHead}`}>
        <div className="sx-card-head">
          <div><h3>Alumnos sin cuenta en la app</h3><p>Todavía no pueden ver su rutina desde el celular.</p></div>
          {noAppTotal ? <Link className={`sx-link ${styles.link}`} to="/fichas?estado=activas&app=sin-cuenta">{noAppTotal === 1 ? 'Ver la lista' : `Ver los ${formatCount(noAppTotal)}`}<Icon name="chevronRight" /></Link> : null}
        </div>
        {noApp.isError ? <p className={styles.empty} role="alert">No pudimos cargar a los alumnos sin cuenta. Probá de nuevo en un momento.</p>
          : !noApp.data ? <PanelSkeleton />
            : noApp.data.items.length === 0 ? <p className={styles.empty}>Todos los alumnos activos ya tienen cuenta o una invitación en curso.</p>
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
      </div> : null}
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
