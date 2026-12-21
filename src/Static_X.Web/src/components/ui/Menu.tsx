import { useEffect, useLayoutEffect, useRef, type CSSProperties } from 'react';
import { createPortal } from 'react-dom';
import { Icon, type IconName } from './Icon';
import styles from './Menu.module.css';
import { useMenu } from './useMenu';
import { rememberMenuTrigger } from './focusReturn';

/** Viewport coordinates at which a portal menu opens (e.g. a row context menu); each new object reopens it. */
export interface MenuPoint { x: number; y: number }

export interface MenuAction { label: string; icon?: IconName; onSelect: () => void; danger?: boolean; disabled?: boolean }

/** Action menu opened from a "more" icon button. Destructive actions go last, separated and in red. */
export function ActionMenu({ label, actions, triggerClassName = 'sx-btn sx-btn--ghost sx-btn--icon', triggerStyle, portal = false, openAt, hideTrigger = false }: {
  label: string; actions: MenuAction[]; triggerClassName?: string; triggerStyle?: CSSProperties; portal?: boolean;
  /** Renders no visible trigger: the menu opens only through openAt (row context menus with their own buttons). */
  hideTrigger?: boolean;
  /** Opens the menu on demand; portal menus are placed at these coordinates instead of below the trigger. */
  openAt?: MenuPoint | null;
}) {
  const { open, setOpen, toggle, close, triggerRef, menuRef, returnFocusRef } = useMenu<HTMLButtonElement>();
  const pointRef = useRef<MenuPoint | null>(null);
  useEffect(() => {
    if (!openAt) return;
    pointRef.current = portal ? openAt : null;
    // Context menus return focus to whatever opened them (a focused row), not to the more button.
    const active = document.activeElement;
    returnFocusRef.current = active instanceof HTMLElement && active !== document.body ? active : null;
    setOpen(true);
  }, [openAt, portal, setOpen, returnFocusRef]);
  useLayoutEffect(() => {
    if (!open || !portal) return;
    const position = () => {
      const trigger = triggerRef.current;
      const menu = menuRef.current;
      if (!trigger || !menu) return;
      const point = pointRef.current;
      const anchor = point ? { top: point.y, bottom: point.y, right: point.x } : trigger.getBoundingClientRect();
      const { width, height } = menu.getBoundingClientRect();
      const gap = 8;
      const offset = point ? 0 : 4;
      const above = window.innerHeight - anchor.bottom - gap < height + offset && anchor.top - gap > window.innerHeight - anchor.bottom - gap;
      const left = point ? point.x : anchor.right - width;
      menu.style.left = `${Math.max(gap, Math.min(left, window.innerWidth - width - gap))}px`;
      menu.style.top = `${Math.max(gap, Math.min(above ? anchor.top - height - offset : anchor.bottom + offset, window.innerHeight - height - gap))}px`;
      menu.style.visibility = 'visible';
    };
    position();
    // A menu opened at a point (context menu) closes on any outside scroll; trigger menus follow their button.
    const onScroll = (event: Event) => {
      if (pointRef.current && !(event.target instanceof Node && menuRef.current?.contains(event.target))) close(false);
      else position();
    };
    window.addEventListener('scroll', onScroll, true);
    window.addEventListener('resize', position);
    return () => {
      window.removeEventListener('scroll', onScroll, true);
      window.removeEventListener('resize', position);
    };
  }, [open, portal, triggerRef, menuRef, openAt, close]);
  const safe = actions.filter((action) => !action.danger);
  const danger = actions.filter((action) => action.danger);
  const render = (action: MenuAction) => (
    <button key={action.label} type="button" role="menuitem" disabled={action.disabled}
      className={action.danger ? `sx-menu-item ${styles.danger}` : 'sx-menu-item'}
      onClick={() => { rememberMenuTrigger(triggerRef.current); close(false); action.onSelect(); }}>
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
        aria-label={label} aria-haspopup="menu" aria-expanded={open} hidden={hideTrigger} tabIndex={hideTrigger ? -1 : undefined}
        onClick={() => { pointRef.current = null; returnFocusRef.current = null; toggle(); }}>
        <Icon name="more" />
      </button>
      {portal && popup ? createPortal(popup, document.body) : popup}
    </span>
  );
}
