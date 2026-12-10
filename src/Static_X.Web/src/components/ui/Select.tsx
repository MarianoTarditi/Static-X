import { useId, type SelectHTMLAttributes } from 'react';
import { Icon } from './Icon';

export interface SelectOption { value: string; label: string }
export interface SelectProps extends SelectHTMLAttributes<HTMLSelectElement> {
  label: string;
  options: SelectOption[];
  error?: string;
}

/** Native select styled as sx-input sx-select with the trailing chevron. */
export function Select({ label, options, error, id, className, ...rest }: SelectProps) {
  const generated = useId();
  const selectId = id ?? generated;
  return (
    <div className={className}>
      <label className="sx-label" htmlFor={selectId}>{label}</label>
      <span className="sx-field-icon">
        <select id={selectId} className={error ? 'sx-input sx-select is-error' : 'sx-input sx-select'} style={{ paddingLeft: 12 }}
          aria-invalid={error ? true : undefined} aria-describedby={error ? `${selectId}-error` : undefined} {...rest}>
          {options.map((option) => <option key={option.value} value={option.value}>{option.label}</option>)}
        </select>
        <Icon name="chevronDown" className="is-end" />
      </span>
      {error ? <p className="sx-error-text" id={`${selectId}-error`}>{error}</p> : null}
    </div>
  );
}
