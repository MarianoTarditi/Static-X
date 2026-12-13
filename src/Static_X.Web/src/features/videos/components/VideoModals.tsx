import { useEffect, useId, useRef, useState, type DragEvent } from 'react';
import { Button, Field, Icon, Modal, Select } from '@/components/ui';
import { formatBytes } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { CATEGORY_LABEL, contentUrl, validateFile, videoError, type LibraryVideo, type UploadInput, type VideoCategory } from '../api';
import styles from './Videos.module.css';

/** Drop zone (sx-drop) with a keyboard-reachable file chooser; always offers "elegilo", not only dragging. */
export function FileDrop({ file, onFile, error }: { file: File | null; onFile: (file: File | null) => void; error?: string | null }) {
  const [over, setOver] = useState(false);
  const inputId = useId();
  const onDrop = (event: DragEvent) => {
    event.preventDefault();
    setOver(false);
    onFile(event.dataTransfer.files[0] ?? null);
  };
  return (
    <div>
      <label htmlFor={inputId} className={`sx-drop ${styles.dropzone}${over ? ' is-over' : ''}`}
        onDragOver={(event) => { event.preventDefault(); setOver(true); }} onDragLeave={() => setOver(false)} onDrop={onDrop}>
        <Icon name="upload" />
        {file ? (
          <span><strong className={styles.fileName}>{file.name}</strong>, {formatBytes(file.size)}</span>
        ) : (
          <span><strong>Soltá el archivo acá</strong> o <span className={styles.chooser}>elegilo</span></span>
        )}
        <small>MP4 hasta 100 MB</small>
        <input id={inputId} className="visually-hidden" type="file" accept="video/mp4,.mp4" aria-label="Archivo de video MP4"
          aria-invalid={error ? true : undefined} onChange={(event) => onFile(event.target.files?.[0] ?? null)} />
      </label>
      {error ? <p className="sx-error-text" role="alert">{error}</p> : null}
    </div>
  );
}

/** Collects the upload metadata and file; the upload itself runs in the library grid with progress. */
export function UploadVideoModal({ onClose, onSubmit }: { onClose: () => void; onSubmit: (input: UploadInput) => void }) {
  const [title, setTitle] = useState('');
  const [category, setCategory] = useState<VideoCategory>('exercise');
  const [description, setDescription] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [errors, setErrors] = useState<{ title?: string; file?: string | null }>({});
  const descriptionId = useId();

  const chooseFile = (next: File | null) => {
    setFile(next);
    setErrors((current) => ({ ...current, file: next ? validateFile(next) : null }));
    if (next && !title.trim()) setTitle(next.name.replace(/\.mp4$/i, '').slice(0, 200));
  };

  const submit = () => {
    const titleError = !title.trim() ? 'Escribí un título. Por ejemplo: Sentadilla búlgara.' : title.trim().length > 200 ? 'El título puede tener hasta 200 caracteres.' : undefined;
    const fileError = validateFile(file);
    setErrors({ title: titleError, file: fileError });
    if (titleError || fileError || !file || description.trim().length > 2000) return;
    onSubmit({ title, category, description, file });
  };

  return (
    <Modal open onClose={onClose} title="Subir video" description="Solo lo ven los entrenadores y los alumnos de tu gimnasio con la cuota al día."
      footer={<>
        <Button variant="secondary" onClick={onClose}>Cancelar</Button>
        <Button variant="primary" icon="upload" onClick={submit}>Subir video</Button>
      </>}>
      <form className={styles.stack} noValidate onSubmit={(event) => { event.preventDefault(); submit(); }}>
        <FileDrop file={file} onFile={chooseFile} error={errors.file} />
        <div className={styles.two}>
          <Field label="Título" value={title} maxLength={200} error={errors.title} onChange={(event) => { setTitle(event.target.value); setErrors((c) => ({ ...c, title: undefined })); }} />
          <Select label="Categoría" value={category} onChange={(event) => setCategory(event.target.value as VideoCategory)}
            options={[{ value: 'exercise', label: CATEGORY_LABEL.exercise }, { value: 'informational', label: CATEGORY_LABEL.informational }]} />
        </div>
        <div>
          <label className="sx-label" htmlFor={descriptionId}>Descripción (opcional)</label>
          <textarea id={descriptionId} className={`sx-input ${styles.textarea}`} maxLength={2000} value={description} onChange={(event) => setDescription(event.target.value)} />
        </div>
      </form>
    </Modal>
  );
}

