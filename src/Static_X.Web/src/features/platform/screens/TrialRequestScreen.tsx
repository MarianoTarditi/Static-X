import { useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { AuthLayout } from '@/components/layout/AuthLayout';
import { Button, Field } from '@/components/ui';
import { ApiError, errorMessage, protectedPost } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import { usePageTitle } from '@/lib/usePageTitle';
import styles from './Platform.module.css';

export function TrialRequestScreen() {
  usePageTitle('Solicitar una prueba');
  const [busy, setBusy] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const inFlight = useRef(false);
  const attempt = useRef<{ signature: string; key: string } | null>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (inFlight.current) return;
    const fields = new FormData(event.currentTarget);
    const gymName = String(fields.get('gymName') ?? '').trim();
    const whatsApp = String(fields.get('whatsApp') ?? '').trim();
    if (!gymName || !/^\+[0-9 ()-]+$/.test(whatsApp) || !/^[1-9]\d{7,14}$/.test(whatsApp.replace(/\D/g, ''))) {
      setError('Indique el nombre del gimnasio y un número de WhatsApp en formato internacional.');
      return;
    }
    const signature = JSON.stringify([gymName, whatsApp]);
    if (attempt.current?.signature !== signature) attempt.current = { signature, key: newRequestKey() };
    inFlight.current = true;
    setBusy(true);
    setError(null);
    try {
      await protectedPost('/trial-requests', { key: attempt.current.key, gymName, whatsApp });
      setSent(true);
    } catch (cause) {
      if (cause instanceof ApiError && cause.status === 409) attempt.current = null;
      setError(errorMessage(cause));
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  }

  return (
    <AuthLayout headline="Static-X para" accent="su gimnasio" lead="Solicite una prueba para conocer la plataforma.">
      <h2>Solicitar una prueba</h2>
      {sent ? <p role="status">Recibimos su solicitud. Nuestro equipo se pondrá en contacto por WhatsApp.</p> : (
        <form className={styles.stack} onSubmit={(event) => void submit(event)}>
          <Field label="Nombre del gimnasio" name="gymName" required maxLength={200} disabled={busy} />
          <Field label="WhatsApp" name="whatsApp" required maxLength={40} type="tel" autoComplete="tel" disabled={busy}
            hint="Incluya el código internacional. Usaremos este número para contactarlo sobre la prueba." />
          {error ? <p role="alert">{error}</p> : null}
          <Button type="submit" variant="primary" loading={busy}>Enviar solicitud</Button>
        </form>
      )}
      <p><Link to="/login">Ir a inicio de sesión</Link></p>
    </AuthLayout>
  );
}
