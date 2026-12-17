import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { ActionMenu, Avatar, Badge, Breadcrumbs, Button, EmptyState, FeeStatus, Icon, Skeleton, Tabs } from '@/components/ui';
import { RoutineTab } from '@/features/routines/components/RoutineTab';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import { CoverageCard, PaymentFactsCard, PaymentHistory, useStudentCoverage } from '@/features/payments/components/StudentPayments';
import { useAllTrainers } from '@/features/trainers/api';
import { formatDate } from '@/lib/format';
import { ApiError } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { displayEmail, fullName, useStudentProfile, useTrainerAssignment, type AppAccessState } from '../api';
import { APP_ACCESS_LABEL } from '../components/AppAccess';
import { AssignmentsCard } from '../components/AssignmentsCard';
import { DeactivateStudentModal } from '../components/DeactivateStudentModal';
import { StudentFormModal } from '../components/StudentFormModal';
import { StudentDniCard } from '../components/StudentDniCard';
import { useStudentActions } from '../useStudentActions';
import styles from './StudentProfile.module.css';

type Tab = 'summary' | 'payments' | 'routine';
const TAB_PARAM: Record<string, Tab> = { pagos: 'payments', rutina: 'routine' };

const FEE: Record<FeeStatus, { tone: 'success' | 'warning' | 'danger' | 'neutral'; label: string }> = {
  [FeeStatus.Current]: { tone: 'success', label: 'Cuota al día' }, [FeeStatus.ExpiringSoon]: { tone: 'warning', label: 'Cuota por vencer' },
  [FeeStatus.Expired]: { tone: 'danger', label: 'Cuota vencida' }, [FeeStatus.NoPayments]: { tone: 'neutral', label: 'Sin pagos' },
};
const APP_BADGE: Record<AppAccessState, { tone: 'success' | 'info' | 'neutral'; label: string }> = {
  Active: { tone: 'success', label: 'Usa la app' }, PendingInvitation: { tone: 'info', label: 'Invitación a la app enviada' },
  NoAccount: { tone: 'neutral', label: 'Sin cuenta en la app' }, Unavailable: { tone: 'neutral', label: 'App no disponible' },
};

/** Assigned coach in the header (GymAdmin only: the assignment endpoint is administrative). */
function HeroTrainer({ studentId }: { studentId: number }) {
  const assignment = useTrainerAssignment(studentId, true);
  const trainers = useAllTrainers(Boolean(assignment.data));
  if (assignment.data === undefined) return null;
  if (assignment.data === null) return <span><Icon name="userCheck" />Sin entrenador asignado</span>;
  const trainer = trainers.data?.find((item) => item.accountId === assignment.data);
  if (!trainers.data && !trainers.isError) return null;
  return <span><Icon name="userCheck" />{trainer ? `Entrenador: ${displayEmail(trainer.email)}` : 'Entrenador no disponible'}</span>;
}