/** Replaces the file of an existing video; title, category and description stay the same. */
export function ReplaceVideoModal({ video, onClose, onReplace }: {
  video: LibraryVideo; onClose: () => void; onReplace: (file: File, onProgress: (fraction: number) => void) => Promise<void>;
}) {
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [progress, setProgress] = useState<number | null>(null);
  const busy = progress !== null;
  const submit = async () => {
    const fileError = validateFile(file);
    setError(fileError);
    if (fileError || !file) return;
    setFormError(null);
    setProgress(0);
    try {
      await onReplace(file, setProgress);
    } catch (caught) {
      if (!isAbort(caught)) setFormError(videoError(caught));
    } finally { setProgress(null); }
  };
  return (
    <Modal open onClose={onClose} busy={busy} title={`Reemplazar el archivo de ${video.title}`}
      description="El título, la categoría y la descripción no cambian. Los alumnos ven el archivo nuevo enseguida."
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="upload" loading={busy} onClick={() => void submit()}>{busy ? 'Subiendo…' : 'Reemplazar archivo'}</Button>
      </>}>
      <div className={styles.stack}>
        <FileDrop file={file} onFile={(next) => { setFile(next); setError(next ? validateFile(next) : null); }} error={error} />
        {busy ? (
          <div>
            <div className="sx-progress" role="progressbar" aria-label="Progreso de la carga" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(progress * 100)}>
              <span style={{ width: `${Math.round(progress * 100)}%` }} />
            </div>
            <p className="sx-meta" style={{ marginTop: 6 }}>Subiendo… {Math.round(progress * 100)}%</p>
          </div>
        ) : null}
        {formError ? <p className={styles.err} role="alert">{formError}</p> : null}
      </div>
    </Modal>
  );
}

/** Irreversible deletion with its effects listed. */
export function DeleteVideoModal({ video, busy, onCancel, onConfirm }: { video: LibraryVideo | null; busy: boolean; onCancel: () => void; onConfirm: () => void }) {
  return (
    <Modal open={video !== null} onClose={onCancel} busy={busy} title={video ? `¿Eliminar ${video.title}?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Cancelar</Button>
        <Button variant="danger" icon="trash" onClick={onConfirm} loading={busy}>{busy ? 'Eliminando…' : 'Eliminar video'}</Button>
      </>}>
      <ul className={styles.effects}>
        <li>Sale de la biblioteca y nadie del gimnasio lo puede volver a ver.</li>
        <li>El archivo se borra del almacenamiento privado en los próximos minutos.</li>
        <li>No se puede deshacer. Si lo necesitás de nuevo, lo tenés que volver a subir.</li>
      </ul>
    </Modal>
  );
}

/** Streams the private MP4 from the same-origin content endpoint; the source is released on close. */
export function VideoPlayerModal({ video, onClose }: { video: Pick<LibraryVideo, 'id' | 'title'> & Partial<Pick<LibraryVideo, 'description' | 'category' | 'length'>>; onClose: () => void }) {
  const ref = useRef<HTMLVideoElement>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    const element = ref.current;
    return () => {
      if (!element) return;
      element.pause();
      element.removeAttribute('src');
      element.load();
    };
  }, []);
  return (
    <Modal open onClose={onClose} title={video.title} className={styles.player}
      description={video.description ?? undefined}>
      {failed ? (
        <p className="sx-callout" role="alert"><Icon name="warning" />No pudimos reproducir el video. Puede que tu acceso haya cambiado o que el formato no sea compatible con este navegador.</p>
      ) : (
        <video ref={ref} className={styles.video} src={contentUrl(video)} controls playsInline preload="metadata"
          aria-label={`Video: ${video.title}`} onError={() => setFailed(true)} />
      )}
      {video.category && video.length !== undefined ? <p className={`sx-meta ${styles.playerHint}`}>{CATEGORY_LABEL[video.category]}, {formatBytes(video.length)}</p> : null}
    </Modal>
  );
}
