import type { CSSProperties } from 'react';
import { Icon, type IconName } from './Icon';
import styles from './Menu.module.css';
import { useMenu } from './useMenu';

export interface MenuAction { label: string; icon?: IconName; onSelect: () => void; danger?: boolean; disabled?: boolean }

/** Action menu opened from a "more" icon button. Destructive actions go last, separated and in red. */
export function ActionMenu({ label, actions, triggerClassName = 'sx-btn sx-btn--ghost sx-btn--icon', triggerStyle }: {
  label: string; actions: MenuAction[]; triggerClassName?: string; triggerStyle?: CSSProperties;
}) {
  const { open, toggle, close, triggerRef, menuRef } = useMenu<HTMLButtonElement>();
  const safe = actions.filter((action) => !action.danger);
  const danger = actions.filter((action) => action.danger);
  const render = (action: MenuAction) => (
    <button key={action.label} type="button" role="menuitem" disabled={action.disabled}
      className={action.danger ? `sx-menu-item ${styles.danger}` : 'sx-menu-item'}
      onClick={() => { close(false); action.onSelect(); }}>
      {action.icon ? <Icon name={action.icon} /> : null}{action.label}
    </button>
  );
  return (
    <span className={styles.anchor}>
      <button ref={triggerRef} type="button" className={triggerClassName} style={triggerStyle}
        aria-label={label} aria-haspopup="menu" aria-expanded={open} onClick={toggle}>
        <Icon name="more" />
      </button>
      {open ? (
        <div ref={menuRef} className={`sx-menu ${styles.menu}`} role="menu" aria-label={label}>
          {safe.map(render)}
          {safe.length > 0 && danger.length > 0 ? <hr /> : null}
          {danger.map(render)}
        </div>
      ) : null}
    </span>
  );
}
