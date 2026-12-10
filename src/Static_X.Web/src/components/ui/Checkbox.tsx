import type { InputHTMLAttributes, ReactNode } from 'react';

export interface CheckboxProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'type'> {
  label: ReactNode;
  description?: ReactNode;
}

/** Checkbox with its label to the right (sx-choice). */
export function Checkbox({ label, description, ...rest }: CheckboxProps) {
  return (
    <label className="sx-choice">
      <input type="checkbox" className="sx-cb" {...rest} />
      <span>{label}{description ? <small>{description}</small> : null}</span>
    </label>
  );
}
