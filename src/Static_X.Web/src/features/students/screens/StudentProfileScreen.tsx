import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { ActionMenu, Avatar, Badge, Button, EmptyState, FeeStatus, Icon, Skeleton, Tabs } from '@/components/ui';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { RoutineTab } from '@/features/routines/components/RoutineTab';
import { RegisterPaymentModal } from '@/features/payments/components/RegisterPaymentModal';
import { CoverageCard, PaymentFactsCard, PaymentHistory, useStudentCoverage } from '@/features/payments/components/StudentPayments';
import { useAllTrainers } from '@/features/trainers/api';
import { formatDate } from '@/lib/format';
import { ApiError } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { canDeleteFicha, canReactivateStudent, canUnenroll, displayEmail, fullName, useStudentDniStatus, useStudentProfile, useTrainerAssignment, type AppAccessState } from '../api';
import { APP_ACCESS_LABEL } from '../components/AppAccess';
import { AssignmentsCard } from '../components/AssignmentsCard';
import { DeactivateStudentDialog, DeleteStudentDialog, ReactivateStudentDialog, UnenrollStudentDialog } from '../components/StudentConfirmDialogs';
import { StudentFormModal } from '../components/StudentFormModal';
import { useStudentActions } from '../useStudentActions';
import styles from './StudentProfile.module.css';

type Tab = 'summary' | 'payments' | 'routine';
const TAB_PARAM: Record<string, Tab> = { pagos: 'payments', rutina: 'routine' };

const FEE: Record<FeeStatus, { tone: 'success' | 'warning' | 'danger' | 'neutral'; label: string }> = {
  [FeeStatus.Current]: { tone: 'success', label: 'Cuota al día' }, [FeeStatus.ExpiringSoon]: { tone: 'warning', label: 'Cuota por vencer' },
  [FeeStatus.Expired]: { tone: 'danger', label: 'Cuota vencida' }, [FeeStatus.NoPayments]: { tone: 'neutral', label: 'Sin pagos' },
};
const APP_BADGE: Record<AppAccessState, { tone: 'success' | 'info' | 'warning' | 'neutral'; label: string }> = {
  Active: { tone: 'success', label: 'Usa la app' }, PendingInvitation: { tone: 'info', label: 'Invitación a la app enviada' },
  NoAccount: { tone: 'neutral', label: 'Sin cuenta en la app' }, InactiveFicha: { tone: 'neutral', label: 'Ficha inactiva' },
  AccessSuspended: { tone: 'warning', label: 'Acceso a la app suspendido' }, InvitationExpired: { tone: 'warning', label: 'Invitación a la app vencida' },
};

const UNENROLLED_BADGE = { tone: 'warning' as const, label: 'Dado de baja' };

/** GymAdmin only: flags a ficha without DNI, which cannot check in at reception by DNI. */
function HeroDniBadge({ studentId }: { studentId: number }) {
  const status = useStudentDniStatus(studentId);
  return status.data === false ? <Badge tone="warning">Sin DNI</Badge> : null;
}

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

