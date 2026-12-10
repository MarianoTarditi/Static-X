import { forwardRef, type InputHTMLAttributes } from 'react';
import { Icon } from './Icon';

export interface SearchFieldProps extends InputHTMLAttributes<HTMLInputElement> {
  /** Accessible name; search fields carry no visible label in the design. */
  label: string;
  shortcut?: string;
  className?: string;
}

/** Search input with the leading magnifier and optional keyboard shortcut hint. */
export const SearchField = forwardRef<HTMLInputElement, SearchFieldProps>(function SearchField({ label, shortcut, className, ...rest }, ref) {
  return (
    <label className={className ? `sx-field-icon ${className}` : 'sx-field-icon'}>
      <Icon name="search" />
      <input ref={ref} className="sx-input" type="search" aria-label={label} {...rest} />
      {shortcut ? <span className="sx-kbd" aria-hidden="true">{shortcut}</span> : null}
    </label>
  );
});
