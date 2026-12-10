import type { ReactNode } from 'react';

export type EmptyArt = 'list' | 'search' | 'error';

function Art({ kind }: { kind: EmptyArt }) {
  if (kind === 'search') {
    return (
      <svg className="sx-empty-art" viewBox="0 0 160 112" aria-hidden="true">
        <polygon className="a" points="24,16 120,16 136,32 136,96 40,96 24,80" />
        <circle className="soft" cx="76" cy="54" r="18" /><path className="line" d="M89 67l18 18" />
      </svg>
    );
  }
  return (
    <svg className={kind === 'error' ? 'sx-empty-art is-error' : 'sx-empty-art'} viewBox="0 0 160 112" aria-hidden="true">
      <polygon className="a" points="16,8 128,8 144,24 144,104 32,104 16,88" />
      <polygon className="b" points="40,32 72,32 80,40 80,72 48,72 40,64" />
      <path className="line" d="M92 40h32M92 56h24" /><path className="soft" d="M40 88h80" />
      <path className="c" d="M120 72l24-24v24z" />
    </svg>
  );
}

/** What happened, why, and a single main action. */
export function EmptyState({ title, children, action, art = 'list', role }: {
  title: string; children?: ReactNode; action?: ReactNode; art?: EmptyArt; role?: 'alert' | 'status';
}) {
  return (
    <div className="sx-empty" role={role}>
      <Art kind={art} />
      <h3 className="sx-subtitle">{title}</h3>
      {children ? <p>{children}</p> : null}
      {action}
    </div>
  );
}
