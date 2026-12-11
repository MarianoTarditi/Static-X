import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { useSession } from '@/auth/provider';
import { accountKey, type Account, type Session } from '@/auth/session';
import { ErrorNotice, Loading } from '@/components/feedback';
import { Button } from '@/components/ui/button';
import { safeError } from '@/lib/api';

type AgendaItem = { id: string; name: string; startsAt: string; endsAt: string; room: string | null; isCancelled: boolean };
type Agenda = { items: AgendaItem[]; totalCount: number };
const zone = 'America/Argentina/Buenos_Aires';
const calendar = new Intl.DateTimeFormat('sv-SE', { timeZone: zone, year: 'numeric', month: '2-digit', day: '2-digit' });
const dateTime = new Intl.DateTimeFormat('es-AR', { timeZone: zone, dateStyle: 'short', timeStyle: 'short' });
const pageSize = 20;

function parseAgenda(value: unknown): Agenda {
  const agenda = value as Agenda | null;
  if (!agenda || !Number.isSafeInteger(agenda.totalCount) || agenda.totalCount < 0 || !Array.isArray(agenda.items) ||
    agenda.items.length > pageSize || agenda.items.some(item => !item || typeof item.id !== 'string' || typeof item.name !== 'string' ||
      typeof item.isCancelled !== 'boolean' || (item.room !== null && typeof item.room !== 'string') ||
      [item.startsAt, item.endsAt].some(date => typeof date !== 'string' || !Number.isFinite(Date.parse(date))))) throw new Error('Invalid trainer agenda');
  return agenda;
}

function addDays(date: string, days: number) {
  const next = new Date(`${date}T00:00:00Z`);
  next.setUTCDate(next.getUTCDate() + days);
  return next.toISOString().slice(0, 10);
}

export default function TrainerAgendaPage() {
  const { state, session } = useSession();
  if (state.status !== 'authenticated' || state.account.role !== 2 || state.account.gymId === null) return null;
  return <TrainerAgenda key={JSON.stringify(accountKey(state.account))} account={state.account} session={session} />;
}

function TrainerAgenda({ account, session }: { account: Account; session: Session }) {
  const [range, setRange] = useState(() => ({ from: calendar.format(new Date()), page: 1 }));
  const to = addDays(range.from, 7);
  const params = new URLSearchParams({ from: `${range.from}T00:00:00-03:00`, to: `${to}T00:00:00-03:00`, page: String(range.page), pageSize: String(pageSize) });
  const query = useQuery({ queryKey: ['trainer-agenda', ...accountKey(account), range], queryFn: async ({ signal }) =>
    parseAgenda(await session.privateGet(`/trainer/me/classes?${params}`, signal)) });
  const move = (days: number) => setRange(current => ({ from: addDays(current.from, days), page: 1 }));

  return <section className="page-content" aria-labelledby="trainer-agenda-title">
    <div className="page-heading"><div><h1 id="trainer-agenda-title">Mi agenda</h1>
      <p className="page-description">Clases asignadas en el gimnasio seleccionado. Horarios de Buenos Aires.</p></div>
      <Link to="/students">Ver mis alumnos</Link></div>
    <div className="directory-panel">
      <div className="directory-toolbar">
        <Button variant="outline" onClick={() => move(-7)}>Semana anterior</Button>
        <span>{range.from.split('-').reverse().join('/')} al {addDays(to, -1).split('-').reverse().join('/')}</span>
        <Button variant="outline" onClick={() => move(7)}>Semana siguiente</Button>
      </div>
      {query.isPending ? <Loading>Cargando agenda…</Loading> : null}
      {query.isError ? <ErrorNotice message={safeError(query.error, 'No se pudo cargar la agenda.')} retry={() => { void query.refetch(); }} /> : null}
      {query.data && query.data.items.length === 0 ? <div className="empty-state"><h2>No hay clases asignadas</h2><p>Consulte otra semana para ver sus próximas clases.</p></div> : null}
      {query.data?.items.length ? <div className="table-scroll" tabIndex={0} role="region" aria-label="Clases asignadas">
        <table><thead><tr><th scope="col">Clase</th><th scope="col">Inicio</th><th scope="col">Fin</th><th scope="col">Sala</th><th scope="col">Estado</th></tr></thead>
          <tbody>{query.data.items.map(item => <tr key={item.id}><th scope="row">{item.name}</th>
            <td><time dateTime={item.startsAt}>{dateTime.format(new Date(item.startsAt))}</time></td>
            <td><time dateTime={item.endsAt}>{dateTime.format(new Date(item.endsAt))}</time></td><td>{item.room ?? 'Sin sala asignada'}</td>
            <td>{item.isCancelled ? 'Cancelada' : 'Programada'}</td></tr>)}</tbody></table>
      </div> : null}
      {range.page > 1 || (query.data && query.data.totalCount > pageSize) ? <div className="pagination">
        <span aria-live="polite">Página {range.page}</span><div>
          <Button variant="outline" disabled={range.page <= 1 || query.isFetching} onClick={() => setRange(previous => ({ ...previous, page: previous.page - 1 }))}>Anterior</Button>
          <Button variant="outline" disabled={!query.data || range.page * pageSize >= query.data.totalCount || query.isFetching} onClick={() => setRange(previous => ({ ...previous, page: previous.page + 1 }))}>Siguiente</Button>
        </div></div> : null}
    </div>
  </section>;
}
