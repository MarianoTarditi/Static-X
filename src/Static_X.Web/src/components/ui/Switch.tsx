import type { InputHTMLAttributes, ReactNode } from 'react';

export interface SwitchProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'type' | 'role'> {
  label: ReactNode;
  description?: ReactNode;
}

/** On/off switch with text on the left, as in the design preview. */
export function Switch({ label, description, ...rest }: SwitchProps) {
  return (
    <label className="sx-choice" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
      <span>{label}{description ? <small>{description}</small> : null}</span>
      <input type="checkbox" role="switch" className="sx-switch" {...rest} />
    </label>
  );
}
