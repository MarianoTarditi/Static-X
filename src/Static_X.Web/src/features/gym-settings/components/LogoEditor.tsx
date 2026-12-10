import { useRef, useState, type ChangeEvent } from 'react';
import { Button, Icon, Modal, useToast } from '@/components/ui';
import { formatBytes } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { LIMITS, LOGO_PATH, logoError, useSettingsMutations } from '../api';
import styles from './GymSettings.module.css';

const ACCEPTED = ['image/png', 'image/jpeg', 'image/webp'];

/** Client checks before upload; the API validates the real format and the 1024 × 1024 px limit. */
function validateLogo(file: File): string | null {
  if (file.size === 0) return 'La imagen está vacía. Elegí otra.';
  if (file.size > LIMITS.logoBytes) return 'El logo pesa más de 1 MB. Elegí una imagen más liviana.';
  if (!ACCEPTED.includes(file.type) && !/\.(png|jpe?g|webp)$/i.test(file.name)) return 'Elegí una imagen PNG, JPEG o WebP. No se aceptan SVG.';
  return null;
}

type LogoState = 'loading' | 'shown' | 'missing';

/**
 * Private gym logo: shown only through the authorized GET endpoint (404 means no logo), uploaded as raw image bytes
 * with CSRF (PUT) and removed with DELETE.
 */
export function LogoEditor({ name }: { name: string }) {
  const toast = useToast();
  const { uploadLogo, removeLogo } = useSettingsMutations();
  const input = useRef<HTMLInputElement>(null);
  const [version, setVersion] = useState(0);
  const [state, setState] = useState<LogoState>('loading');
  const [progress, setProgress] = useState<{ name: string; size: number; fraction: number } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const busy = uploadLogo.isPending || removeLogo.isPending;

  const reload = () => { setState('loading'); setVersion((value) => value + 1); };

  const onFile = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file || busy) return;
    const invalid = validateLogo(file);
    setError(invalid);
    if (invalid) return;
    setProgress({ name: file.name, size: file.size, fraction: 0 });
    try {
      await uploadLogo.mutateAsync({ file, onProgress: (fraction) => setProgress((current) => (current ? { ...current, fraction } : current)) });
      toast({ tone: 'success', title: 'Logo guardado' });
      reload();
    } catch (failure) {
      if (!isAbort(failure)) setError(logoError(failure));
    } finally {
      setProgress(null);
    }
  };

  const remove = async () => {
    try {
      await removeLogo.mutateAsync();
      setConfirming(false);
      toast({ tone: 'info', title: 'Logo quitado' });
      reload();
    } catch (failure) {
      if (isAbort(failure)) return;
      setConfirming(false);
      setError(logoError(failure));
    }
  };

  const initial = name.trim().charAt(0).toLocaleUpperCase('es-AR') || '?';
  return (
    <div className={styles.logoBox}>
      <div className={styles.logoFrame}>
        {state !== 'missing' ? (
          <img key={version} src={`/api${LOGO_PATH}${version ? `?v=${version}` : ''}`} alt={`Logo de ${name}`}
            className={state === 'shown' ? styles.logoImg : 'visually-hidden'}
            onLoad={() => setState('shown')} onError={() => setState('missing')} />
        ) : null}
        {state !== 'shown' ? <span className={styles.logoMark} aria-hidden="true">{initial}</span> : null}
      </div>
      <input ref={input} type="file" accept="image/png,image/jpeg,image/webp" className="visually-hidden" tabIndex={-1}
        aria-label="Elegir la imagen del logo" onChange={(event) => void onFile(event)} />
      <div className={styles.logoActions}>
        <Button size="sm" icon="upload" onClick={() => input.current?.click()} disabled={busy}>
          {state === 'shown' ? 'Cambiar' : 'Subir logo'}
        </Button>
        {state === 'shown' ? <Button size="sm" variant="ghost" onClick={() => setConfirming(true)} disabled={busy}>Quitar</Button> : null}
      </div>
      {progress ? (
        <div className="sx-file" role="status">
          <span className="sx-file-thumb"><Icon name="upload" /></span>
          <span className="sx-file-body">
            <strong>{progress.name}</strong>
            <small>Subiendo… {Math.round(progress.fraction * 100)} % · {formatBytes(progress.size)}</small>
            <span className="sx-progress" role="progressbar" aria-label="Progreso de la carga del logo" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(progress.fraction * 100)}><span style={{ width: `${Math.round(progress.fraction * 100)}%` }} /></span>
          </span>
        </div>
      ) : null}
      <p className={`sx-hint ${styles.logoHint}`}>{state === 'missing' ? 'Todavía no cargaste un logo. ' : ''}PNG, JPEG o WebP de hasta 1 MB y 1024 × 1024 px.</p>
      {error ? <p className={styles.err} role="alert">{error}</p> : null}
      <Modal open={confirming} onClose={() => setConfirming(false)} busy={removeLogo.isPending} title="¿Quitar el logo?"
        description="Vas a poder cargar otro cuando quieras."
        footer={<>
          <Button onClick={() => setConfirming(false)} disabled={removeLogo.isPending}>Cancelar</Button>
          <Button variant="danger" onClick={() => void remove()} loading={removeLogo.isPending}>Quitar logo</Button>
        </>} />
    </div>
  );
}
