import { Icon, type IconName } from './Icon';
import styles from './Menu.module.css';
import { useMenu } from './useMenu';

export interface FilterOption<T extends string> { value: T; label: string }

/** Filter chip ("Medio: Todos") that opens a single-choice menu. */
export function FilterMenu<T extends string>({ label, icon = 'filter', value, options, onChange }: {
  label: string; icon?: IconName; value: T; options: Array<FilterOption<T>>; onChange: (value: T) => void;
}) {
  const { open, toggle, close, triggerRef, menuRef } = useMenu<HTMLButtonElement>();
  const current = options.find((option) => option.value === value) ?? options[0];
  return (
    <span className={styles.anchor}>
      <button ref={triggerRef} type="button" className="sx-filter-chip" aria-haspopup="menu" aria-expanded={open} onClick={toggle}>
        <Icon name={icon} />{label}: <b>{current?.label}</b><Icon name="chevronDown" />
      </button>
      {open ? (
        <div ref={menuRef} className={`sx-menu ${styles.menu}`} role="menu" aria-label={label}>
          {options.map((option) => (
            <button key={option.value} type="button" role="menuitemradio" aria-checked={option.value === value}
              className={option.value === value ? 'sx-menu-item is-active' : 'sx-menu-item'}
              onClick={() => { close(); onChange(option.value); }}>
              {option.value === value ? <Icon name="check" /> : <span className={styles.spacer} aria-hidden="true" />}{option.label}
            </button>
          ))}
        </div>
      ) : null}
    </span>
  );
}
