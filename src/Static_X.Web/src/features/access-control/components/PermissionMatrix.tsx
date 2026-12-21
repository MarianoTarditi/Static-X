import type { CatalogModule } from '../api';
import { ACTION_LABEL, ACTIONS, MODULE_HINT, MODULE_LABEL } from '../labels';
import styles from './AccessControl.module.css';

const FULL = 5;
const key = (module: number, action: number) => `${module}:${action}`;

/** Module × action matrix like the security screens of the reference system; "Total" covers every action of its module. */
export function PermissionMatrix({ catalog, value, onChange, disabled, label }: {
  catalog: CatalogModule[]; value: Set<string>; onChange: (next: Set<string>) => void; disabled?: boolean; label: string;
}) {
  const toggle = (module: number, action: number, checked: boolean) => {
    const next = new Set(value);
    if (checked) next.add(key(module, action)); else next.delete(key(module, action));
    onChange(next);
  };
  return (
    <table className={styles.matrix} aria-label={label}>
      <thead>
        <tr><th scope="col">Módulo</th>{ACTIONS.map((action) => <th key={action} scope="col">{ACTION_LABEL[action]}</th>)}</tr>
      </thead>
      <tbody>
        {catalog.map((entry) => {
          const full = value.has(key(entry.module, FULL));
          return (
            <tr key={entry.module}>
              <th scope="row">{MODULE_LABEL[entry.module] ?? `Módulo ${entry.module}`}<small>{MODULE_HINT[entry.module]}</small></th>
              {ACTIONS.map((action) => entry.actions.includes(action)
                ? <td key={action}>
                    <input type="checkbox" className="sx-cb" disabled={disabled || (full && action !== FULL)}
                      checked={value.has(key(entry.module, action)) || (full && action !== FULL)}
                      aria-label={`${ACTION_LABEL[action]} en ${MODULE_LABEL[entry.module]}`}
                      onChange={(event) => toggle(entry.module, action, event.target.checked)} />
                  </td>
                : <td key={action} className={styles.na} aria-label="No aplica">—</td>)}
            </tr>
          );
        })}
      </tbody>
    </table>
  );
}

/** Converts the matrix selection into API permissions, dropping actions already covered by Total. */
export function toPermissions(value: Set<string>) {
  const pairs = [...value].map((item) => item.split(':').map(Number) as [number, number]);
  const full = new Set(pairs.filter(([, action]) => action === FULL).map(([module]) => module));
  return pairs.filter(([module, action]) => action === FULL || !full.has(module)).map(([module, action]) => ({ module, action }));
}
