import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey, type Account } from '@/app/session';
import { Button, useToast } from '@/components/ui';
import { isAbort } from '@/lib/http';

interface Preferences { cashClosingDiscrepancy: boolean; paymentVoided: boolean; classCancelled: boolean }

function parsePreferences(value: unknown): Preferences {
  const data = value as Partial<Preferences> | null;
  if (!data || typeof data.cashClosingDiscrepancy !== 'boolean' || typeof data.paymentVoided !== 'boolean') throw new Error('Invalid notification preferences');
  if (data.classCancelled !== undefined && typeof data.classCancelled !== 'boolean') throw new Error('Invalid class preference');
  return { cashClosingDiscrepancy: data.cashClosingDiscrepancy, paymentVoided: data.paymentVoided, classCancelled: data.classCancelled ?? true };
}

export function NotificationPreferences({ account }: { account: Account }) {
  const { session, state } = useSession();
  const client = useQueryClient();
  const toast = useToast();
  const key = ['notification-preferences', ...accountKey(account)];
  const query = useQuery({ queryKey: key, enabled: state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }) => parsePreferences(await session.privateGet('/notifications/preferences', signal)) });
  const save = useMutation({
    mutationFn: (value: Preferences) => session.privatePut('/notifications/preferences', value),
    onSuccess: (_, value) => { client.setQueryData(key, value); toast({ tone: 'success', title: 'Preferencias guardadas' }); },
    onError: (error) => { if (!isAbort(error)) toast({ tone: 'danger', title: 'No se pudieron guardar las preferencias' }); },
  });
  const data = query.data;

  return (
    <section id="notification-preferences" className="sx-card" aria-labelledby="notification-preferences-title" style={{ scrollMarginTop: '80px' }}>
      <div className="sx-card-head"><div><h3 id="notification-preferences-title">Preferencias de notificaciones</h3>
        <p>Elija qué avisos quiere recibir en el gimnasio seleccionado. Los cambios se aplican a avisos futuros.</p></div></div>
      <div className="sx-card-body">
        {query.isPending ? <p role="status">Cargando preferencias…</p> : query.isError ? (
          <p role="alert">No se pudieron cargar las preferencias. <Button size="sm" onClick={() => void query.refetch()}>Reintentar</Button></p>
        ) : data ? (
          <fieldset disabled={save.isPending || state.status !== 'authenticated' || state.busy}>
            <legend>Tipos de aviso</legend>
            <div><label><input type="checkbox" checked={data.cashClosingDiscrepancy}
              onChange={(event) => save.mutate({ ...data, cashClosingDiscrepancy: event.target.checked })} /> Cierre de caja con diferencia</label></div>
            <div><label><input type="checkbox" checked={data.paymentVoided}
              onChange={(event) => save.mutate({ ...data, paymentVoided: event.target.checked })} /> Pago anulado</label></div>
            <div><label><input type="checkbox" checked={data.classCancelled}
              onChange={(event) => save.mutate({ ...data, classCancelled: event.target.checked })} /> Clase cancelada</label></div>
          </fieldset>
        ) : null}
      </div>
    </section>
  );
}
