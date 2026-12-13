import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAccount, useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Button, Field } from '@/components/ui';
import { businessClock } from '@/features/classes/time';
import styles from './StudentApp.module.css';

const path = '/student/me/fee-reminder-consent';

function parseConsent(value: unknown) {
  if (!value || typeof value !== 'object' || !('authorized' in value) || typeof value.authorized !== 'boolean')
    throw new Error('Invalid fee reminder consent');
  return { authorized: value.authorized, verified: 'isVerified' in value && value.isVerified === true,
    pending: 'isPending' in value && value.isPending === true };
}

export function FeeReminderConsentCard() {
  const account = useAccount();
  return <FeeReminderConsentForm key={JSON.stringify(accountKey(account))} />;
}

function FeeReminderConsentForm() {
  const account = useAccount();
  const { session, state } = useSession();
  const client = useQueryClient();
  const key = ['fee-reminder-consent', ...accountKey(account)];
  const sessionBusy = state.status !== 'authenticated' || state.busy;
  const [phone, setPhone] = useState('');
  const [challenge, setChallenge] = useState<{ message: string; expiresAt: string } | null>(null);
  const [invalidPhone, setInvalidPhone] = useState(false);
  const status = useQuery({ queryKey: key, enabled: !sessionBusy,
    queryFn: async ({ signal }) => parseConsent(await session.privateGet(path, signal)) });
  const save = useMutation({
    mutationFn: async (authorize: boolean) => parseConsent(await (authorize ? session.privatePut(path, undefined) : session.privateDelete(path))),
    onSuccess: (consent) => { client.setQueryData(key, consent); if (!consent.authorized) { setChallenge(null); setPhone(''); } },
    onError: () => void client.invalidateQueries({ queryKey: key }),
  });
  const verify = useMutation({
    mutationFn: async (number: string) => {
      const value = await session.privatePost(`${path}/verification`, { phone: number });
      if (!value || typeof value !== 'object' || !('message' in value) || typeof value.message !== 'string' ||
          !/^CUOTA [0-9A-F]{64}$/.test(value.message) || !('expiresAt' in value) || typeof value.expiresAt !== 'string' ||
          !Number.isFinite(Date.parse(value.expiresAt))) throw new Error('Invalid verification response');
      return { message: value.message, expiresAt: value.expiresAt };
    },
    onSuccess: (value) => { setChallenge(value); setPhone(''); void client.invalidateQueries({ queryKey: key }); },
    onError: () => { setChallenge(null); void client.invalidateQueries({ queryKey: key }); },
  });
  const busy = sessionBusy || save.isPending || verify.isPending || status.isFetching;

  return (
    <section className={styles.panel} aria-label="Recordatorios de cuota">
      <h2>Recordatorios de cuota</h2>
      <p>Autoriza a este gimnasio a enviarte recordatorios de vencimiento de cuota por WhatsApp. Los envíos aún no están habilitados.</p>
      {status.isError ? <p role="alert">No se pudo consultar la autorización. <Button size="sm" onClick={() => void status.refetch()}>Reintentar</Button></p>
        : status.data === undefined ? <p role="status">Consultando autorización…</p> : (
          <>
            <p role="status">{status.data.authorized ? 'Autorización registrada.' : 'Todavía no autorizaste estos recordatorios.'}</p>
            {status.data.authorized ? <>
              <p>{status.data.verified ? 'Número de WhatsApp verificado para los recordatorios de cuota.' : 'Número de WhatsApp sin verificar.'}</p>
              {!status.data.verified && challenge && status.data.pending ? <>
                <p>Envía este mensaje al WhatsApp del gimnasio desde el número indicado. Vence a las {businessClock(challenge.expiresAt)}.</p>
                <p style={{ overflowWrap: 'anywhere' }}><code>{challenge.message}</code></p>
              </> : null}
              {!status.data.verified || status.data.pending ? <Button size="sm" disabled={busy} onClick={() => void status.refetch()}>Consultar verificación</Button> : null}
              <form noValidate onSubmit={(event) => {
                event.preventDefault();
                const number = phone.trim();
                if (!/^\+[1-9][0-9]{1,14}$/.test(number)) { setInvalidPhone(true); return; }
                if (!busy) verify.mutate(number);
              }}>
                <Field label="Número de WhatsApp" type="tel" autoComplete="tel" maxLength={16} disabled={busy} value={phone}
                  hint="Usa el formato internacional con + y código de país, sin espacios."
                  error={invalidPhone ? 'Ingrese un número internacional válido.' : undefined}
                  onChange={(event) => { setPhone(event.target.value); setInvalidPhone(false); }} />
                <Button type="submit" size="sm" disabled={busy}> {status.data.verified ? 'Verificar otro número' : 'Generar código'}</Button>
              </form>
            </> : null}
            <Button size="sm" disabled={busy} loading={save.isPending} onClick={() => save.mutate(!status.data?.authorized)}>
              {status.data.authorized ? 'Retirar autorización' : 'Autorizar recordatorios'}
            </Button>
          </>
        )}
      {save.isError ? <p role="alert">No se pudo confirmar el cambio. Comprueba el estado y vuelve a intentarlo.</p> : null}
      {verify.isError ? <p role="alert">No se pudo generar el código. Comprueba la autorización y vuelve a intentarlo.</p> : null}
    </section>
  );
}
