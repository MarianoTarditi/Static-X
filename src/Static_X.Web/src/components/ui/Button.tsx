import type { ButtonHTMLAttributes, ReactNode, Ref } from 'react';
import { Icon, type IconName } from './Icon';
import { Spinner } from './Spinner';

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'brand';

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  size?: 'md' | 'sm';
  icon?: IconName;
  /** Renders an icon-only button; `aria-label` is then required. */
  iconOnly?: boolean;
  loading?: boolean;
  children?: ReactNode;
  ref?: Ref<HTMLButtonElement>;
}

/** Applies the sx-btn classes; only one primary action per zone. */
export function Button({ variant = 'secondary', size = 'md', icon, iconOnly, loading, className, children, disabled, type = 'button', ...rest }: ButtonProps) {
  const classes = ['sx-btn', `sx-btn--${variant}`];
  if (size === 'sm') classes.push('sx-btn--sm');
  if (iconOnly) classes.push('sx-btn--icon');
  if (className) classes.push(className);
  return (
    <button type={type} className={classes.join(' ')} disabled={disabled || loading} aria-busy={loading || undefined} {...rest}>
      {loading ? <Spinner /> : icon ? <Icon name={icon} /> : null}
      {children}
    </button>
  );
}
