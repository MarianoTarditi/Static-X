import { Link } from 'react-router-dom';
import { ActionMenu, Badge, Person, SkeletonRows } from '@/components/ui';
import { displayEmail, fullName, type Student } from '../api';
import styles from './Students.module.css';

export interface StudentsTableProps {
  students: Student[] | undefined;
  loading: boolean;
  onEdit: (student: Student) => void;
  onDeactivate: (student: Student) => void;
  onReactivate: (student: Student) => void;
}

/** Presentational student table (StudentsScreen preview), limited to the columns the API provides. */
export function StudentsTable({ students, loading, onEdit, onDeactivate, onReactivate }: StudentsTableProps) {
  return (
    <div className="sx-table-scroll">
      <table className={`sx-table ${styles.table}`}>
        <thead>
          <tr><th scope="col">Alumno</th><th scope="col">Ficha</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr>
        </thead>
        <tbody aria-busy={loading || undefined}>
          {loading || !students ? <SkeletonRows rows={8} columns={3} /> : students.map((student) => {
            const name = fullName(student);
            return (
              <tr key={student.id}>
                <td>
                  <Link to={`/students/${student.id}`} className={styles.personLink} aria-label={`Ver la ficha de ${name}`}>
                    <Person name={name} detail={displayEmail(student.email)} />
                  </Link>
                </td>
                <td>{student.activo ? <Badge tone="success">Activa</Badge> : <Badge>Inactiva</Badge>}</td>
                <td className={styles.act}>
                  <ActionMenu label={`Más acciones para ${name}`} actions={[
                    { label: 'Editar ficha', icon: 'edit', onSelect: () => onEdit(student) },
                    student.activo
                      ? { label: 'Desactivar ficha', icon: 'ban', danger: true, onSelect: () => onDeactivate(student) }
                      : { label: 'Reactivar ficha', icon: 'rotate', onSelect: () => onReactivate(student) },
                  ]} />
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
