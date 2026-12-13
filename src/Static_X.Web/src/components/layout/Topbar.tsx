import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { SearchField } from '@/components/ui';
import { access } from '@/app/access';
import { accountKey, type Account } from '@/app/session';
import { NotificationBell } from '@/features/notifications/NotificationBell';
import { UserMenu } from './UserMenu';

/** 64 px bar: student search for staff (Ctrl K) and the user menu. */
export function Topbar({ account }: { account: Account }) {
  const navigate = useNavigate();
  const input = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState('');
  const staff = access.staff(account);

  useEffect(() => {
    if (!staff) return;
    const onKey = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') { event.preventDefault(); input.current?.focus(); }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [staff]);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const search = query.trim();
    navigate(search ? `/students?search=${encodeURIComponent(search)}` : '/students');
  };

  return (
    <header className="sx-topbar">
      {staff ? (
        <form role="search" onSubmit={submit} style={{ display: 'contents' }}>
          <SearchField ref={input} label="Buscar alumnos" placeholder="Buscá un alumno por nombre o email" shortcut="Ctrl K"
            value={query} onChange={(event) => setQuery(event.target.value)} maxLength={320} />
        </form>
      ) : null}
      <div className="sx-topbar-actions">
        {access.gymAdmin(account) ? <NotificationBell key={JSON.stringify(accountKey(account))} account={account} /> : null}
        <UserMenu account={account} />
      </div>
    </header>
  );
}
