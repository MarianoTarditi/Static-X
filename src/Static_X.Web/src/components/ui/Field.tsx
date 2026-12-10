import { useId, type InputHTMLAttributes, type ReactNode } from 'react';

export interface FieldProps extends InputHTMLAttributes<HTMLInputElement> {
  label: string;
  hint?: ReactNode;
  error?: string;
  inputClassName?: string;
}

/** Label above, input, then hint or error text, always associated for assistive technology. */
export function Field({ label, hint, error, id, className, inputClassName, ...input }: FieldProps) {
  const generated = useId();
  const inputId = id ?? generated;
  const describedBy = error ? `${inputId}-error` : hint ? `${inputId}-hint` : undefined;
  return (
    <div className={className}>
      <label className="sx-label" htmlFor={inputId}>{label}</label>
      <Input id={inputId} invalid={Boolean(error)} aria-describedby={describedBy} className={inputClassName} {...input} />
      {error ? <p className="sx-error-text" id={`${inputId}-error`}>{error}</p>
        : hint ? <p className="sx-hint" id={`${inputId}-hint`}>{hint}</p> : null}
    </div>
  );
}

export interface InputProps extends InputHTMLAttributes<HTMLInputElement> { invalid?: boolean }

export function Input({ invalid, className, ...rest }: InputProps) {
  const classes = ['sx-input'];
  if (invalid) classes.push('is-error');
  if (className) classes.push(className);
  return <input className={classes.join(' ')} aria-invalid={invalid || undefined} {...rest} />;
}
