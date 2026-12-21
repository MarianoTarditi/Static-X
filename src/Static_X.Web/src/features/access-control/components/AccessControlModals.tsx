import { useState } from 'react';
import { Button, Checkbox, ConfirmDialog, Field, Modal } from '@/components/ui';
import { errorMessage, isAbort } from '@/lib/http';
import { permissionKey, type CatalogModule, type Permission, type PermissionGroup, type StaffMember } from '../api';
import { PermissionMatrix, toPermissions } from './PermissionMatrix';
import styles from './AccessControl.module.css';

const personName = (member: Pick<StaffMember, 'firstName' | 'lastName' | 'email'>) => `${member.firstName} ${member.lastName}`.trim() || member.email;
export { personName };

/** Creates or edits a group: its name and its permission matrix. */
export function GroupModal({ group, catalog, busy, onSave, onClose }: {
  group: PermissionGroup | null; catalog: CatalogModule[]; busy: boolean;
  onSave: (name: string, permissions: Permission[]) => Promise<void>; onClose: () => void;
}) {
  const [name, setName] = useState(group?.name ?? '');
  const [value, setValue] = useState(() => new Set((group?.permissions ?? []).map(permissionKey)));
  const [error, setError] = useState<string | null>(null);
  const submit = async () => {
    setError(null);
    if (name.trim().length < 2) { setError('Escribí un nombre de al menos 2 caracteres.'); return; }
    try { await onSave(name.trim(), toPermissions(value)); }
    catch (failure) { if (!isAbort(failure)) setError(errorMessage(failure)); }
  };
  return (
    <Modal open title={group ? `Editar grupo ${group.name}` : 'Nuevo grupo'} onClose={onClose} busy={busy}
      description="Marcá qué puede hacer cada usuario del grupo en cada módulo."
      footer={<><Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" loading={busy} onClick={() => void submit()}>Guardar grupo</Button></>}>
      <div className={styles.stack}>
        <Field label="Nombre del grupo" value={name} maxLength={60} onChange={(event) => setName(event.target.value)}
          placeholder="Por ejemplo, Recepcionistas" />
        <PermissionMatrix label="Permisos del grupo" catalog={catalog} value={value} onChange={setValue} disabled={busy} />
        {error ? <p className="sx-error-text" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}

/** Assigns groups and exceptional direct permissions to a trainer. */
export function MemberPermissionsModal({ member, groups, catalog, busy, onSave, onClose }: {
  member: StaffMember; groups: PermissionGroup[]; catalog: CatalogModule[]; busy: boolean;
  onSave: (groupIds: number[], permissions: Permission[]) => Promise<void>; onClose: () => void;
}) {
  const defaultGroup = groups.find((group) => group.isDefault);
  const [selected, setSelected] = useState(() => new Set(member.usesDefaultGroup && defaultGroup ? [defaultGroup.id] : member.groupIds));
  const [direct, setDirect] = useState(() => new Set(member.directPermissions.map(permissionKey)));
  const [error, setError] = useState<string | null>(null);
  const toggle = (id: number, checked: boolean) => setSelected((current) => {
    const next = new Set(current);
    if (checked) next.add(id); else next.delete(id);
    return next;
  });
  const submit = async () => {
    setError(null);
    try { await onSave([...selected], toPermissions(direct)); }
    catch (failure) { if (!isAbort(failure)) setError(errorMessage(failure)); }
  };
  return (
    <Modal open title={`Permisos de ${personName(member)}`} onClose={onClose} busy={busy}
      description="Sus permisos son la suma de los grupos que marques y de los permisos directos."
      footer={<><Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" loading={busy} onClick={() => void submit()}>Guardar permisos</Button></>}>
      <div className={styles.stack}>
        <fieldset className={styles.groups}>
          <legend className="sx-label">Grupos</legend>
          {groups.map((group) => (
            <Checkbox key={group.id} label={group.name} checked={selected.has(group.id)} disabled={busy}
              description={group.isDefault ? 'Grupo predeterminado: lo usan los entrenadores sin grupos ni permisos directos.' : undefined}
              onChange={(event) => toggle(group.id, event.target.checked)} />
          ))}
        </fieldset>
        <div>
          <p className="sx-label">Permisos directos</p>
          <p className={styles.note}>Usalos solo para excepciones. Lo habitual es asignar grupos.</p>
          <PermissionMatrix label="Permisos directos" catalog={catalog} value={direct} onChange={setDirect} disabled={busy} />
        </div>
        {selected.size === 0 && direct.size === 0
          ? <p className={styles.note} role="status">Sin grupos ni permisos directos, va a usar el grupo predeterminado.</p> : null}
        {error ? <p className="sx-error-text" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}

/** Confirmation before blocking a gym administrator or trainer. */
export function BlockMemberDialog({ member, busy, error, onCancel, onConfirm }: {
  member: StaffMember | null; busy: boolean; error?: string | null; onCancel: () => void; onConfirm: () => void;
}) {
  return (
    <ConfirmDialog open={member !== null} onCancel={onCancel} onConfirm={onConfirm} busy={busy} tone="danger" error={error}
      title={member ? `¿Bloquear a ${personName(member)}?` : ''} confirmLabel="Bloquear" busyLabel="Bloqueando…"
      effects={['Se cierra su sesión en este gimnasio y no puede volver a ingresar hasta que lo desbloquees.',
        'Sus datos y su acceso a otros gimnasios no cambian.']} />
  );
}
