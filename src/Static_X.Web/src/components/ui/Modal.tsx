import { useEffect, useId, useRef, type ReactNode, type RefObject } from 'react';
import { createPortal } from 'react-dom';
import { Icon } from './Icon';
import styles from './Modal.module.css';
import { restoreFocus, takeMenuTrigger } from './focusReturn';

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

export interface ModalProps {
  open: boolean;
  title: string;
  description?: ReactNode;
  onClose: () => void;
  children?: ReactNode;
  footer?: ReactNode;
  /** Prevents closing while an operation is in flight. */
  busy?: boolean;
  /** Small label above the title ("Paso 1 de 2…"). */
  eyebrow?: string;
  /** Renders without the standard head; the title then only names the dialog for assistive technology. */
  headless?: boolean;
  /** Content above the head or body (a status band). */
  banner?: ReactNode;
  className?: string;
  bodyClassName?: string;
  /** Element focused when the dialog opens (defaults to the first field, else the last action). */
  initialFocus?: RefObject<HTMLElement | null>;
}

/** Dialog over sx-overlay: title with the question, body, footer with Cancelar and the verb. */
export function Modal({ open, title, description, onClose, children, footer, busy, eyebrow, headless, banner, className, bodyClassName, initialFocus }: ModalProps) {
  const titleId = useId();
  const descriptionId = useId();
  const dialog = useRef<HTMLDivElement>(null);
  const closeRef = useRef(onClose);
  const busyRef = useRef(busy);
  const focusRef = useRef(initialFocus);
  useEffect(() => { closeRef.current = onClose; busyRef.current = busy; focusRef.current = initialFocus; });

  useEffect(() => {
    if (!open) return;
    const previous = document.activeElement as HTMLElement | null;
    // Opened from a menu item: that item unmounts, so focus returns to the menu trigger instead.
    const fallback = takeMenuTrigger();
    const node = dialog.current;
    const focusables = node?.querySelectorAll<HTMLElement>(FOCUSABLE);
    const firstField = node?.querySelector<HTMLElement>('input:not([disabled]), select:not([disabled]), textarea:not([disabled])');
    (focusRef.current?.current ?? firstField ?? focusables?.[focusables.length - 1] ?? node)?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !busyRef.current) { event.stopPropagation(); closeRef.current(); return; }
      if (event.key !== 'Tab' || !node) return;
      const items = [...node.querySelectorAll<HTMLElement>(FOCUSABLE)];
      if (items.length === 0) return;
      const first = items[0]!;
      const last = items[items.length - 1]!;
      if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
      else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
    };
    document.addEventListener('keydown', onKeyDown);
    const overflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    return () => {
      document.removeEventListener('keydown', onKeyDown);
      document.body.style.overflow = overflow;
      restoreFocus(previous, fallback);
    };
  }, [open]);

  if (!open) return null;
  return createPortal(
    <div className={`sx sx-overlay ${styles.overlay}`} onMouseDown={(event) => { if (event.target === event.currentTarget && !busy) onClose(); }}>
      <div ref={dialog} className={className ? `sx-modal ${className}` : 'sx-modal'} role="dialog" aria-modal="true"
        aria-labelledby={headless ? undefined : titleId} aria-label={headless ? title : undefined}
        aria-describedby={description ? descriptionId : undefined} tabIndex={-1}>
        {banner}
        {headless ? null : (
          <div className="sx-modal-head">
            <div>
              {eyebrow ? <span className="sx-eyebrow">{eyebrow}</span> : null}
              <h2 id={titleId} className="sx-title">{title}</h2>
              {description ? <p id={descriptionId} className="sx-hint" style={{ marginTop: 4 }}>{description}</p> : null}
            </div>
            <button type="button" className="sx-close" aria-label="Cerrar" onClick={onClose} disabled={busy}><Icon name="close" /></button>
          </div>
        )}
        {children ? <div className={bodyClassName ? `sx-modal-body ${bodyClassName}` : 'sx-modal-body'}>{children}</div> : null}
        {footer ? <div className="sx-modal-foot">{footer}</div> : null}
      </div>
    </div>,
    document.body,
  );
}
