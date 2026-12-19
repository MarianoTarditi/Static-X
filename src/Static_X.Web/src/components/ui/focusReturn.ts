/**
 * Remembers the trigger of the menu whose item was just chosen. A dialog opened from a menu item cannot return focus to
 * that item (it is unmounted when the menu closes), so the dialog falls back to this trigger instead.
 */
let lastMenuTrigger: HTMLElement | null = null;

export function rememberMenuTrigger(trigger: HTMLElement | null) { lastMenuTrigger = trigger; }

/** Returns and forgets the remembered trigger. */
export function takeMenuTrigger(): HTMLElement | null {
  const trigger = lastMenuTrigger;
  lastMenuTrigger = null;
  return trigger;
}

/** Focuses the element that opened a dialog, or the fallback when that element left the document. */
export function restoreFocus(previous: HTMLElement | null, fallback: HTMLElement | null) {
  const usable = (element: HTMLElement | null) => element && element.isConnected && element !== document.body && !element.hidden;
  const target = usable(previous) ? previous : usable(fallback) ? fallback : null;
  target?.focus();
}
