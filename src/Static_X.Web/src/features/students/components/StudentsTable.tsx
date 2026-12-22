import { Link, useNavigate } from 'react-router-dom';
import type { MenuAction } from '@/components/ui/Menu';
import { Badge, DataTable, FeeBadge, FeeStatus, Person, type DataTableColumn, type DataTableProps } from '@/components/ui';
import { MethodLabel } from '@/features/payments/components/MethodLabel';
import { formatDate } from '@/lib/format';
import { canDeleteFicha, canReactivateStudent, canUnenroll, displayEmail, fullName, type RosterSort, type RosterStudent } from '../api';
import { routineEditorPath } from '@/features/routines/api';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { AppAccess } from './AppAccess';
import styles from './Students.module.css';
import dt from '@/components/ui/DataTable.module.css';

export interface StudentSelection {
  /** Selected ficha IDs (kept across pages and filters). */
  ids: ReadonlySet<number>;
  /** True when the export limit is reached: unselected rows cannot be added. */
  full: boolean;
  onToggle: (student: RosterStudent) => void;
  onTogglePage: (students: RosterStudent[], select: boolean) => void;
}

export interface StudentsTableProps extends Pick<DataTableProps<RosterStudent>, 'toolbar' | 'bulkbar' | 'error' | 'empty' | 'pagination'> {
  students: RosterStudent[] | undefined;
  loading: boolean;
  sort: RosterSort;
  descending: boolean;
  onSort: (sort: RosterSort) => void;
  /** Accessible table name: «Fichas» or «Alumnos». */
  label?: string;
  /** «fichas»: people without a registered account; adds trainer and invitation state columns. */
  variant?: 'fichas' | 'students';
  /** Fichas only: display name override for an assigned trainer account (e.g. «Vos»); falls back to the row's trainerName. */
  trainerName?: (accountId: string) => string | undefined;
  /** GymAdmin only: selection for the export and ficha actions. */
  selection?: StudentSelection;
  /** «Registrar pago»: fichas without an account attend the gym and pay too. */
  onRegister?: (student: RosterStudent) => void;
  /** Fichas without an account: opens «Invitar usuario» with this ficha preselected. */
  onInvite?: (student: RosterStudent) => void;
  onEdit?: (student: RosterStudent) => void;
  onDeactivate?: (student: RosterStudent) => void;
  /** GymAdmin only, unregistered fichas: «Reactivar ficha». */
  onReactivate?: (student: RosterStudent) => void;
  /** GymAdmin only, account-free fichas: «Eliminar ficha» (logical deletion). */
  onDelete?: (student: RosterStudent) => void;
  /** GymAdmin only, registered students: «Dar de baja» suspends the access and deactivates the ficha. */
  onUnenroll?: (student: RosterStudent) => void;
  /** GymAdmin only, registered students: «Reactivar alumno» restores an unenrolled student. */
  onReactivateStudent?: (student: RosterStudent) => void;
}

