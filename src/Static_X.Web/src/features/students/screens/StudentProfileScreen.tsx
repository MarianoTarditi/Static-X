import { useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { ActionMenu, Avatar, Badge, Breadcrumbs, Button, EmptyState, FeeBadge, FeeStatus, Icon, Skeleton, Tabs } from '@/components/ui';
import { RoutineTab } from '@/features/routines/components/RoutineTab';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import { CoverageCard, PaymentFactsCard, PaymentHistory, useStudentCoverage } from '@/features/payments/components/StudentPayments';
import { ApiError } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { displayEmail, fullName, useStudent } from '../api';
import { DeactivateStudentModal } from '../components/DeactivateStudentModal';
import { StudentFormModal } from '../components/StudentFormModal';
import { useStudentActions } from '../useStudentActions';
import styles from './StudentProfile.module.css';

type Tab = 'summary' | 'payments' | 'routine';
const TAB_PARAM: Record<string, Tab> = { pagos: 'payments', rutina: 'routine' };

const FEE_LABEL: Record<FeeStatus, string> = {
  [FeeStatus.Current]: 'Cuota al día', [FeeStatus.ExpiringSoon]: 'Cuota por vencer', [FeeStatus.Expired]: 'Cuota vencida', [FeeStatus.NoPayments]: 'Sin pagos',
};

/** Student ficha: header with actions, summary, payments (ledger, coverage, void) and the routine. */
export function StudentProfileScreen() {
  const { id } = useParams();
  const studentId = /^\d{1,10}$/.test(id ?? '') ? Number(id) : NaN;
  const navigate = useNavigate();
  const query = useStudent(studentId);
  const actions = useStudentActions();
  const [params, setParams] = useSearchParams();
  const tab: Tab = TAB_PARAM[params.get('tab') ?? ''] ?? 'summary';
  const setTab = (next: Tab) => setParams((current) => {
    const nextParams = new URLSearchParams(current);
    if (next === 'summary') nextParams.delete('tab'); else nextParams.set('tab', next === 'payments' ? 'pagos' : 'rutina');
    return nextParams;
  }, { replace: true });
  const [registering, setRegistering] = useState(false);
  const student = query.data;
  const coverage = useStudentCoverage(studentId);
  usePageTitle(student ? fullName(student) : 'Ficha del alumno');

  if (!Number.isSafeInteger(studentId) || studentId <= 0 || (query.error instanceof ApiError && query.error.status === 404)) {
    return (
      <>
        <Breadcrumbs items={[{ label: 'Alumnos', to: '/students' }, { label: 'Ficha no encontrada' }]} />
        <div className="sx-card">
          <EmptyState title="No encontramos esta ficha" art="search" action={<Button variant="primary" onClick={() => navigate('/students')}>Volver a Alumnos</Button>}>
            Puede que el enlace esté mal o que la ficha sea de otro gimnasio.
          </EmptyState>
        </div>
      </>
    );
  }

  if (query.isError) {
    return (
      <div className="sx-card">
        <EmptyState title="No pudimos cargar la ficha" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void query.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo. Los datos del alumno están bien.
        </EmptyState>
      </div>
    );
  }

  const name = student ? fullName(student) : '';
  return (
    <>
      <Breadcrumbs items={[{ label: 'Alumnos', to: '/students' }, { label: student ? name : 'Cargando…' }]} />

      <section className={`sx-card ${styles.hero}`} aria-busy={!student || undefined}>
        {student ? (
          <>
            <div className={styles.heroMain}>
              <Avatar name={name} size="xl" />
              <div>
                <h1 className={styles.name}>{name}</h1>
                <p className={styles.contact}><span><Icon name="mail" />{displayEmail(student.email)}</span></p>
                <div className={styles.badges}>
                  {student.activo ? <Badge tone="success">Ficha activa</Badge> : <Badge>Ficha inactiva</Badge>}
                  {coverage.status !== null ? (
                    coverage.status === FeeStatus.NoPayments ? <FeeBadge status={coverage.status} />
                      : <Badge tone={coverage.status === FeeStatus.Current ? 'success' : coverage.status === FeeStatus.ExpiringSoon ? 'warning' : 'danger'}>{FEE_LABEL[coverage.status]}</Badge>
                  ) : null}
                </div>
              </div>
            </div>
            <div className="sx-actions">
              <Button icon="edit" onClick={() => actions.openEdit(student)}>Editar ficha</Button>
              {student.activo ? <Button variant="primary" icon="card" onClick={() => setRegistering(true)}>Registrar pago</Button> : null}
              <ActionMenu label="Más acciones" triggerClassName={`sx-btn sx-btn--secondary sx-btn--icon ${styles.moreTrigger}`} actions={[
                student.activo
                  ? { label: 'Desactivar ficha', icon: 'ban', danger: true, onSelect: () => actions.openDeactivate(student) }
                  : { label: 'Reactivar ficha', icon: 'rotate', onSelect: () => void actions.reactivate(student) },
              ]} />
            </div>
          </>
        ) : (
          <div className={styles.heroMain}>
            <Skeleton circle width={96} height={96} />
            <div className={styles.skelText}><Skeleton width={260} height={32} /><Skeleton width={200} height={12} /><Skeleton width={96} height={22} /></div>
          </div>
        )}
      </section>

      <Tabs label="Secciones de la ficha" active={tab} onChange={(next) => setTab(next as Tab)}
        items={[{ id: 'summary', label: 'Resumen' }, { id: 'payments', label: 'Pagos' }, { id: 'routine', label: 'Rutina' }]} />

      <div role="tabpanel" aria-label={tab === 'summary' ? 'Resumen' : tab === 'payments' ? 'Pagos' : 'Rutina'} className={styles.panel}>
        {tab === 'summary' ? (
          <section className={styles.cols}>
            <div className="sx-card">
              <div className="sx-card-head"><div><h3>Datos de la ficha</h3></div></div>
              <div className="sx-card-body">
                {student ? (
                  <dl className="sx-summary">
                    <dt>Nombre</dt><dd>{student.nombre}</dd>
                    <dt>Apellido</dt><dd>{student.apellido}</dd>
                    <dt>Email</dt><dd style={{ overflowWrap: 'anywhere' }}>{displayEmail(student.email)}</dd>
                    <dt>Estado</dt><dd>{student.activo ? 'Activa' : 'Inactiva'}</dd>
                  </dl>
                ) : <div className={styles.skelText}><Skeleton width="100%" height={12} /><Skeleton width="80%" height={12} /><Skeleton width="90%" height={12} /></div>}
              </div>
            </div>
            <div className={styles.side}>
              <CoverageCard latest={coverage.latest} status={coverage.status} today={coverage.today} loaded={coverage.loaded} />
              {coverage.loaded ? (
                <Button className={styles.sideLink} variant="ghost" icon="receipt" onClick={() => setTab('payments')}>Ver el historial de pagos</Button>
              ) : null}
            </div>
          </section>
        ) : tab === 'payments' ? (
          <section className={styles.cols}>
            <div className={styles.side}>
              <CoverageCard latest={coverage.latest} status={coverage.status} today={coverage.today} loaded={coverage.loaded} />
              <PaymentFactsCard latest={coverage.latest} payments={coverage.payments} complete={coverage.loaded && !coverage.history.hasNextPage} today={coverage.today} />
            </div>
            <PaymentHistory studentId={studentId} studentName={name} coverage={coverage} />
          </section>
        ) : (
          <RoutineTab studentId={studentId} studentActive={student?.activo ?? false} />
        )}
      </div>

      {actions.editing ? (
        <StudentFormModal key={actions.editing.id} open mode="edit" initial={actions.editInitial} onClose={actions.closeEdit} onSubmit={actions.submitEdit} />
      ) : null}
      {registering && student ? <RegisterPaymentModal open student={{ id: student.id, name }} onClose={() => setRegistering(false)} /> : null}
      <DeactivateStudentModal student={actions.deactivating} busy={actions.deactivateBusy}
        onCancel={actions.closeDeactivate} onConfirm={() => void actions.confirmDeactivate()} />
    </>
  );
}
