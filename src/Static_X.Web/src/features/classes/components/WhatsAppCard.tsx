import { useState } from 'react';
import { Badge, Button, Checkbox, Field, Icon, Modal, Skeleton, useToast } from '@/components/ui';
import { useCurrentGymName } from '@/features/memberships/api';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { useWhatsAppMutations, useWhatsAppStatus, WHATSAPP_PHONE, type WhatsAppChallenge } from '../api';
import { businessClock, countdownLabel } from '../time';
import { useTicker } from './StudentClassParts';
import appStyles from '@/features/student-app/screens/StudentApp.module.css';
import styles from '../screens/StudentClasses.module.css';

/** One-use verification code returned once by the API; kept in memory only and shown with its deadline. */
function ChallengeCode({ challenge }: { challenge: WhatsAppChallenge }) {
  const now = useTicker(1000);
  const remaining = Date.parse(challenge.expiresAt) - now;
  if (remaining <= 0) return <p className={appStyles.note} role="status">El código venció. Generá uno nuevo para verificar tu número.</p>;
  return (
    <>
      <p className={appStyles.note}>Enviá este código por WhatsApp, desde el número que autorizaste, al WhatsApp del gimnasio. Vence a las {businessClock(challenge.expiresAt)} (quedan <span role="timer" aria-live="off">{countdownLabel(remaining)}</span>).</p>
      <p className={styles.code} aria-label="Código de verificación">{challenge.challenge}</p>
    </>
  );
}

/** Per-gym WhatsApp authorization for waitlist notices: authorize a number, verify it with a code, or revoke. */
export function WhatsAppCard() {
  const toast = useToast();
  const gymName = useCurrentGymName();
  const status = useWhatsAppStatus();
  const { start, revoke } = useWhatsAppMutations();
  const [phone, setPhone] = useState('');
  const [authorized, setAuthorized] = useState(false);
  const [phoneError, setPhoneError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [challenge, setChallenge] = useState<WhatsAppChallenge | null>(null);
  const [revoking, setRevoking] = useState(false);
  const gym = gymName ?? 'este gimnasio';

  const submit = async () => {
    const value = phone.replace(/[\s-]/g, '');
    if (!WHATSAPP_PHONE.test(value)) { setPhoneError('Ingresá el número con + y código de país, sin espacios. Por ejemplo: +5493415550142'); return; }
    if (!authorized) { setFormError('Marcá la autorización para recibir avisos.'); return; }
    setFormError(null);
    try {
      setChallenge(await start.mutateAsync(value));
    } catch (error) {
      if (isAbort(error)) return;
      setFormError(error instanceof ApiError && error.status === 400 ? 'Revisá el número: tiene que ser internacional, con + y hasta 15 dígitos.' : errorMessage(error));
    }
  };

  const confirmRevoke = async () => {
    try {
      await revoke.mutateAsync();
      setRevoking(false);
      setChallenge(null);
      toast({ tone: 'info', title: 'Avisos por WhatsApp desactivados', description: `${gym} ya no puede avisarte por WhatsApp.` });
    } catch (error) {
      if (isAbort(error)) return;
      setRevoking(false);
      toast({ tone: 'danger', title: 'No pudimos desactivar los avisos', description: errorMessage(error) });
    }
  };

  let body;
  if (status.isError) {
    body = (
      <div role="alert">
        <p className={appStyles.note}>No pudimos cargar tus avisos por WhatsApp. {errorMessage(status.error)}</p>
        <Button size="sm" icon="refresh" style={{ marginTop: 12 }} onClick={() => void status.refetch()}>Probar de nuevo</Button>
      </div>
    );
  } else if (!status.data) {
    body = <Skeleton width="100%" height={64} />;
  } else if (status.data.isVerified) {
    body = <p className={appStyles.note}>Tu número está verificado. Si se libera un lugar en una lista de espera, {gym} te puede avisar por WhatsApp.</p>;
  } else {
    body = (
      <>
        {challenge ? <ChallengeCode challenge={challenge} />
          : status.data.isPending ? <p className={appStyles.note}>Falta verificar tu número. Si ya no tenés el código, generá uno nuevo.</p>
            : <p className={appStyles.note}>Autorizá a {gym} a avisarte por WhatsApp cuando se libere un lugar en una lista de espera. Vale solo para este gimnasio.</p>}
        <form className={styles.wa} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
          <Field label="Número de WhatsApp" type="tel" inputMode="tel" autoComplete="tel" maxLength={20} placeholder="+5493415550142"
            value={phone} error={phoneError ?? undefined} onChange={(event) => { setPhone(event.target.value); setPhoneError(null); }} />
          <Checkbox checked={authorized} onChange={(event) => { setAuthorized(event.target.checked); setFormError(null); }}
            label={`Autorizo a ${gym} a enviarme avisos de lista de espera por WhatsApp`} />
          {formError ? <p className={styles.err} role="alert">{formError}</p> : null}
          <Button type="submit" variant="primary" icon="whatsapp" loading={start.isPending}>{challenge || status.data.isPending ? 'Generar un código nuevo' : 'Autorizar y obtener el código'}</Button>
        </form>
      </>
    );
  }

  const enabled = status.data && (status.data.isVerified || status.data.isPending || challenge);
  return (
    <section className={`${appStyles.panel} ${styles.wa}`} aria-label="Avisos por WhatsApp">
      <div className={styles.waHead}>
        <h2><Icon name="whatsapp" />Avisos por WhatsApp</h2>
        {status.data ? (status.data.isVerified ? <Badge tone="success">Activados</Badge> : status.data.isPending || challenge ? <Badge tone="warning">Sin verificar</Badge> : <Badge>Desactivados</Badge>) : null}
      </div>
      {body}
      {enabled ? <Button size="sm" variant="ghost" onClick={() => setRevoking(true)}>Desactivar avisos</Button> : null}
      <Modal open={revoking} onClose={() => setRevoking(false)} busy={revoke.isPending} title="¿Desactivar los avisos por WhatsApp?"
        footer={<>
          <Button variant="secondary" onClick={() => setRevoking(false)} disabled={revoke.isPending}>Volver</Button>
          <Button variant="danger" onClick={() => void confirmRevoke()} loading={revoke.isPending}>Desactivar avisos</Button>
        </>}>
        <p className={appStyles.note}>{gym} deja de poder avisarte por WhatsApp y el código pendiente deja de servir. Tu lugar en las listas de espera no cambia.</p>
      </Modal>
    </section>
  );
}
