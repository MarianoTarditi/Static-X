import { useId, useState } from 'react';
import { Button, ConfirmDialog, Field, Modal } from '@/components/ui';
import { errorMessage, isAbort } from '@/lib/http';
import { permissionKey, type CatalogModule, type Permission, type PermissionGroup, type StaffMember } from '../api';
import { expandPermissions, MatrixLegend, PermissionMatrix, permissionSummary, toPermissions } from './PermissionMatrix';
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
    <Modal open title={group ? `Editar grupo ${group.name}` : 'Nuevo grupo'} onClose={onClose} busy={busy} className={styles.dialog}
      description="Marcá qué puede hacer cada usuario del grupo en cada módulo. Total incluye todas las acciones del módulo."
      footer={<><Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" loading={busy} onClick={() => void submit()}>Guardar grupo</Button></>}>
      <div className={styles.stack}>
        <Field label="Nombre del grupo" value={name} maxLength={60} onChange={(event) => setName(event.target.value)}
          placeholder="Por ejemplo, Recepcionistas" />
        <section className={styles.section}>
          <div className={styles.sectionHead}><h3>Permisos</h3><span className={styles.note}>{countLabel(value.size)}</span></div>
          <PermissionMatrix label="Permisos del grupo" catalog={catalog} value={value} onChange={setValue} disabled={busy} />
          <MatrixLegend />
        </section>
        {group && group.memberCount > 0 ? <p className={styles.note}>Los cambios alcanzan {group.memberCount === 1 ? 'al usuario' : `a los ${group.memberCount} usuarios`} del grupo desde su próxima acción.</p> : null}
        {error ? <p className="sx-error-text" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}

const countLabel = (count: number) => count === 0 ? 'Ninguno marcado' : count === 1 ? '1 marcado' : `${count} marcados`;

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
  const groupsId = useId();
  // What the checked groups already grant: shown as fixed boxes in the direct matrix.
  const inherited = new Map<string, string>();
  for (const group of groups) {
    if (!selected.has(group.id)) continue;
    for (const item of expandPermissions(catalog, group.permissions)) if (!inherited.has(item)) inherited.set(item, group.name);
  }
  return (
    <Modal open title={`Permisos de ${personName(member)}`} onClose={onClose} busy={busy} className={styles.dialog}
      description="Sus permisos son la suma de los grupos que marques y de los permisos directos."
      footer={<><Button onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" loading={busy} onClick={() => void submit()}>Guardar permisos</Button></>}>
      <div className={styles.stack}>
        <div role="group" aria-labelledby={groupsId} className={styles.section}>
          <div className={styles.sectionHead}><h3 id={groupsId}>Grupos</h3><span className={styles.note}>Lo habitual es asignar grupos.</span></div>
          <div className={styles.options}>
            {groups.map((group) => {
              const summary = permissionSummary(group.permissions).map((item) => item.text).join(' · ') || 'Sin permisos';
              return (
                <label key={group.id} className={styles.option}>
                  <input type="checkbox" className="sx-cb" checked={selected.has(group.id)} disabled={busy} aria-label={group.name}
                    onChange={(event) => toggle(group.id, event.target.checked)} />
                  <span><b>{group.name}</b>
                    <small>{group.isDefault ? 'Predeterminado · ' : ''}{summary}</small></span>
                </label>
              );
            })}
          </div>
        </div>
        <section className={styles.section}>
          <div className={styles.sectionHead}><h3>Permisos directos</h3><span className={styles.note}>Solo para excepciones de esta persona.</span></div>
          <PermissionMatrix label="Permisos directos" catalog={catalog} value={direct} onChange={setDirect} disabled={busy} inherited={inherited} />
          <MatrixLegend inherited />
        </section>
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
