import { useCallback, useState, type KeyboardEvent, type MouseEvent } from 'react';
import type { MenuPoint } from './Menu';

/** Elements inside a row that keep their own behaviour (and the browser menu) on click or right click. */
export const ROW_IGNORED = 'a, button, input, label, select, textarea, [role="menu"], [data-row-ignore]';

/**
 * Row context menu shared by every list table: right click, Shift+F10 or the context-menu key on a row
 * opens that row's ⋮ ActionMenu at the pointer (or next to the focused row). Pass `openAt(key)` to the row's ActionMenu.
 */
export function useRowContextMenu() {
  const [menu, setMenu] = useState<{ key: string | number; point: MenuPoint } | null>(null);

  const onContextMenu = useCallback((event: MouseEvent<HTMLElement>, key: string | number) => {
    if ((event.target as Element).closest(ROW_IGNORED)) return;
    event.preventDefault();
    // Focus the row first so Escape returns focus to it.
    event.currentTarget.focus({ preventScroll: true });
    setMenu({ key, point: { x: event.clientX, y: event.clientY } });
  }, []);

  /** Returns true when the key press opened the menu. */
  const onKeyDown = useCallback((event: KeyboardEvent<HTMLElement>, key: string | number) => {
    if (!(event.key === 'ContextMenu' || (event.shiftKey && event.key === 'F10'))) return false;
    event.preventDefault();
    const box = event.currentTarget.getBoundingClientRect();
    setMenu({ key, point: { x: box.right - 24, y: box.top + box.height / 2 } });
    return true;
  }, []);

  const openAt = useCallback((key: string | number) => (menu?.key === key ? menu.point : null), [menu]);

  /** Props for a `<tr>` whose ⋮ menu has items; rows without actions keep the native browser menu. */
  const rowProps = useCallback((key: string | number) => ({
    tabIndex: 0,
    'aria-keyshortcuts': 'Shift+F10 ContextMenu',
    onContextMenu: (event: MouseEvent<HTMLElement>) => onContextMenu(event, key),
    onKeyDown: (event: KeyboardEvent<HTMLElement>) => { onKeyDown(event, key); },
  }), [onContextMenu, onKeyDown]);

  return { onContextMenu, onKeyDown, openAt, rowProps };
}
