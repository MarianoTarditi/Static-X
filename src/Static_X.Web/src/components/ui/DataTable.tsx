import { type KeyboardEvent, type MouseEvent, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { ActionMenu, type MenuAction } from './Menu';
import { ROW_IGNORED, useRowContextMenu } from './useRowContextMenu';
import { Pagination, type PaginationProps } from './Pagination';
import { SkeletonRows } from './Skeleton';
import { usePageReserve } from './usePageReserve';
import dt from './DataTable.module.css';

/** Sortable header state: the column shows an arrow when active and toggles on click. */
export interface DataTableSort { active: boolean; descending: boolean; onSort: () => void }

export interface DataTableColumn<T> {
  key: string;
  /** Visible header; `hiddenHeader` keeps it for screen readers only. */
  header: string;
  hiddenHeader?: boolean;
  cell: (row: T) => ReactNode;
  /** Applied to the header and every cell of the column. */
  className?: string;
  /** Fixed width for the column (`<col>`), keeps widths stable across filters and pages. */
  width?: string;
  numeric?: boolean;
  sort?: DataTableSort;
  title?: (row: T) => string | undefined;
}

export interface DataTableSelection<T> {
  isSelected: (row: T) => boolean;
  onToggle: (row: T) => void;
  onTogglePage: (rows: T[], select: boolean) => void;
  /** True when no more unselected rows can be added. */
  full?: boolean;
  pageLabel: string;
  rowLabel: (row: T) => string;
}

export interface DataTableProps<T> {
  /** Accessible name of the table. */
  label: string;
  columns: DataTableColumn<T>[];
  /** `undefined` renders the loading skeleton. */
  rows: T[] | undefined;
  rowKey: (row: T) => string | number;
  /** Row ⋮ menu; also opened with right click on the row and with Shift+F10 or the context-menu key. */
  rowActions?: (row: T) => MenuAction[];
  actionsLabel?: (row: T) => string;
  /** One frequent action shown as an icon button next to the ⋮ menu. */
  quickAction?: (row: T) => ReactNode;
  /** Width of the actions column; wider when a quick action sits next to the ⋮ menu. */
  actionsWidth?: string;
  /** Opens the record: plain click navigates, middle or Ctrl/Cmd click opens a new tab. */
  rowHref?: (row: T) => string;
  rowClassName?: (row: T) => string | undefined;
  selection?: DataTableSelection<T>;
  /** Card heading (title, description and its own actions) for tables embedded in a page section. */
  heading?: ReactNode;
  /** Renders the wrapper as a labelled section. */
  regionLabel?: string;
  /** Content after the table and pagination (load-more footers, tips). */
  children?: ReactNode;
  /** Filters and search, always above the table. */
  toolbar?: ReactNode;
  /** Bulk actions bar, shown between the toolbar and the table. */
  bulkbar?: ReactNode;
  /** Rendered instead of the table when present (load failure). */
  error?: ReactNode;
  /** Rendered instead of the table when the loaded page is empty. */
  empty?: ReactNode;
  pagination?: Omit<PaginationProps, 'className'> | null;
  /** Totals row(s) rendered in <tfoot> once rows are loaded. */
  footer?: ReactNode;
  skeletonRows?: number;
  className?: string;
  tableClassName?: string;
  /** Minimum height (px) of the table body, so the card lines up with a neighbouring column; the pagination stays fixed below it. */
  bodyMinHeight?: number;
}

/** Minimum width (px) of a column without a fixed width, such as the person column. */
const MIN_FLEX_COLUMN = 160;
/** Rendered height (px) of a list row (56px cell plus its border) and of the header row. */
const ROW_HEIGHT = 57;
const HEADER_HEIGHT = 41;

/** Shared list table: one structure for header, toolbar, states, rows, ⋮ actions and pagination across every screen. */
export function DataTable<T>({
  label, columns, rows, rowKey, rowActions, actionsLabel, quickAction, actionsWidth, rowHref, rowClassName, selection, toolbar, bulkbar, error, empty,
  pagination, footer, skeletonRows = 8, className, tableClassName, heading, regionLabel, children, bodyMinHeight,
}: DataTableProps<T>) {
  const navigate = useNavigate();
  // Multi-page lists keep the body at a full page's height so the pagination bar never moves on the last page.
  const { attach: attachReserve, style: reserveStyle } = usePageReserve({
    enabled: !!pagination && pagination.totalCount > pagination.pageSize,
    pageSize: pagination?.pageSize ?? 0, rowCount: rows?.length, rowHeight: ROW_HEIGHT, headerHeight: HEADER_HEIGHT,
  });
  const contextMenu = useRowContextMenu();
  const ignored = (event: { target: EventTarget }) => (event.target as Element).closest(ROW_IGNORED) !== null;
  const selectedOnPage = rows && selection ? rows.filter(selection.isSelected).length : 0;
  const allOnPage = rows !== undefined && rows.length > 0 && selectedOnPage === rows.length;
  const columnCount = columns.length + (selection ? 1 : 0) + (rowActions ? 1 : 0);
  const fixedWidths = columns.some((column) => column.width);
  // Fixed layout gives flexible columns only the leftover width: reserve room for them so they never collapse on narrow screens.
  const px = (value: string | undefined) => (value?.endsWith('px') ? Number.parseFloat(value) : 0);
  const minWidth = fixedWidths ? columns.reduce((sum, column) => sum + (column.width ? px(column.width) : MIN_FLEX_COLUMN), 0)
    + (selection ? 48 : 0) + (rowActions ? px(actionsWidth) || 64 : 0) : undefined;

  const open = (event: MouseEvent, row: T) => {
    if (!rowHref || event.button > 1 || ignored(event) || window.getSelection()?.toString()) return;
    const path = rowHref(row);
    if (event.button === 1 || event.ctrlKey || event.metaKey) window.open(path, '_blank', 'noopener');
    else navigate(path);
  };
  const rowKeyDown = (event: KeyboardEvent<HTMLTableRowElement>, row: T, key: string | number, hasActions: boolean) => {
    // Enter on the focused row itself (not on an inner link or button) opens the record like a click.
    if (rowHref && event.key === 'Enter' && event.target === event.currentTarget) {
      event.preventDefault();
      const path = rowHref(row);
      if (event.ctrlKey || event.metaKey) window.open(path, '_blank', 'noopener');
      else navigate(path);
      return;
    }
    if (hasActions) contextMenu.onKeyDown(event, key);
  };

  let body: ReactNode;
  if (error) body = <div className={dt.tableError}>{error}</div>;
  else if (rows && rows.length === 0 && empty) body = empty;
  else {
    body = (
      <div className="sx-table-scroll">
        <table className={`sx-table ${dt.table} ${dt.list}${fixedWidths ? ` ${dt.fixed}` : ''}${tableClassName ? ` ${tableClassName}` : ''}`} aria-label={label}
          style={minWidth ? { minWidth: Math.max(720, minWidth) } : undefined}>
          {fixedWidths ? (
            <colgroup>
              {selection ? <col className={dt.colCheck} /> : null}
              {columns.map((column) => <col key={column.key} style={column.width ? { width: column.width } : undefined} />)}
              {rowActions ? <col className={dt.colActions} style={actionsWidth ? { width: actionsWidth } : undefined} /> : null}
            </colgroup>
          ) : null}
          <thead>
            <tr>
              {selection ? (
                <th scope="col" className={dt.check}>
                  <input type="checkbox" className="sx-check" aria-label={selection.pageLabel} checked={allOnPage}
                    ref={(node) => { if (node) node.indeterminate = selectedOnPage > 0 && !allOnPage; }}
                    disabled={!rows || rows.length === 0 || (!allOnPage && selection.full)}
                    onChange={() => rows && selection.onTogglePage(rows, !allOnPage)} />
                </th>
              ) : null}
              {columns.map((column) => {
                const classes = [column.numeric ? 'sx-num' : '', column.className ?? ''].filter(Boolean).join(' ') || undefined;
                if (column.hiddenHeader) return <th key={column.key} scope="col" className={classes}><span className="visually-hidden">{column.header}</span></th>;
                if (!column.sort) return <th key={column.key} scope="col" className={classes}>{column.header}</th>;
                const { active, descending, onSort } = column.sort;
                return (
                  <th key={column.key} scope="col" className={classes} aria-sort={active ? (descending ? 'descending' : 'ascending') : undefined}>
                    <button type="button" className={dt.sortButton} onClick={onSort}
                      aria-label={`${column.header}. Ordenar ${active && !descending ? 'descendente' : 'ascendente'}`}>
                      {active ? `${column.header} ${descending ? '↓' : '↑'}` : column.header}
                    </button>
                  </th>
                );
              })}
              {rowActions ? <th scope="col" className={dt.act}><span className="visually-hidden">Acciones</span></th> : null}
            </tr>
          </thead>
          <tbody aria-busy={!rows || undefined}>
            {!rows ? <SkeletonRows rows={skeletonRows} columns={columnCount} /> : rows.map((row) => {
              const key = rowKey(row);
              const selected = selection?.isSelected(row) ?? false;
              const actions = rowActions?.(row) ?? [];
              const classes = [selected ? 'is-selected' : '', rowHref ? dt.clickable : '', rowClassName?.(row) ?? ''].filter(Boolean).join(' ') || undefined;
              return (
                <tr key={key} className={classes} tabIndex={actions.length > 0 || rowHref ? 0 : undefined}
                  aria-keyshortcuts={actions.length > 0 ? 'Shift+F10 ContextMenu' : undefined}
                  onClick={rowHref ? (event) => open(event, row) : undefined}
                  onAuxClick={rowHref ? (event) => open(event, row) : undefined}
                  onContextMenu={actions.length > 0 ? (event) => contextMenu.onContextMenu(event, key) : undefined}
                  onKeyDown={actions.length > 0 || rowHref ? (event) => rowKeyDown(event, row, key, actions.length > 0) : undefined}>
                  {selection ? (
                    <td className={dt.check} data-row-ignore>
                      <input type="checkbox" className="sx-check" aria-label={selection.rowLabel(row)} checked={selected}
                        disabled={!selected && selection.full} onChange={() => selection.onToggle(row)} />
                    </td>
                  ) : null}
                  {columns.map((column) => (
                    <td key={column.key} data-label={column.hiddenHeader ? undefined : column.header} title={column.title?.(row)}
                      className={[column.numeric ? 'sx-num' : '', column.className ?? ''].filter(Boolean).join(' ') || undefined}>
                      {column.cell(row)}
                    </td>
                  ))}
                  {rowActions ? (
                    <td className={dt.act} data-row-ignore>
                      {quickAction?.(row)}
                      {actions.length > 0 ? (
                        <ActionMenu portal openAt={contextMenu.openAt(key)}
                          label={actionsLabel?.(row) ?? 'Más acciones'} actions={actions} />
                      ) : null}
                    </td>
                  ) : null}
                </tr>
              );
            })}
          </tbody>
          {rows && footer ? <tfoot>{footer}</tfoot> : null}
        </table>
      </div>
    );
  }

  const Wrapper = regionLabel ? 'section' : 'div';
  const bodyStyle = bodyMinHeight ? { ...reserveStyle, minHeight: Math.max(bodyMinHeight, Number(reserveStyle?.minHeight ?? 0)) } : reserveStyle;
  return (
    <Wrapper className={className ? `sx-table-wrap ${className}` : 'sx-table-wrap'} aria-label={regionLabel}>
      {heading ? <div className="sx-card-head">{heading}</div> : null}
      {toolbar ? <div className={`sx-filterbar ${dt.toolbar}`}>{toolbar}</div> : null}
      {bulkbar}
      <div ref={attachReserve} className={dt.body} style={bodyStyle}>{body}</div>
      {pagination && rows && !error && !(rows.length === 0 && empty) ? <Pagination className={dt.pagination} {...pagination} /> : null}
      {children}
    </Wrapper>
  );
}

/** Section header shared by every list screen: title, one-line summary and the primary actions on the right. */
export function PageHeader({ title, description, actions }: { title: string; description?: ReactNode; actions?: ReactNode }) {
  return (
    <div className="sx-page-head">
      <div><h1>{title}</h1>{description ? <p>{description}</p> : null}</div>
      {actions ? <div className="sx-actions">{actions}</div> : null}
    </div>
  );
}
