import { useId, useState, type CSSProperties, type KeyboardEvent, type Ref } from 'react';
import styles from './ExerciseNameField.module.css';

const fold = (text: string) => text.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().trim();

/** Case- and accent-insensitive matches: prefix matches first, then other contains matches; the exact value is excluded. */
export function matchNames(options: readonly string[], query: string, limit = 8): string[] {
  const needle = fold(query);
  if (!needle) return [];
  const prefix: string[] = [];
  const contains: string[] = [];
  for (const option of options) {
    const folded = fold(option);
    if (folded === needle) continue;
    if (folded.startsWith(needle)) prefix.push(option);
    else if (folded.includes(needle)) contains.push(option);
  }
  return [...prefix, ...contains].slice(0, limit);
}

/**
 * Exercise name input with an ARIA combobox of names used before.
 * Arrow keys move the highlight, Enter picks it, Esc closes; Enter without a highlight is passed to `onEnter`.
 */
export function ExerciseNameField({ value, options, onChange, onEnter, inputRef, label, className, invalid, maxLength }: {
  value: string; options: readonly string[]; onChange: (value: string) => void; onEnter: (event: KeyboardEvent<HTMLInputElement>) => void;
  inputRef?: Ref<HTMLInputElement>; label: string; className?: string; invalid?: boolean; maxLength: number;
}) {
  const listId = useId();
  const [open, setOpen] = useState(false);
  const [highlight, setHighlight] = useState(-1);
  const [anchor, setAnchor] = useState<CSSProperties | null>(null);
  const matches = open ? matchNames(options, value) : [];
  const expanded = matches.length > 0;

  const place = (input: HTMLInputElement) => {
    const rect = input.getBoundingClientRect();
    setAnchor({ top: rect.bottom + 4, left: rect.left, minWidth: Math.max(rect.width, 220) });
  };
  const pick = (name: string) => { onChange(name); setOpen(false); setHighlight(-1); };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      if (!expanded) { if (event.key === 'ArrowDown') { place(event.currentTarget); setOpen(true); } return; }
      event.preventDefault();
      const step = event.key === 'ArrowDown' ? 1 : -1;
      setHighlight((current) => { const next = current + step; return next >= matches.length ? -1 : next < -1 ? matches.length - 1 : next; });
      return;
    }
    if (event.key === 'Escape' && expanded) { event.preventDefault(); setOpen(false); setHighlight(-1); return; }
    if (event.key === 'Enter' && expanded && highlight >= 0 && highlight < matches.length) { event.preventDefault(); pick(matches[highlight]!); return; }
    if (event.key === 'Enter') { setOpen(false); setHighlight(-1); onEnter(event); }
  };

  return (
    <>
      <input ref={inputRef} className={className} value={value} aria-label={label} placeholder="Nombre del ejercicio" maxLength={maxLength}
        aria-invalid={invalid || undefined} role="combobox" aria-autocomplete="list" aria-expanded={expanded} aria-controls={listId}
        aria-activedescendant={expanded && highlight >= 0 && highlight < matches.length ? `${listId}-${highlight}` : undefined} autoComplete="off"
        onChange={(event) => { onChange(event.target.value); place(event.target); setOpen(true); setHighlight(-1); }}
        onBlur={() => { setOpen(false); setHighlight(-1); }} onKeyDown={onKeyDown} />
      <ul id={listId} role="listbox" aria-label={`Ejercicios usados antes para ${label}`} className={styles.list} hidden={!expanded} style={anchor ?? undefined}>
        {matches.map((name, index) => (
          <li key={name} id={`${listId}-${index}`} role="option" aria-selected={index === highlight} className={index === highlight ? styles.on : undefined}
            onMouseDown={(event) => { event.preventDefault(); pick(name); }}>{name}</li>
        ))}
      </ul>
    </>
  );
}