/** Student ficha: header with actions, summary, payments (ledger, coverage, void) and the routine. */
export function StudentProfileScreen() {
  const { id } = useParams();
  const studentId = /^\d{1,10}$/.test(id ?? '') ? Number(id) : NaN;
  const navigate = useNavigate();
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const query = useStudentProfile(studentId);
  const actions = useStudentActions();
  const [params, setParams] = useSearchParams();
  const tab: Tab = TAB_PARAM[params.get('tab') ?? ''] ?? 'summary';
  const setTab = (next: Tab) => setParams((current) => {
    const nextParams = new URLSearchParams(current);
    if (next === 'summary') nextParams.delete('tab'); else nextParams.set('tab', next === 'payments' ? 'pagos' : 'rutina');
    return nextParams;
  }, { replace: true });
  const [registering, setRegistering] = useState(false);
  const queryClient = useQueryClient();
  // Payment registration lives in the payments feature; refresh the profile's cuota badge when its dialog closes.
  const closeRegister = () => { setRegistering(false); void queryClient.invalidateQueries({ queryKey: ['students', 'profile'] }); };
  const profile = query.data;
  const student = profile?.student;
  const coverage = useStudentCoverage(studentId);
  usePageTitle(student ? fullName(student) : 'Ficha del alumno');

  const status = query.error instanceof ApiError ? query.error.status : null;
  if (!Number.isSafeInteger(studentId) || studentId <= 0 || status === 404 || status === 403) {
    return (
      <>
        <Breadcrumbs items={[{ label: 'Alumnos', to: '/students' }, { label: 'Ficha no encontrada' }]} />
        <div className="sx-card">
          <EmptyState title={isAdmin ? 'No encontramos esta ficha' : 'No podés ver esta ficha'} art="search"
            action={<Button variant="primary" onClick={() => navigate('/students')}>Volver a Alumnos</Button>}>
            {isAdmin ? 'Puede que el enlace esté mal o que la ficha sea de otro gimnasio.'
              : 'Solo ves las fichas de los alumnos que tenés asignados. Si este alumno entrena con vos, pedile al administrador que te lo asigne.'}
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
  const fee = student ? FEE[student.paymentStatus] : null;
  const app = student ? APP_BADGE[student.appAccessState] : null;
  return (
    <>
      <Breadcrumbs items={[{ label: 'Alumnos', to: '/students' }, { label: student ? name : 'Cargando…' }]} />

      <section className={`sx-card ${styles.hero}`} aria-busy={!student || undefined}>
        {student && fee && app ? (
          <>
            <div className={styles.heroMain}>
              <Avatar name={name} size="xl" />
              <div>
                <h1 className={styles.name}>{name}</h1>
                <p className={styles.contact}>
                  <span><Icon name="mail" />{displayEmail(student.email)}</span>
                  {isAdmin ? <HeroTrainer studentId={studentId} />
                    : profile?.trainerAccountId === account.id ? <span><Icon name="userCheck" />Entrenador: vos</span> : null}
                  {profile?.registeredOn ? <span><Icon name="calendar" />Alumno desde {formatDate(profile.registeredOn)}</span> : null}
                </p>
                <div className={styles.badges}>
                  {student.activo ? <Badge tone="success">Ficha activa</Badge> : <Badge>Ficha inactiva</Badge>}
                  <Badge tone={fee.tone}>{fee.label}</Badge>
                  <Badge tone={app.tone}>{app.label}</Badge>
                </div>
              </div>
            </div>
            <div className={isAdmin ? `sx-actions ${styles.heroActions}` : 'sx-actions'}>
              {isAdmin ? <Button icon="edit" onClick={() => actions.openEdit(student)}>Editar ficha</Button> : null}
              {student.activo ? <Button variant="primary" icon="card" onClick={() => setRegistering(true)}>Registrar pago</Button> : null}
              {isAdmin ? (
                <ActionMenu label="Más acciones" triggerClassName={`sx-btn sx-btn--secondary sx-btn--icon ${styles.moreTrigger}`} actions={[
                  student.activo
                    ? { label: 'Desactivar ficha', icon: 'ban', danger: true, onSelect: () => actions.openDeactivate(student) }
                    : { label: 'Reactivar ficha', icon: 'rotate', onSelect: () => void actions.reactivate(student) },
                ]} />
              ) : null}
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
            <div className={styles.side}>
              <div className="sx-card">
                <div className="sx-card-head"><div><h3>Datos de la ficha</h3></div></div>
                <div className="sx-card-body">
                  {student ? (
                    <dl className="sx-summary">
                      <dt>Nombre</dt><dd>{student.nombre}</dd>
                      <dt>Apellido</dt><dd>{student.apellido}</dd>
                      <dt>Email</dt><dd style={{ overflowWrap: 'anywhere' }}>{displayEmail(student.email)}</dd>
                      <dt>Estado</dt><dd>{student.activo ? 'Activa' : 'Inactiva'}</dd>
                      <dt>App</dt><dd>{APP_ACCESS_LABEL[student.appAccessState]}</dd>
                      <dt>Alta</dt><dd>{profile?.registeredOn ? formatDate(profile.registeredOn) : 'Sin registro'}</dd>
                      {isAdmin ? null : <><dt>Plan</dt><dd>{profile?.plan?.name ?? 'Sin plan asignado'}</dd></>}
                    </dl>
                  ) : <div className={styles.skelText}><Skeleton width="100%" height={12} /><Skeleton width="80%" height={12} /><Skeleton width="90%" height={12} /></div>}
                </div>
              </div>
              {isAdmin && student ? <AssignmentsCard studentId={studentId} studentName={name} /> : null}
              {isAdmin && student ? <StudentDniCard key={studentId} studentId={studentId} /> : null}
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
              <PaymentFactsCard latest={coverage.latest} payments={coverage.payments} complete={coverage.loaded && !coverage.history.hasNextPage} today={coverage.today} planName={profile?.plan?.name ?? null} />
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
      {registering && student ? <RegisterPaymentModal open student={{ id: student.id, name }} onClose={closeRegister} /> : null}
      <DeactivateStudentModal student={actions.deactivating} busy={actions.deactivateBusy}
        onCancel={actions.closeDeactivate} onConfirm={() => void actions.confirmDeactivate()} />
    </>
  );
}
