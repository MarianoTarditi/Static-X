import { useLayoutEffect, type CSSProperties } from 'react';
import { createPortal } from 'react-dom';
import { Icon, type IconName } from './Icon';
import styles from './Menu.module.css';
import { useMenu } from './useMenu';

export interface MenuAction { label: string; icon?: IconName; onSelect: () => void; danger?: boolean; disabled?: boolean }

/** Action menu opened from a "more" icon button. Destructive actions go last, separated and in red. */
export function ActionMenu({ label, actions, triggerClassName = 'sx-btn sx-btn--ghost sx-btn--icon', triggerStyle, portal = false }: {
  label: string; actions: MenuAction[]; triggerClassName?: string; triggerStyle?: CSSProperties; portal?: boolean;
}) {
  const { open, toggle, close, triggerRef, menuRef } = useMenu<HTMLButtonElement>();
  useLayoutEffect(() => {
    if (!open || !portal) return;
    const position = () => {
      const trigger = triggerRef.current;
      const menu = menuRef.current;
      if (!trigger || !menu) return;
      const anchor = trigger.getBoundingClientRect();
      const { width, height } = menu.getBoundingClientRect();
      const gap = 8;
      const offset = 4;
      const above = window.innerHeight - anchor.bottom - gap < height + offset && anchor.top - gap > window.innerHeight - anchor.bottom - gap;
      menu.style.left = `${Math.max(gap, Math.min(anchor.right - width, window.innerWidth - width - gap))}px`;
      menu.style.top = `${Math.max(gap, Math.min(above ? anchor.top - height - offset : anchor.bottom + offset, window.innerHeight - height - gap))}px`;
      menu.style.visibility = 'visible';
    };
    position();
    window.addEventListener('scroll', position, true);
    window.addEventListener('resize', position);
    return () => {
      window.removeEventListener('scroll', position, true);
      window.removeEventListener('resize', position);
    };
  }, [open, portal, triggerRef, menuRef]);
  const safe = actions.filter((action) => !action.danger);
  const danger = actions.filter((action) => action.danger);
  const render = (action: MenuAction) => (
    <button key={action.label} type="button" role="menuitem" disabled={action.disabled}
      className={action.danger ? `sx-menu-item ${styles.danger}` : 'sx-menu-item'}
      onClick={() => { close(false); action.onSelect(); }}>
      {action.icon ? <Icon name={action.icon} /> : null}{action.label}
    </button>
  );
  const popup = open ? (
    <div ref={menuRef} className={`sx-menu ${styles.menu}${portal ? ` sx ${styles.portal}` : ''}`} role="menu" aria-label={label}
      style={portal ? { visibility: 'hidden' } : undefined}>
      {safe.map(render)}
      {safe.length > 0 && danger.length > 0 ? <hr /> : null}
      {danger.map(render)}
    </div>
  ) : null;
  return (
    <span className={styles.anchor}>
      <button ref={triggerRef} type="button" className={triggerClassName} style={triggerStyle}
        aria-label={label} aria-haspopup="menu" aria-expanded={open} onClick={toggle}>
        <Icon name="more" />
      </button>
      {portal && popup ? createPortal(popup, document.body) : popup}
    </span>
  );
}
