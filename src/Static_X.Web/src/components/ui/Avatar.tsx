import { initials } from '@/lib/format';

export type AvatarSize = 'sm' | 'md' | 'lg' | 'xl';

/** Initials avatar in Inter 600. `name` may be a full name or an email. */
export function Avatar({ name, size = 'md', className }: { name: string; size?: AvatarSize; className?: string }) {
  const classes = ['sx-avatar'];
  if (size !== 'md') classes.push(`sx-avatar--${size}`);
  if (className) classes.push(className);
  return <span className={classes.join(' ')} aria-hidden="true">{initials(name)}</span>;
}