/** Student ficha: header with actions, summary, payments (ledger, coverage, void) and the routine; each tab needs its module's permission. */
export function StudentProfileScreen() {
  const { id } = useParams();
  const studentId = /^\d{1,10}$/.test(id ?? '') ? Number(id) : NaN;
  const navigate = useNavigate();
  /** Returns to the previous screen, or to the roster when the record was opened directly. */
  const goBack = () => { if ((window.history.state as { idx?: number } | null)?.idx) navigate(-1); else navigate('/students'); };
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const { can } = useCan();
  const seesPayments = can(Module.Payments, Action.View);
  const tabs: Array<{ id: Tab; label: string }> = [
    { id: 'summary', label: 'Resumen' },
    ...(seesPayments ? [{ id: 'payments' as const, label: 'Pagos' }] : []),
    ...(can(Module.Routines, Action.View) ? [{ id: 'routine' as const, label: 'Rutina' }] : []),
  ];
  const query = useStudentProfile(studentId);
  // A deleted ficha has no profile anymore: return to Fichas.
  const actions = useStudentActions({ onDeleted: () => navigate('/fichas', { replace: true }) });
  const [params, setParams] = useSearchParams();
  const requestedTab = TAB_PARAM[params.get('tab') ?? ''];
  const tab: Tab = tabs.find((item) => item.id === requestedTab)?.id ?? 'summary';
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
  const coverage = useStudentCoverage(studentId, seesPayments);
  usePageTitle(student ? fullName(student) : 'Ficha del alumno');

  const status = query.error instanceof ApiError ? query.error.status : null;
  if (!Number.isSafeInteger(studentId) || studentId <= 0 || status === 404 || status === 403) {
    return (
      <>
        <BackButton onClick={goBack} />
        <div className="sx-card">
          <EmptyState title={isAdmin ? 'No encontramos esta ficha' : 'No podés ver esta ficha'} art="search"
            action={<Button variant="primary" onClick={() => navigate('/students')}>Volver a Alumnos</Button>}>
            {isAdmin ? 'Puede que el enlace esté mal o que la ficha sea de otro gimnasio.'
              : 'Puede que el enlace esté mal, que la ficha sea de otro gimnasio o que tu acceso haya cambiado.'}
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
  // A registered student's ficha is never inactive: a suspended registered student reads «Dado de baja».
  const app = !student ? null : student.registered && canReactivateStudent(student) ? UNENROLLED_BADGE : APP_BADGE[student.appAccessState];
  return (
    <>
      <BackButton onClick={goBack} />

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
                  {student.registered ? null : student.activo ? <Badge tone="success">Ficha activa</Badge> : <Badge>Ficha inactiva</Badge>}
                  <Badge tone={fee.tone}>{fee.label}</Badge>
                  <Badge tone={app.tone}>{app.label}</Badge>
                  {isAdmin ? <HeroDniBadge studentId={studentId} /> : null}
                </div>
              </div>
            </div>
            <div className={isAdmin ? `sx-actions ${styles.heroActions}` : 'sx-actions'}>
              {isAdmin ? <Button icon="edit" onClick={() => actions.openEdit(student)}>Editar ficha</Button> : null}
              {student.activo && can(Module.Payments, Action.Create) ? <Button variant="primary" icon="card" onClick={() => setRegistering(true)}>Registrar pago</Button> : null}
              {isAdmin ? (
                <ActionMenu label="Más acciones" triggerClassName={`sx-btn sx-btn--secondary sx-btn--icon ${styles.moreTrigger}`} actions={[
                  ...(student.registered ? [
                    ...(canReactivateStudent(student) ? [{ label: 'Reactivar alumno', icon: 'rotate' as const, onSelect: () => actions.openReactivateStudent(student) }] : []),
                    ...(canUnenroll(student) ? [{ label: 'Dar de baja', icon: 'ban' as const, danger: true, onSelect: () => actions.openUnenroll(student) }] : []),
                  ] : [
                  student.activo
                    ? { label: 'Desactivar ficha', icon: 'ban' as const, danger: true, onSelect: () => actions.openDeactivate(student) }
                    : { label: 'Reactivar ficha', icon: 'rotate' as const, onSelect: () => void actions.reactivate(student) },
                  ...(canDeleteFicha(student) ? [{ label: 'Eliminar ficha', icon: 'ban' as const, danger: true, onSelect: () => actions.openDelete(student) }] : []),
                  ]),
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
        items={tabs} />

      <div role="tabpanel" aria-label={tab === 'summary' ? 'Resumen' : tab === 'payments' ? 'Pagos' : 'Rutina'} className={styles.panel}>
        {tab === 'summary' ? (
          <section className={seesPayments ? `${styles.cols} ${styles.summaryCols}` : undefined}>
            <div className={styles.main}>
              <section className={`sx-card ${styles.mainCard}`} aria-labelledby="student-data-title">
                <div className="sx-card-head"><div><h2 id="student-data-title">Resumen del alumno</h2><p>Datos de la ficha y acceso a la app.</p></div></div>
                <div className="sx-card-body">
                  {student ? (
                    <dl className={styles.facts}>
                      <div><dt>Nombre</dt><dd>{student.nombre}</dd></div>
                      <div><dt>Apellido</dt><dd>{student.apellido}</dd></div>
                      <div><dt>Email</dt><dd className={styles.wrap}>{displayEmail(student.email)}</dd></div>
                      <div><dt>Estado de la ficha</dt><dd>{student.activo ? 'Activa' : 'Inactiva'}</dd></div>
                      <div><dt>App</dt><dd>{APP_ACCESS_LABEL[student.appAccessState]}</dd></div>
                      <div><dt>Alumno desde</dt><dd>{profile?.registeredOn ? formatDate(profile.registeredOn) : 'Sin registro'}</dd></div>
                    </dl>
                  ) : <div className={styles.skelText}><Skeleton width="100%" height={12} /><Skeleton width="80%" height={12} /><Skeleton width="90%" height={12} /></div>}
                </div>
              </section>
            </div>
            {seesPayments ? (
              <aside className={styles.side} aria-label="Cuota y entrenador">
                <CoverageCard compact latest={coverage.latest} status={coverage.status} today={coverage.today} loaded={coverage.loaded} onViewHistory={() => setTab('payments')} />
                {isAdmin && student ? <AssignmentsCard studentId={studentId} studentName={name} /> : null}
              </aside>
            ) : null}
          </section>
        ) : tab === 'payments' ? (
          <section className={`${styles.cols} ${styles.summaryCols} ${styles.paymentsCols}`}>
            <div className={styles.main}>
              <PaymentHistory studentId={studentId} studentName={name} coverage={coverage} />
            </div>
            <aside className={styles.side} aria-label="Resumen de cobertura">
              <CoverageCard compact latest={coverage.latest} status={coverage.status} today={coverage.today} loaded={coverage.loaded} />
              <PaymentFactsCard latest={coverage.latest} payments={coverage.payments} complete={coverage.loaded && !coverage.history.hasNextPage} today={coverage.today} showHint={false} />
            </aside>
          </section>
        ) : (
          <RoutineTab studentId={studentId} studentActive={student?.activo ?? false} />
        )}
      </div>

      {actions.editing ? (
        <StudentFormModal key={actions.editing.id} open mode="edit" initial={actions.editInitial} dniStudentId={isAdmin ? actions.editing.id : undefined}
          onClose={actions.closeEdit} onSubmit={actions.submitEdit} />
      ) : null}
      {registering && student ? <RegisterPaymentModal open student={{ id: student.id, name }} onClose={closeRegister} /> : null}
      <DeactivateStudentDialog student={actions.deactivating} busy={actions.deactivateBusy} error={actions.deactivateError}
        onCancel={actions.closeDeactivate} onConfirm={() => void actions.confirmDeactivate()} />
      <DeleteStudentDialog student={actions.deleting} busy={actions.deleteBusy} error={actions.deleteError}
        onCancel={actions.closeDelete} onConfirm={() => void actions.confirmDelete()} />
      <UnenrollStudentDialog student={actions.unenrolling} busy={actions.unenrollBusy} error={actions.unenrollError}
        onCancel={actions.closeUnenroll} onConfirm={() => void actions.confirmUnenroll()} />
      <ReactivateStudentDialog student={actions.restoring} busy={actions.restoreBusy}
        onCancel={actions.closeReactivateStudent} onConfirm={() => void actions.confirmReactivateStudent()} />
    </>
  );
}

/** Back arrow with label shown above the student record. */
function BackButton({ onClick }: { onClick: () => void }) {
  return (
    <button type="button" className={`sx-btn sx-btn--ghost sx-btn--sm ${styles.back}`} onClick={onClick}>
      <Icon name="chevronLeft" />Regresar
    </button>
  );
}
