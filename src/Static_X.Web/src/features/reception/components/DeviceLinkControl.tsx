import { useState, type FormEvent } from 'react';
import { Button, Field, Icon, Modal } from '@/components/ui';
import { parseDeviceLink, type DeviceLink, type HeartbeatState } from '../deviceLink';
import styles from './DeviceLinkControl.module.css';

const STATE_LABEL: Record<HeartbeatState, string> = {
  unlinked: 'Vincular tablet',
  checking: 'Conectando la tablet…',
  connected: 'Tablet conectada',
  rejected: 'Credencial rechazada',
  offline: 'Tablet sin conexión',
};

const STATE_DOT: Record<HeartbeatState, string | undefined> = {
  unlinked: undefined, checking: styles.dotMuted, connected: styles.dotOk, rejected: styles.dotBad, offline: styles.dotWarn,
};

/**
 * Reception-mode header control (no CheckInScreen prototype; placed in its top bar): shows the tablet heartbeat state
 * and opens a dialog to paste or remove the identifier and credential issued in Recepción › Tablets.
 */
export function DeviceLinkControl({ link, state, onChange }: { link: DeviceLink | null; state: HeartbeatState; onChange: (link: DeviceLink | null) => void }) {
  const [open, setOpen] = useState(false);
  const [id, setId] = useState('');
  const [token, setToken] = useState('');
  const [error, setError] = useState<string | null>(null);

  const close = () => { setOpen(false); setId(''); setToken(''); setError(null); };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const next = parseDeviceLink(id, token);
    if (!next) { setError('Revisá el identificador y la credencial: copialos tal como aparecen en Recepción › Tablets.'); return; }
    onChange(next);
    close();
  };
  const dot = STATE_DOT[state];

  return (
    <>
      <button type="button" className={`sx-btn sx-btn--ghost sx-btn--sm ${styles.trigger}`} onClick={() => setOpen(true)}
        aria-haspopup="dialog">
        {dot ? <span className={`${styles.dot} ${dot}`} aria-hidden="true" /> : <Icon name="tablet" />}
        {STATE_LABEL[state]}
      </button>
      {open ? (
        link ? (
          <Modal open title="Tablet vinculada" onClose={close}
            description="Esta tablet informa su conexión cada 30 segundos con su propia credencial. La credencial no sirve para iniciar sesión ni para validar pases."
            footer={<><Button onClick={close}>Cerrar</Button><Button variant="danger" onClick={() => { onChange(null); close(); }}>Desvincular</Button></>}>
            <div className={styles.facts}>
              <span className="sx-label">Identificador</span>
              <code className={styles.code}>{link.id}</code>
              <span className="sx-label">Estado</span>
              <span>{STATE_LABEL[state]}</span>
              {state === 'rejected' ? (
                <p className={styles.note} role="alert">La credencial no es válida o la tablet fue revocada. Registrá la tablet de nuevo en Recepción › Tablets y volvé a vincularla.</p>
              ) : state === 'offline' ? (
                <p className={styles.note}>No pudimos comunicarnos con el servidor. Volvemos a intentar en 30 segundos.</p>
              ) : null}
            </div>
          </Modal>
        ) : (
          <Modal open title="Vincular esta tablet" onClose={close}
            description="Pegá el identificador y la credencial que se mostraron al registrar la tablet en Recepción › Tablets. Así el panel sabe si está conectada."
            footer={<><Button onClick={close}>Cancelar</Button><Button variant="primary" type="submit" form="device-link">Vincular</Button></>}>
            <form id="device-link" className={styles.form} onSubmit={submit} noValidate>
              <Field label="Identificador" value={id} autoComplete="off" spellCheck={false} placeholder="00000000-0000-0000-0000-000000000000"
                onChange={(event) => setId(event.target.value)} />
              <Field label="Credencial" value={token} autoComplete="off" spellCheck={false} error={error ?? undefined}
                hint="64 caracteres. Se guarda solo en esta tablet." onChange={(event) => setToken(event.target.value)} />
            </form>
          </Modal>
        )
      ) : null}
    </>
  );
}
