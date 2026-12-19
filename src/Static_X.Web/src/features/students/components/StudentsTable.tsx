import { Link, useNavigate } from 'react-router-dom';
import type { MenuAction } from '@/components/ui/Menu';
import { Badge, DataTable, FeeBadge, FeeStatus, Person, type DataTableColumn, type DataTableProps } from '@/components/ui';
import { MethodLabel } from '@/features/payments/components/MethodLabel';
import { formatDate } from '@/lib/format';
import { canReactivateStudent, canUnenroll, displayEmail, fullName, type RosterSort, type RosterStudent } from '../api';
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
  /** GymAdmin only: selection for the export and ficha actions. */
  selection?: StudentSelection;
  onRegister: (student: RosterStudent) => void;
  /** Fichas without an account: opens «Invitar usuario» with this ficha preselected. */
  onInvite?: (student: RosterStudent) => void;
  onEdit?: (student: RosterStudent) => void;
  onDeactivate?: (student: RosterStudent) => void;
  onReactivate?: (student: RosterStudent) => void;
  /** GymAdmin only, registered students: «Dar de baja» suspends the access and keeps the ficha active. */
  onUnenroll?: (student: RosterStudent) => void;
  /** GymAdmin only, registered students: «Reactivar alumno» restores an unenrolled student. */
  onReactivateStudent?: (student: RosterStudent) => void;
}

/** Roster table shared by Fichas and Alumnos, built on the shared DataTable. */
export function StudentsTable({ students, loading, sort, descending, onSort, label = 'Alumnos', selection, onRegister, onInvite, onEdit, onDeactivate,
  onReactivate, onUnenroll, onReactivateStudent, ...shell }: StudentsTableProps) {
  const navigate = useNavigate();
  const manage = Boolean(onEdit && onDeactivate && onReactivate);
  const sortable = (column: RosterSort) => ({ active: sort === column, descending, onSort: () => onSort(column) });
  const columns: DataTableColumn<RosterStudent>[] = [
    { key: 'student', header: 'Alumno', className: dt.account, sort: sortable('Student'), cell: (student) => {
      const name = fullName(student);
      return (
        <span className={styles.who}>
          <Link to={`/students/${student.id}`} className={dt.personLink} aria-label={`Ver la ficha de ${name}`}>
            <Person name={name} detail={displayEmail(student.email)} />
          </Link>
          {student.activo ? null : <Badge>Inactiva</Badge>}
        </span>
      );
    } },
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
    { key: 'access', header: 'Estado en sistema', width: '210px', cell: (student) => <AppAccess state={student.appAccessState} registered={student.registered} /> },
  ];
  const rowActions = (student: RosterStudent): MenuAction[] => {
    const actions: MenuAction[] = [];
    if (onInvite && student.activo && student.appAccessState === 'NoAccount')
      actions.push({ label: 'Invitar a la app', icon: 'mail', onSelect: () => onInvite(student) });
    if (student.activo) actions.push({ label: 'Registrar pago', icon: 'card', onSelect: () => onRegister(student) });
    actions.push(manage
      ? { label: 'Ver rutina', icon: 'dumbbell', onSelect: () => navigate(`/students/${student.id}?tab=rutina`) }
      : { label: 'Editar rutina', icon: 'dumbbell', onSelect: () => navigate(`/students/${student.id}/rutina`) });
    if (manage) {
      actions.push({ label: 'Editar ficha', icon: 'edit', onSelect: () => onEdit!(student) });
      // A registered student's ficha is never deactivated: only the student is unenrolled or reactivated.
      if (student.registered) {
        if (onReactivateStudent && canReactivateStudent(student))
          actions.push({ label: 'Reactivar alumno', icon: 'rotate', onSelect: () => onReactivateStudent(student) });
        if (onUnenroll && canUnenroll(student))
          actions.push({ label: 'Dar de baja', icon: 'ban', danger: true, onSelect: () => onUnenroll(student) });
      } else actions.push(student.activo
        ? { label: 'Desactivar ficha', icon: 'ban', danger: true, onSelect: () => onDeactivate!(student) }
        : { label: 'Reactivar ficha', icon: 'rotate', onSelect: () => onReactivate!(student) });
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
