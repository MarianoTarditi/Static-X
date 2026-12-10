import { Avatar } from './Avatar';

/** Avatar + name + secondary line, as used in tables and menus. */
export function Person({ name, detail, size = 'sm' }: { name: string; detail?: string; size?: 'sm' | 'md' }) {
  return (
    <span className="sx-person">
      <Avatar name={name} size={size} />
      <span><strong>{name}</strong>{detail ? <small>{detail}</small> : null}</span>
    </span>
  );
}
