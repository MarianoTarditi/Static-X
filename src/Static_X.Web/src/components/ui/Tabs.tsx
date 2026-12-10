import { useId, useRef, type KeyboardEvent, type ReactNode } from 'react';

export interface TabItem { id: string; label: string; count?: number }

/** Underlined tabs (sx-tabs) with roving focus via arrow keys. Panels use `tabPanelProps`. */
export function Tabs({ items, active, onChange, label }: { items: TabItem[]; active: string; onChange: (id: string) => void; label: string }) {
  const base = useId();
  const refs = useRef<Array<HTMLButtonElement | null>>([]);
  const onKeyDown = (event: KeyboardEvent, index: number) => {
    const delta = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
    if (!delta) return;
    event.preventDefault();
    const next = (index + delta + items.length) % items.length;
    refs.current[next]?.focus();
    onChange(items[next]!.id);
  };
  return (
    <div className="sx-tabs" role="tablist" aria-label={label}>
      {items.map((item, index) => {
        const selected = item.id === active;
        return (
          <button key={item.id} ref={(node) => { refs.current[index] = node; }} type="button" role="tab"
            id={`${base}-tab-${item.id}`} aria-controls={`${base}-panel-${item.id}`} aria-selected={selected}
            tabIndex={selected ? 0 : -1} className={selected ? 'sx-tab is-active' : 'sx-tab'}
            onClick={() => onChange(item.id)} onKeyDown={(event) => onKeyDown(event, index)}>
            {item.label}{item.count !== undefined ? <span className="sx-tab-count">{item.count}</span> : null}
          </button>
        );
      })}
    </div>
  );
}

export function TabPanel({ children, label }: { children: ReactNode; label: string }) {
  return <div role="tabpanel" aria-label={label}>{children}</div>;
}

/** Segmented control for 2–4 filter options. */
export function Segmented<T extends string>({ options, value, onChange, label }: {
  options: Array<{ value: T; label: string; count?: number }>; value: T; onChange: (value: T) => void; label: string;
}) {
  return (
    <div className="sx-segmented" role="group" aria-label={label}>
      {options.map((option) => (
        <button key={option.value} type="button" className={option.value === value ? 'is-active' : undefined}
          aria-pressed={option.value === value} onClick={() => onChange(option.value)}>
          {option.label}{option.count !== undefined ? <> <span className="sx-num">{option.count}</span></> : null}
        </button>
      ))}
    </div>
  );
}
