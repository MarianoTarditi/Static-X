import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { SearchField } from '@/components/ui';
import type { Account } from '@/app/session';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { UserMenu } from './UserMenu';

/** 64 px bar: student search for staff who can see students (Ctrl K) and the user menu. */
export function Topbar({ account }: { account: Account }) {
  const navigate = useNavigate();
  const input = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState('');
  const searchable = useCan().can(Module.Students, Action.View);

  useEffect(() => {
    if (!searchable) return;
    const onKey = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') { event.preventDefault(); input.current?.focus(); }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [searchable]);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const search = query.trim();
    navigate(search ? `/students?search=${encodeURIComponent(search)}` : '/students');
  };

  return (
    <header className="sx-topbar">
      {searchable ? (
        <form role="search" onSubmit={submit} style={{ display: 'contents' }}>
          <SearchField ref={input} label="Buscar alumnos" placeholder="Buscá un alumno por nombre o email" shortcut="Ctrl K"
            value={query} onChange={(event) => setQuery(event.target.value)} maxLength={320} />
        </form>
      ) : null}
      <div className="sx-topbar-actions">
        <UserMenu account={account} />
      </div>
    </header>
  );
}
