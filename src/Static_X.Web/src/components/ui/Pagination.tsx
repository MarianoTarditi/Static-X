import type { CSSProperties } from 'react';
import { formatCount } from '@/lib/format';
import { Icon } from './Icon';

/** Page numbers with gaps: always first, last and the neighbours of the current page. */
export function pageItems(current: number, total: number): Array<number | 'gap'> {
  if (total <= 1) return [1];
  const pages = new Set<number>([1, total, current - 1, current, current + 1]);
  if (current <= 3) [2, 3].forEach((page) => pages.add(page));
  if (current >= total - 2) [total - 1, total - 2].forEach((page) => pages.add(page));
  const sorted = [...pages].filter((page) => page >= 1 && page <= total).sort((a, b) => a - b);
  const items: Array<number | 'gap'> = [];
  sorted.forEach((page, index) => {
    const previous = sorted[index - 1];
    if (previous !== undefined && page - previous > 1) items.push('gap');
    items.push(page);
  });
  return items;
}

export interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  /** Plural noun for the summary, e.g. "alumnos". */
  noun?: string;
  onPageChange: (page: number) => void;
  className?: string;
  style?: CSSProperties;
}

/** "Mostrando 1–10 de 214" plus page buttons. */
export function Pagination({ page, pageSize, totalCount, noun, onPageChange, className, style }: PaginationProps) {
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const first = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const last = Math.min(totalCount, page * pageSize);
  return (
    <div className={className ? `sx-pagination ${className}` : 'sx-pagination'} style={style}>
      <p>Mostrando {formatCount(first)}–{formatCount(last)} de {formatCount(totalCount)}{noun ? ` ${noun}` : ''}</p>
      <nav className="sx-pages" aria-label="Paginación">
        <button type="button" className="sx-page is-edge" disabled={page <= 1} aria-label="Página anterior" onClick={() => onPageChange(page - 1)}>
          <Icon name="chevronLeft" />
        </button>
        {pageItems(page, totalPages).map((item, index) => item === 'gap'
          ? <span key={`gap-${index}`} className="sx-page-gap" aria-hidden="true">…</span>
          : (
            <button key={item} type="button" className={item === page ? 'sx-page is-current' : 'sx-page'}
              aria-current={item === page ? 'page' : undefined} aria-label={`Página ${item}`} onClick={() => onPageChange(item)}>
              {item}
            </button>
          ))}
        <button type="button" className="sx-page is-edge" disabled={page >= totalPages} aria-label="Página siguiente" onClick={() => onPageChange(page + 1)}>
          <Icon name="chevronRight" />
        </button>
      </nav>
    </div>
  );
}
