import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Badge, Button, ConfirmDialog, Icon, Skeleton, useToast } from '@/components/ui';
import { useSession } from '@/app/SessionProvider';
import { BUSINESS_TIME_ZONE, businessToday } from '@/lib/dates';
import { formatDate } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useAccountSessions, useRevokeOtherSessions, type AccountSession } from '../api';
import styles from '../screens/Account.module.css';

const clockFormat = new Intl.DateTimeFormat('en-GB', { timeZone: BUSINESS_TIME_ZONE, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
const businessDateOf = (instant: string) => businessToday(new Date(instant));
const businessClock = (instant: string) => clockFormat.format(new Date(instant));

/** "03/12/2026 a las 19:05" in Buenos Aires time. */
const when = (instant: string) => `${formatDate(businessDateOf(instant))} a las ${businessClock(instant)}`;

/** Connected devices card: GET /api/account/sessions, CSRF DELETE /api/account/sessions/{id} and POST .../revoke-others. */
export function SessionsSection() {
  const { session } = useSession();
  const toast = useToast();
  const queryClient = useQueryClient();
  const sessions = useAccountSessions();
  const [closing, setClosing] = useState<AccountSession | null>(null);
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const rows = sessions.data?.pages.flat() ?? [];
  const revokeOthers = useRevokeOtherSessions();
  const [closingOthers, setClosingOthers] = useState(false);
  const [othersFailure, setOthersFailure] = useState<string | null>(null);
  const hasOthers = rows.some((row) => !row.isCurrent);

  const confirmOthers = async () => {
    setOthersFailure(null);
    try {
      await revokeOthers.mutateAsync();
      setClosingOthers(false);
      toast({ tone: 'success', title: 'Sesiones cerradas', description: 'Los demás dispositivos van a tener que iniciar sesión de nuevo.' });
    } catch (error) {
      if (!isAbort(error)) setOthersFailure(errorMessage(error));
    }
  };

  const confirm = async () => {
    if (!closing) return;
    const target = closing;
    setBusy(true); setFailure(null);
    try {
      await session.revokeSession(target.id, target.isCurrent);
      // Closing the current session ends it here too: the sign-in screen takes over.
      if (target.isCurrent) return;
      setClosing(null);
      setBusy(false);
      toast({ tone: 'success', title: 'Sesión cerrada', description: 'Ese dispositivo va a tener que iniciar sesión de nuevo.' });
    } catch (error) {
      if (isAbort(error)) return;
      setBusy(false);
      // Keep the dialog open with the reason inline, the same pattern as every other confirmation.
      setFailure(error instanceof ApiError && error.status === 404
        ? 'Esa sesión ya no estaba activa. Actualizamos la lista.' : errorMessage(error));
    }
    void queryClient.invalidateQueries({ queryKey: ['account', 'sessions'] });
  };

  let list;
  if (sessions.isPending) {
    list = (
      <ul className={`sx-rows ${styles.ses}`} aria-busy="true" aria-label="Cargando dispositivos">
        {[0, 1].map((row) => <li key={row}><Skeleton width={36} height={36} /><span className={styles.d}><Skeleton width="60%" height={12} /></span></li>)}
      </ul>
    );
  } else if (sessions.isError && rows.length === 0) {
    list = (
      <div className="sx-card-body">
        <p className={styles.err} role="alert">
          No pudimos cargar tus dispositivos.{' '}
          <button type="button" className={`sx-link ${styles.linkButton}`} onClick={() => void sessions.refetch()}>Probar de nuevo</button>
        </p>
      </div>
    );
  } else if (rows.length === 0) {
    list = <div className="sx-card-body"><p className="sx-hint" style={{ margin: 0 }}>No hay dispositivos conectados para mostrar.</p></div>;
  } else {
    list = (
      <ul className={`sx-rows ${styles.ses}`}>
        {rows.map((item) => (
          <li key={item.id}>
            <span className={styles.di} aria-hidden="true"><Icon name={item.isCurrent ? 'smartphone' : 'key'} /></span>
            <span className={styles.d}>
              <strong>{item.deviceLabel ?? 'Navegador desconocido'}{item.isCurrent ? <> · <span>Este dispositivo</span></> : null}</strong>
              <small>Inició el {when(item.createdAt)}. Vence el {when(item.expiresAt)}.</small>
            </span>
            {item.isCurrent ? <Badge tone="success">Actual</Badge> : null}
            <Button variant="ghost" size="sm" onClick={() => setClosing(item)}
              aria-label={item.isCurrent ? 'Cerrar la sesión actual' : `Cerrar la sesión iniciada el ${when(item.createdAt)}`}>Cerrar</Button>
          </li>
        ))}
      </ul>
    );
  }

  return (
    <>
      <div className="sx-card-head">
        <div><h3>Dispositivos conectados</h3><p>Si no reconocés alguno, cerrá su sesión y cambiá la contraseña.</p></div>
        <Button size="sm" variant="ghost" disabled={!hasOthers || revokeOthers.isPending} onClick={() => setClosingOthers(true)}>Cerrar las demás sesiones</Button>
      </div>
      <div className={styles.sesViewport} role="region" aria-label="Lista de dispositivos conectados" tabIndex={0}>
        {list}
        {sessions.hasNextPage ? (
          <div className={styles.more}>
            <Button size="sm" variant="ghost" loading={sessions.isFetchingNextPage} onClick={() => void sessions.fetchNextPage()}>Ver más dispositivos</Button>
          </div>
        ) : null}
      </div>
      <ConfirmDialog open={closing !== null} onCancel={() => { setClosing(null); setFailure(null); }} busy={busy} tone="danger" error={failure}
        confirmLabel="Cerrar sesión" busyLabel="Cerrando…" onConfirm={() => void confirm()}
        title={closing?.isCurrent ? '¿Cerrar la sesión actual?' : '¿Cerrar esta sesión?'}
        description={closing?.isCurrent
          ? 'Vas a salir de Static-X en este dispositivo. Tus otras sesiones siguen abiertas.'
          : closing ? `La sesión iniciada el ${when(closing.createdAt)} se cierra en su próxima acción. Las demás siguen abiertas.` : undefined} />
      <ConfirmDialog open={closingOthers} onCancel={() => { setClosingOthers(false); setOthersFailure(null); }} busy={revokeOthers.isPending} tone="danger"
        error={othersFailure} confirmLabel="Cerrar las demás" busyLabel="Cerrando…" onConfirm={() => void confirmOthers()}
        title="¿Cerrar las demás sesiones?"
        description="Todos tus otros dispositivos van a tener que iniciar sesión de nuevo. Este dispositivo sigue conectado." />
    </>
  );
}
