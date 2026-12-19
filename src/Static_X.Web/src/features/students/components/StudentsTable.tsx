import { useState, type MouseEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import type { MenuAction, MenuPoint } from '@/components/ui/Menu';
import { ActionMenu, Badge, FeeBadge, FeeStatus, Person, SkeletonRows } from '@/components/ui';
import { MethodLabel } from '@/features/payments/components/MethodLabel';
import { formatDate } from '@/lib/format';
import { canRestoreAccess, displayEmail, fullName, type RosterSort, type RosterStudent } from '../api';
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

export interface StudentsTableProps {
  students: RosterStudent[] | undefined;
  loading: boolean;
  sort: RosterSort;
  descending: boolean;
  onSort: (sort: RosterSort) => void;
  /** GymAdmin only: selection for the export and ficha actions. */
  selection?: StudentSelection;
  onRegister: (student: RosterStudent) => void;
  onEdit?: (student: RosterStudent) => void;
  onDeactivate?: (student: RosterStudent) => void;
  onReactivate?: (student: RosterStudent) => void;
  /** GymAdmin only: restores an app access the gym suspended (shown only when the roster marks it restorable). */
  onRestoreAccess?: (student: RosterStudent) => void;
}

/** Presentational roster table (StudentsScreen preview), limited to the columns the API provides. */
export function StudentsTable({ students, loading, sort, descending, onSort, selection, onRegister, onEdit, onDeactivate, onReactivate, onRestoreAccess }: StudentsTableProps) {
  const rows = loading || !students ? undefined : students;
  const selectedOnPage = rows && selection ? rows.filter((student) => selection.ids.has(student.id)).length : 0;
  const allOnPage = rows !== undefined && rows.length > 0 && selectedOnPage === rows.length;
  const manage = Boolean(onEdit && onDeactivate && onReactivate);
  const columns = (selection ? 1 : 0) + 6;
  const sortState = (column: RosterSort) => sort === column ? (descending ? 'descending' : 'ascending') : undefined;
  const sortLabel = (column: RosterSort, label: string) => `${label}. Ordenar ${sort === column && !descending ? 'descendente' : 'ascendente'}`;
  const navigate = useNavigate();
  const [contextMenu, setContextMenu] = useState<{ id: number; point: MenuPoint } | null>(null);
  const ignored = (event: MouseEvent) => (event.target as Element).closest('a, button, input, label, [role="menu"], [data-row-ignore]') !== null;
  const openRecord = (event: MouseEvent, id: number) => {
    if (event.button > 1 || ignored(event) || window.getSelection()?.toString()) return;
    const path = `/students/${id}`;
    if (event.button === 1 || event.ctrlKey || event.metaKey) window.open(path, '_blank', 'noopener');
    else navigate(path);
  };
  const rowActions = (student: RosterStudent): MenuAction[] => {
    const actions: MenuAction[] = [];
    if (student.activo) actions.push({ label: 'Registrar pago', icon: 'card', onSelect: () => onRegister(student) });
    actions.push(manage
      ? { label: 'Ver rutina', icon: 'dumbbell', onSelect: () => navigate(`/students/${student.id}?tab=rutina`) }
      : { label: 'Editar rutina', icon: 'dumbbell', onSelect: () => navigate(`/students/${student.id}/rutina`) });
    if (manage) {
      actions.push({ label: 'Editar ficha', icon: 'edit', onSelect: () => onEdit!(student) });
      if (onRestoreAccess && canRestoreAccess(student))
        actions.push({ label: 'Reactivar acceso', icon: 'rotate', onSelect: () => onRestoreAccess(student) });
      actions.push(student.activo
        ? { label: 'Desactivar ficha', icon: 'ban', danger: true, onSelect: () => onDeactivate!(student) }
        : { label: 'Reactivar ficha', icon: 'rotate', onSelect: () => onReactivate!(student) });
    }
    return actions;
  };
  const openMenu =(event: MouseEvent, id: number) => {
    if (ignored(event)) return;
    event.preventDefault();
    setContextMenu({ id, point: { x: event.clientX, y: event.clientY } });
  };

  return (
    <div className="sx-table-scroll">
      <table className={`sx-table ${styles.table}`}>
        <thead>
          <tr>
            {selection ? (
              <th scope="col" className={styles.check}>
                <input type="checkbox" className="sx-check" aria-label="Seleccionar todos los de esta página" checked={allOnPage}
                  ref={(node) => { if (node) node.indeterminate = selectedOnPage > 0 && !allOnPage; }}
                  disabled={!rows || rows.length === 0 || (!allOnPage && selection.full)}
                  onChange={() => rows && selection.onTogglePage(rows, !allOnPage)} />
              </th>
            ) : null}
            <th scope="col" aria-sort={sortState('Student')}><button type="button" className={styles.sortButton} aria-label={sortLabel('Student', 'Alumno')} onClick={() => onSort('Student')}>
              {sort === 'Student' ? `Alumno ${descending ? '↓' : '↑'}` : 'Alumno'}
            </button></th>
            <th scope="col">Cuota</th>
            <th scope="col" aria-sort={sortState('CoverageEnd')}><button type="button" className={styles.sortButton} aria-label={sortLabel('CoverageEnd', 'Cubierto hasta')} onClick={() => onSort('CoverageEnd')}>
              {sort === 'CoverageEnd' ? `Cubierto hasta ${descending ? '↓' : '↑'}` : 'Cubierto hasta'}
            </button></th>
            <th scope="col" aria-sort={sortState('LastPayment')}><button type="button" className={styles.sortButton} aria-label={sortLabel('LastPayment', 'Último pago')} onClick={() => onSort('LastPayment')}>
              {sort === 'LastPayment' ? `Último pago ${descending ? '↓' : '↑'}` : 'Último pago'}
            </button></th>
            <th scope="col">Estado en sistema</th>
            <th scope="col"><span className="visually-hidden">Acciones</span></th>
          </tr>
        </thead>
        <tbody aria-busy={!rows || undefined}>
          {!rows ? <SkeletonRows rows={8} columns={columns} /> : rows.map((student) => {
            const name = fullName(student);
            const selected = selection?.ids.has(student.id) ?? false;
            return (
              <tr key={student.id} className={selected ? `is-selected ${styles.row}` : styles.row}
                onClick={(event) => openRecord(event, student.id)} onAuxClick={(event) => openRecord(event, student.id)} onContextMenu={(event) => openMenu(event, student.id)}>
                {selection ? (
                  <td className={styles.check} data-row-ignore>
                    <input type="checkbox" className="sx-check" aria-label={`Seleccionar a ${name}`} checked={selected}
                      disabled={!selected && selection.full} onChange={() => selection.onToggle(student)} />
                  </td>
                ) : null}
                <td>
                  <span className={styles.who}>
                    <Link to={`/students/${student.id}`} className={dt.personLink} aria-label={`Ver la ficha de ${name}`}>
                      <Person name={name} detail={displayEmail(student.email)} />
                    </Link>
                    {student.activo ? null : <Badge>Inactiva</Badge>}
                  </span>
                </td>
                <td><FeeBadge status={student.paymentStatus} /></td>
                <td className="sx-num">
                  {student.paidThrough ? (
                    <span className={student.paymentStatus === FeeStatus.Expired ? styles.danger : undefined}>{formatDate(student.paidThrough)}</span>
                  ) : <span className={styles.muted}>—</span>}
                </td>
                <td>
                  {student.lastPaidOn ? (
                    <span className={styles.cellstack}>
                      <span className="sx-num">{formatDate(student.lastPaidOn)}</span>
                      {student.lastPaymentMethod ? <MethodLabel method={student.lastPaymentMethod} /> : null}
                    </span>
                  ) : <span className={styles.muted}>{student.paymentStatus === FeeStatus.NoPayments ? 'Nunca' : '—'}</span>}
                </td>
                <td><AppAccess state={student.appAccessState} /></td>
                <td className={styles.act} data-row-ignore>
                  <ActionMenu portal openAt={contextMenu?.id === student.id ? contextMenu.point : null} label={`Más acciones para ${name}`} actions={rowActions(student)} />
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
