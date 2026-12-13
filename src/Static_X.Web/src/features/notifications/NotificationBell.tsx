import { useEffect, useId, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { useSession } from '@/app/SessionProvider';
import { accountKey, type Account } from '@/app/session';
import { Button, Icon } from '@/components/ui';
import { isIsoDate } from '@/lib/dates';
import { centsToPesosInput, formatCount, formatDate } from '@/lib/format';
import { isAbort } from '@/lib/http';
import styles from './NotificationBell.module.css';

type Notice = { id: string; businessDate: string; readAt: string | null } & (
  { kind: 'cashClosingDiscrepancy' | 'paymentVoided'; cents: number } |
  { kind: 'classCancelled'; className: string; classStartsAt: string; releasedBookings: number }
);
const classSchedule = new Intl.DateTimeFormat('es-AR', {
  timeZone: 'America/Argentina/Buenos_Aires', dateStyle: 'short', timeStyle: 'short',
});
const validId = (value: unknown): value is string => typeof value === 'string' && /^[1-9]\d{0,18}$/.test(value);

function parsePage(value: unknown): { items: Notice[]; unreadCount: number; nextBeforeId: string | null } {
  const p = value as Record<string, unknown> | null;
  if (!p || typeof p.unreadCount !== 'number' || !Number.isSafeInteger(p.unreadCount) || p.unreadCount < 0 ||
      !Array.isArray(p.items) || (p.nextBeforeId !== null && !validId(p.nextBeforeId))) throw new Error('Invalid inbox page');
  return { unreadCount: p.unreadCount, nextBeforeId: p.nextBeforeId, items: p.items.map((value: unknown) => {
    const item = value as Record<string, unknown> | null;
    if (!item || !validId(item.id) || !isIsoDate(item.businessDate) ||
        (item.readAt !== null && (typeof item.readAt !== 'string' || !Number.isFinite(Date.parse(item.readAt))))) throw new Error('Invalid inbox entry');
    const common = { id: item.id, businessDate: item.businessDate, readAt: item.readAt };
    if (item.kind === 'classCancelled') {
      if (typeof item.className !== 'string' || typeof item.classStartsAt !== 'string' || !Number.isFinite(Date.parse(item.classStartsAt)) ||
          typeof item.releasedBookings !== 'number' || !Number.isSafeInteger(item.releasedBookings) || item.releasedBookings < 0) throw new Error('Invalid class cancellation notice');
      return { ...common, kind: item.kind, className: item.className, classStartsAt: item.classStartsAt, releasedBookings: item.releasedBookings };
    }
    if (item.kind !== 'cashClosingDiscrepancy' && item.kind !== 'paymentVoided') throw new Error('Invalid notice kind');
    const cents = item.kind === 'paymentVoided' ? item.amountCents : item.differenceCents;
    if (typeof cents !== 'number' || !Number.isSafeInteger(cents)) throw new Error('Invalid notice amount');
    return { ...common, kind: item.kind, cents };
  }) };
}

export function NotificationBell({ account }: { account: Account }) {
  return <NotificationInbox account={account} />;
}

export function NotificationInbox({ account, history = false }: { account: Account; history?: boolean }) {
  const { session, state } = useSession();
  const client = useQueryClient();
  const panelId = useId();
  const anchor = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [cursors, setCursors] = useState<string[]>([]);
  const [error, setError] = useState(false);
  const beforeId = cursors.at(-1);
  const scope = ['notifications', ...accountKey(account)];
  const params = new URLSearchParams();
  if (unreadOnly) params.set('unreadOnly', 'true');
  if (beforeId) params.set('beforeId', beforeId);
  const search = params.toString();
  const inbox = useQuery({
    queryKey: [...scope, search],
    queryFn: async ({ signal }) => parsePage(await session.privateGet(`/notifications${search ? `?${search}` : ''}`, signal)),
    enabled: state.status === 'authenticated' && !state.busy,
  });
  const mark = useMutation({
    mutationFn: (id: string | null) => session.privatePatch(id ? `/notifications/${id}/read` : '/notifications/read-all'),
    onSettled: () => client.invalidateQueries({ queryKey: scope }),
  });

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: MouseEvent) => { if (event.target instanceof Node && !anchor.current?.contains(event.target)) setOpen(false); };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && anchor.current?.contains(document.activeElement)) { setOpen(false); trigger.current?.focus(); }
    };
    document.addEventListener('mousedown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  const count = inbox.data?.unreadCount;
  const updateRead = async (id: string | null) => {
    setError(false);
    try { await mark.mutateAsync(id); if (id === null) setCursors([]); }
    catch (cause) { if (!isAbort(cause)) setError(true); }
  };
  const selectFilter = (onlyUnread: boolean) => { setUnreadOnly(onlyUnread); setCursors([]); };
  const groups = new Map<string, Notice[]>();
  for (const item of inbox.data?.items ?? []) {
    const day = history ? item.businessDate : '';
    const items = groups.get(day);
    if (items) items.push(item);
    else groups.set(day, [item]);
  }
  return (
    <div ref={anchor} className={history ? undefined : styles.anchor}>
      {!history ? <button ref={trigger} type="button" className="sx-iconbtn" aria-expanded={open} aria-controls={open ? panelId : undefined}
        aria-label={count === undefined ? 'Notificaciones' : `Notificaciones: ${formatCount(count)} sin leer`}
        onClick={() => { if (!open) { setError(false); void inbox.refetch(); } setOpen(!open); }}>
        <Icon name="bell" />
        {count ? <span className={styles.badge} aria-hidden="true">{count > 99 ? '99+' : count}</span> : null}
      </button> : null}
      {history || open ? (
        <section id={panelId} className={history ? `sx-card ${styles.history}` : styles.panel}
          aria-label={history ? 'Historial de notificaciones' : 'Bandeja de notificaciones'} aria-busy={inbox.isFetching}>
          <div className={styles.header}>
            <h2>{history ? 'Avisos del gimnasio seleccionado' : 'Notificaciones'}</h2>
            <Button size="sm" variant="ghost" disabled={!count || mark.isPending} onClick={() => void updateRead(null)}>Marcar todo como leído</Button>
          </div>
          <div className="sx-segmented" role="group" aria-label="Filtrar notificaciones">
            <button type="button" className={!unreadOnly ? 'is-active' : undefined} aria-pressed={!unreadOnly} onClick={() => selectFilter(false)}>Todas</button>
            <button type="button" className={unreadOnly ? 'is-active' : undefined} aria-pressed={unreadOnly} onClick={() => selectFilter(true)}>Sin leer</button>
          </div>
          {error ? <p role="alert">No se pudo confirmar la lectura. Vuelva a intentarlo.</p> : null}
          {inbox.isError ? <p role="alert">No se pudieron cargar las notificaciones. <Button size="sm" onClick={() => void inbox.refetch()}>Reintentar</Button></p> : null}
          {inbox.isPending ? <p role="status">Cargando notificaciones…</p> : null}
          {inbox.data ? (
            <>
              {groups.size ? [...groups.keys()].sort().reverse().map((day) => (
                <div key={day}>
                {day ? <h3 className={styles.day}><time dateTime={day}>{formatDate(day)}</time></h3> : null}
                <ul className={styles.list}>
                  {groups.get(day)!.map((item) => (
                    <li key={item.id} className={item.readAt ? styles.item : `${styles.item} ${styles.unread}`}>
                      <Icon name={item.kind === 'classCancelled' ? 'calendar' : 'cash'} />
                      <div>{item.kind === 'classCancelled' ? (
                        <><strong>Clase cancelada</strong><p>{item.className} · {classSchedule.format(new Date(item.classStartsAt))}</p>
                          <p>{formatCount(item.releasedBookings)} {item.releasedBookings === 1 ? 'reserva liberada' : 'reservas liberadas'}</p></>
                      ) : (
                        <><strong>{item.kind === 'paymentVoided' ? 'Pago anulado' : 'Cierre de caja con diferencia'}</strong>
                          <p>{formatDate(item.businessDate)} · {item.kind === 'paymentVoided' ? 'Importe anulado:' : item.cents < 0 ? 'Faltante de' : 'Sobrante de'} $ {centsToPesosInput(Math.abs(item.cents))}</p></>
                      )}
                        {!item.readAt ? <Button size="sm" variant="ghost" disabled={mark.isPending} onClick={() => void updateRead(item.id)}>Marcar como leída</Button> : null}
                      </div>
                    </li>
                  ))}
                </ul>
                </div>
              )) : <p>{unreadOnly ? 'No hay notificaciones sin leer.' : 'No hay notificaciones en esta página.'}</p>}
              <div className={styles.footer}>
                {beforeId ? <Button size="sm" onClick={() => setCursors((current) => current.slice(0, -1))}>Más recientes</Button> : null}
                {inbox.data.nextBeforeId ? <Button size="sm" onClick={() => setCursors([...cursors, inbox.data.nextBeforeId!])}>Más antiguas</Button> : null}
              </div>
            </>
          ) : beforeId ? <Button size="sm" onClick={() => setCursors([])}>Volver al inicio</Button> : null}
          <div className={styles.footer}>
            <Link to="/account#notification-preferences" onClick={() => setOpen(false)}>Elegir qué me llega</Link>
            {!history ? <Link to="/notificaciones" onClick={() => setOpen(false)}>Ver todas</Link> : null}
          </div>
        </section>
      ) : null}
    </div>
  );
}