/** Roster table shared by Fichas and Alumnos, built on the shared DataTable. Row actions follow the permissions of who looks at it. */
export function StudentsTable({ students, loading, sort, descending, onSort, label = 'Alumnos', variant = 'students', trainerName, selection, onRegister, onInvite, onEdit, onDeactivate,
  onReactivate, onDelete, onUnenroll, onReactivateStudent, ...shell }: StudentsTableProps) {
  const navigate = useNavigate();
  const { can } = useCan();
  const manage = Boolean(onEdit && onDeactivate);
  const sortable = (column: RosterSort) => ({ active: sort === column, descending, onSort: () => onSort(column) });
  const fichas = variant === 'fichas';
  const person: DataTableColumn<RosterStudent> = { key: 'student', header: fichas ? 'Ficha' : 'Alumno', className: dt.account, sort: sortable('Student'), cell: (student) => {
      const name = fullName(student);
      // Status flags sit in their own row under the email so long names keep the full cell width.
      const flags = [
        student.activo || student.registered ? null : <Badge key="inactive">Inactiva</Badge>,
        student.hasRoutine === false ? <Badge key="routine">Sin rutina</Badge> : null,
        manage && student.hasDni === false ? <Badge key="dni" tone="warning">Sin DNI</Badge> : null,
      ].filter(Boolean);
      return (
        <span className={styles.who}>
          <Link to={`/students/${student.id}`} className={dt.personLink} aria-label={`Ver la ficha de ${name}`}>
            <Person name={name} detail={displayEmail(student.email)} />
          </Link>
          {flags.length > 0 ? <span className={styles.flags}>{flags}</span> : null}
        </span>
      );
    } };
  // Fichas pay too (they attend the gym without an account), so both lists share the cuota columns.
  const payment: DataTableColumn<RosterStudent>[] = [
    { key: 'fee', header: 'Cuota', width: '140px', cell: (student) => <FeeBadge status={student.paymentStatus} /> },
    { key: 'coverage', header: 'Cubierto hasta', width: '150px', numeric: true, sort: sortable('CoverageEnd'), cell: (student) => student.paidThrough
      ? <span className={student.paymentStatus === FeeStatus.Expired ? styles.danger : undefined}>{formatDate(student.paidThrough)}</span>
      : <span className={dt.muted}>—</span> },
    { key: 'lastPayment', header: 'Último pago', width: '170px', sort: sortable('LastPayment'), cell: (student) => student.lastPaidOn ? (
      <span className={styles.cellstack}>
        <span className="sx-num">{formatDate(student.lastPaidOn)}</span>
        {student.lastPaymentMethod ? <MethodLabel method={student.lastPaymentMethod} /> : null}
      </span>
    ) : <span className={dt.muted}>{student.paymentStatus === FeeStatus.NoPayments ? 'Nunca' : '—'}</span> },
  ];
  // Fichas add two columns, so their cuota columns are narrower to fit down to 1280px without scrolling.
  const COMPACT: Record<string, string> = { fee: '124px', coverage: '118px', lastPayment: '144px' };
  const columns: DataTableColumn<RosterStudent>[] = fichas ? [
    // Fichas cap the name column so the cuota columns sit next to it; every column is fixed and wide screens share the extra space.
    { ...person, width: '240px' },
    ...payment.map((column) => ({ ...column, width: COMPACT[column.key] ?? column.width })),
    { key: 'trainer', header: 'Entrenador', width: '160px', cell: (student) => {
      if (!student.trainerAccountId) return <span className={dt.secondary}>Sin asignar</span>;
      const trainer = trainerName?.(student.trainerAccountId) ?? student.trainerName ?? undefined;
      return trainer ? <span className={`${dt.secondary} ${styles.clip}`} title={trainer}>{trainer}</span> : <span className={dt.secondary}>—</span>;
    } },
    { key: 'invitation', header: 'Estado de la invitación', width: '180px', cell: (student) => (
      <span className={styles.cellstack}>
        <AppAccess state={student.appAccessState} label={student.appAccessState === 'NoAccount' ? 'Sin invitar' : undefined} />
        {student.lastInvitedAt && student.appAccessState !== 'NoAccount'
          ? <span className={`${dt.secondary} ${styles.clip}`}>Enviada el {formatDate(student.lastInvitedAt)}</span> : null}
      </span>
    ) },
  ] : [
    person,
    ...payment,
    { key: 'access', header: 'Estado en sistema', width: '210px', cell: (student) => <AppAccess state={student.appAccessState} registered={student.registered} /> },
  ];
  const rowActions = (student: RosterStudent): MenuAction[] => {
    const actions: MenuAction[] = [];
    if (onInvite && student.activo && student.appAccessState === 'NoAccount')
      actions.push({ label: 'Invitar a la app', icon: 'mail', onSelect: () => onInvite(student) });
    // Resending needs the invitation itself: the Invitaciones screen owns resend and revoke.
    if (fichas && can(Module.Invitations, Action.View) && student.activo && (student.appAccessState === 'PendingInvitation' || student.appAccessState === 'InvitationExpired'))
      actions.push({ label: student.appAccessState === 'InvitationExpired' && can(Module.Invitations, Action.Create) ? 'Reenviar invitación' : 'Ver invitación', icon: 'mail',
        onSelect: () => navigate('/invitaciones') });
    if (onRegister && student.activo) actions.push({ label: 'Registrar pago', icon: 'card', onSelect: () => onRegister(student) });
    if (can(Module.Routines, Action.View) && (manage || student.hasRoutine)) actions.push({ label: 'Ver rutina', icon: 'dumbbell', onSelect: () => navigate(`/students/${student.id}?tab=rutina`) });
    if (can(Module.Routines, Action.Create)) actions.push({ label: 'Nueva rutina', icon: 'plus', onSelect: () => navigate(routineEditorPath(student.id, 'nueva')) });
    if (manage) {
      actions.push({ label: 'Editar ficha', icon: 'edit', onSelect: () => onEdit!(student) });
      // A registered student's ficha is never deactivated: only the student is unenrolled or reactivated.
      if (student.registered) {
        if (onReactivateStudent && canReactivateStudent(student))
          actions.push({ label: 'Reactivar alumno', icon: 'rotate', onSelect: () => onReactivateStudent(student) });
        if (onUnenroll && canUnenroll(student))
          actions.push({ label: 'Dar de baja', icon: 'ban', danger: true, onSelect: () => onUnenroll(student) });
      } else if (student.appAccessState !== 'Active') {
        // An admitted account is always registered. An unregistered ficha is deactivated or reactivated; only an account-free one can also be deleted.
        if (student.activo) actions.push({ label: 'Desactivar ficha', icon: 'ban', danger: true, onSelect: () => onDeactivate!(student) });
        else if (onReactivate) actions.push({ label: 'Reactivar ficha', icon: 'rotate', onSelect: () => onReactivate(student) });
        if (onDelete && canDeleteFicha(student))
          actions.push({ label: 'Eliminar ficha', icon: 'ban', danger: true, onSelect: () => onDelete(student) });
      }
    }
    return actions;
  };

  return (
    <DataTable {...shell} label={label} columns={columns} rows={loading ? undefined : students} rowKey={(student) => student.id}
      rowHref={(student) => `/students/${student.id}`} rowActions={rowActions} actionsLabel={(student) => `Más acciones para ${fullName(student)}`}
      selection={selection ? {
        isSelected: (student) => selection.ids.has(student.id), onToggle: selection.onToggle, onTogglePage: selection.onTogglePage,
        full: selection.full, pageLabel: 'Seleccionar todos los de esta página', rowLabel: (student) => `Seleccionar a ${fullName(student)}`,
      } : undefined} />
  );
}
