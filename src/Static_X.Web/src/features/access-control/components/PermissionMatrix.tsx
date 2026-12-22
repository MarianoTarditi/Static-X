import type { CatalogModule, Permission } from '../api';
import { ACTION_LABEL, ACTIONS, MODULE_HINT, MODULE_LABEL } from '../labels';
import styles from './AccessControl.module.css';

const FULL = 5;
const key = (module: number, action: number) => `${module}:${action}`;

/** What each granted permission brings along, as the server computes it, with the reason to show ("Incluido por Recepción"). */
export function impliedPermissions(catalog: CatalogModule[], granted: Iterable<string>) {
  const result = new Map<string, string>();
  for (const item of granted) {
    const [module, action] = item.split(':').map(Number) as [number, number];
    const implication = catalog.find((entry) => entry.module === module)?.implications?.find((entry) => entry.action === action);
    for (const implied of implication?.implies ?? []) {
      const impliedKey = key(implied.module, implied.action);
      if (!result.has(impliedKey)) result.set(impliedKey, `Incluido por ${implied.module === module ? ACTION_LABEL[action] : MODULE_LABEL[module]}`);
    }
  }
  return result;
}

/** Every module:action key a set of permissions grants: "Total" becomes the actions of its module and implied permissions are added. */
export function expandPermissions(catalog: CatalogModule[], permissions: Permission[]) {
  const result = new Set<string>();
  for (const permission of permissions) {
    const entry = catalog.find((item) => item.module === permission.module);
    if (!entry || !entry.actions.includes(permission.action)) continue;
    if (permission.action === FULL) entry.actions.forEach((action) => result.add(key(entry.module, action)));
    else result.add(key(entry.module, permission.action));
  }
  for (const item of impliedPermissions(catalog, result).keys()) result.add(item);
  return result;
}

/**
 * Module × action matrix like the security screens of the reference system; "Total" covers every action of its module.
 * Actions another permission implies are checked and fixed. Actions that do not apply to a module show a disabled box; `inherited` marks what the user's groups already grant.
 */
export function PermissionMatrix({ catalog, value, onChange, disabled, label, inherited }: {
  catalog: CatalogModule[]; value: Set<string>; onChange: (next: Set<string>) => void; disabled?: boolean; label: string;
  inherited?: Map<string, string>;
}) {
  const implied = impliedPermissions(catalog, value);
  const toggle = (module: number, action: number, checked: boolean) => {
    const next = new Set(value);
    if (checked) next.add(key(module, action)); else next.delete(key(module, action));
    onChange(next);
  };
  return (
    <div className={styles.scroll}><div className="sx-table-wrap">
      <table className={`sx-table ${styles.matrix}`} aria-label={label}>
        <thead>
          <tr><th scope="col">Módulo</th>{ACTIONS.map((action) => <th key={action} scope="col">{ACTION_LABEL[action]}</th>)}</tr>
        </thead>
        <tbody>
          {catalog.map((entry) => {
            const full = value.has(key(entry.module, FULL));
            const name = MODULE_LABEL[entry.module] ?? `Módulo ${entry.module}`;
            return (
              <tr key={entry.module}>
                <th scope="row">{name}<small>{MODULE_HINT[entry.module]}</small></th>
                {ACTIONS.map((action) => {
                  const cellLabel = `${ACTION_LABEL[action]} en ${name}`;
                  if (!entry.actions.includes(action)) {
                    return <td key={action}><span className={styles.cell} title="No aplica a este módulo">
                      <input type="checkbox" className={`sx-cb ${styles.na}`} disabled aria-label={`${cellLabel}: no aplica`} /></span></td>;
                  }
                  const own = value.has(key(entry.module, action));
                  const group = own ? undefined : inherited?.get(key(entry.module, action));
                  const coveredByTotal = full && action !== FULL;
                  const reason = coveredByTotal ? 'Incluido en Total' : implied.get(key(entry.module, action));
                  return (
                    <td key={action}><span className={styles.cell} title={reason ?? (group ? `Lo otorga el grupo ${group}` : undefined)}>
                      <input type="checkbox" className="sx-cb" disabled={disabled || Boolean(reason) || Boolean(group)}
                        checked={own || Boolean(reason) || Boolean(group)}
                        aria-label={reason && !coveredByTotal ? `${cellLabel}, ${reason.toLocaleLowerCase('es-AR')}` : group ? `${cellLabel}, otorgado por ${group}` : cellLabel}
                        onChange={(event) => toggle(entry.module, action, event.target.checked)} /></span>
                    </td>
                  );
                })}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div></div>
  );
}

/** Small key under the matrix explaining the box states. */
export function MatrixLegend({ inherited }: { inherited?: boolean }) {
  return (
    <p className={styles.legend}>
      <span><i className={`${styles.swatch} ${styles.on}`} />Permitido</span>
      <span><i className={`${styles.swatch} ${styles.covered}`} />{inherited ? 'Incluido en Total, por otro permiso o en un grupo marcado' : 'Incluido en Total o por otro permiso'}</span>
      <span><i className={`${styles.swatch} ${styles.off}`} />No aplica al módulo</span>
    </p>
  );
}

/** Converts the matrix selection into API permissions, dropping actions already covered by Total. */
export function toPermissions(value: Set<string>) {
  const pairs = [...value].map((item) => item.split(':').map(Number) as [number, number]);
  const full = new Set(pairs.filter(([, action]) => action === FULL).map(([module]) => module));
  return pairs.filter(([module, action]) => action === FULL || !full.has(module)).map(([module, action]) => ({ module, action }));
}

/** One readable line per module ("Cobros: Consultar, Alta"; "Alumnos: Total") for lists and summaries. */
export function permissionSummary(permissions: Permission[]) {
  const byModule = new Map<number, number[]>();
  for (const p of permissions) byModule.set(p.module, [...(byModule.get(p.module) ?? []), p.action]);
  return [...byModule.entries()].sort(([a], [b]) => a - b).map(([module, actions]) => ({
    module,
    text: `${MODULE_LABEL[module] ?? `Módulo ${module}`}: ${actions.includes(FULL) ? 'Total' : actions.sort((a, b) => a - b).map((a) => ACTION_LABEL[a]).join(', ')}`,
  }));
}
