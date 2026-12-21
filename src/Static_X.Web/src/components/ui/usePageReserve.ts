import { useLayoutEffect, useState, type CSSProperties } from 'react';

export interface PageReserveOptions {
  /** Reserve only while the list spans several pages (or the card must keep a fixed height). */
  enabled: boolean;
  pageSize: number;
  /** Rows on the current page; `undefined` while loading. */
  rowCount: number | undefined;
  /** Expected height of one row, in px (minimum; taller rows are measured on full pages). */
  rowHeight: number;
  /** Fixed chrome inside the reserved area, such as the table header, in px. */
  headerHeight?: number;
}

/**
 * Keeps a paginated list body at the height of a full page so the pagination bar stays in place on short pages.
 * The space is a CSS min-height on the container (`attach` callback ref + `style`), never filler rows, so screen readers announce only real rows.
 * Full pages are measured and the largest height wins, so taller rows never overflow the reserve.
 */
export function usePageReserve({ enabled, pageSize, rowCount, rowHeight, headerHeight = 0 }: PageReserveOptions) {
  const [node, setNode] = useState<HTMLElement | null>(null);
  const [measured, setMeasured] = useState(0);
  const full = enabled && rowCount === pageSize;

  useLayoutEffect(() => {
    const content = node?.firstElementChild;
    if (!full || !(content instanceof HTMLElement) || typeof ResizeObserver === 'undefined') return undefined;
    const observer = new ResizeObserver(() => setMeasured((previous) => Math.max(previous, content.offsetHeight)));
    observer.observe(content);
    return () => observer.disconnect();
  }, [node, full, rowCount]);

  const style: CSSProperties | undefined = enabled
    ? { minHeight: Math.max(headerHeight + pageSize * rowHeight, measured) }
    : undefined;
  return { attach: setNode, style };
}
