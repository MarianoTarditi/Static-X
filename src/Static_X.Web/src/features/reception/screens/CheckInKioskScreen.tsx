import { useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { useSession } from '@/app/SessionProvider';
import { Button } from '@/components/ui';
import { useCurrentGymName } from '@/features/memberships/api';
import { usePageTitle } from '@/lib/usePageTitle';
import styles from './CheckInKiosk.module.css';

type Result = 'admitted' | 'declined' | 'unavailable';

export function CheckInKioskScreen() {
  usePageTitle('Modo recepción');
  const { session } = useSession();
  const gymName = useCurrentGymName();
  const input = useRef<HTMLInputElement>(null);
  const submitting = useRef(false);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<Result | null>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const field = input.current;
    const dni = field?.value.trim();
    if (submitting.current || !field || !dni) return;
    submitting.current = true;
    field.value = '';
    setBusy(true);
    setResult(null);
    try {
      const response = await session.privatePost('/reception/dni/attempts', { dni });
      setResult(response === true ? 'admitted' : response === false ? 'declined' : 'unavailable');
    } catch {
      setResult('unavailable');
    } finally {
      submitting.current = false;
      setBusy(false);
      field.focus();
    }
  }

  return (
    <div className={`sx ${styles.kiosk}`}>
      <header className={styles.tb}>
        <span className={styles.brand}><img src="/brand/static-x-mark.svg" alt="" />{gymName ?? 'Static-X'}</span>
        <Link className="sx-btn sx-btn--ghost sx-btn--sm" to="/recepcion">Salir del modo recepción</Link>
      </header>
      <main className={styles.dni}>
        <h1>Ingreso al gimnasio</h1>
        <p>Ingrese su DNI y presione Enter.</p>
        <form onSubmit={(event) => void submit(event)} aria-busy={busy}>
          <label htmlFor="reception-dni">DNI</label>
          <input ref={input} id="reception-dni" className="sx-input" type="password" inputMode="numeric" autoFocus
            autoComplete="off" spellCheck={false} required maxLength={24} readOnly={busy} onInput={() => setResult(null)} />
          <Button type="submit" variant="primary" loading={busy}>Registrar ingreso</Button>
        </form>
        <p role="status" className={styles.dniResult}>{busy ? 'Verificando ingreso…' : result === 'admitted' ? 'Ingreso registrado' :
          result ? 'Consulte en recepción' : ''}</p>
        {result === 'unavailable' ? <p>No se pudo confirmar el ingreso.</p> : null}
      </main>
    </div>
  );
}
