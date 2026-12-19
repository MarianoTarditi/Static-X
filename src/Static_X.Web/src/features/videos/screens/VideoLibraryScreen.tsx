import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { ActionMenu, Button, Chip, EmptyState, Icon, SearchField, Segmented, Skeleton, useToast } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { access } from '@/app/access';
import { formatBytes } from '@/lib/format';
import { ApiError, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { CATEGORY_LABEL, useVideoMutations, useVideos, videoError, type LibraryVideo, type UploadInput, type VideoCategory } from '../api';
import { DeleteVideoModal, ReplaceVideoModal, UploadVideoModal, VideoPlayerModal } from '../components/VideoModals';
import styles from '../components/Videos.module.css';

type Filter = 'all' | VideoCategory;
const TONES = [styles.t0, styles.t1, styles.t2];
const normalize = (text: string) => text.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLocaleLowerCase('es-AR');

/** Thumbnail block with the play button (no frame extraction: the API exposes no poster or duration). */
export function VideoThumb({ video, index, onPlay, className }: { video: LibraryVideo; index: number; onPlay: () => void; className?: string }) {
  return (
    <button type="button" className={`${styles.thumb} ${TONES[index % 3]}${className ? ` ${className}` : ''}`} onClick={onPlay} aria-label={`Reproducir ${video.title}`}>
      <span className={styles.play}><Icon name="play" /></span>
    </button>
  );
}

interface UploadState { input: UploadInput; progress: number; error: string | null; uncertain: boolean }

/** Private gym video library (/videos): Trainers upload, replace and delete; Students with live coverage watch. */
export function VideoLibraryScreen() {
  usePageTitle('Biblioteca de videos');
  const account = useAccount();
  const canWrite = access.trainer(account);
  const toast = useToast();
  const videos = useVideos();
  const { upload, replace, remove } = useVideoMutations();
  const [filter, setFilter] = useState<Filter>('all');
  const [search, setSearch] = useState('');
  const [choosing, setChoosing] = useState(false);
  const [uploading, setUploading] = useState<UploadState | null>(null);
  const [playing, setPlaying] = useState<LibraryVideo | null>(null);
  const [replacing, setReplacing] = useState<LibraryVideo | null>(null);
  const [deleting, setDeleting] = useState<LibraryVideo | null>(null);

  const items = useMemo(() => videos.data ?? [], [videos.data]);
  const visible = useMemo(() => {
    const query = normalize(search.trim());
    return items.filter((video) => (filter === 'all' || video.category === filter) && (!query || normalize(video.title).includes(query)));
  }, [items, filter, search]);
  const count = (category: VideoCategory) => items.filter((video) => video.category === category).length;
  const used = items.reduce((sum, video) => sum + video.length, 0);

  const startUpload = async (input: UploadInput) => {
    setChoosing(false);
    setUploading({ input, progress: 0, error: null, uncertain: false });
    try {
      const video = await upload.mutateAsync({ input, onProgress: (progress) => setUploading((current) => (current ? { ...current, progress } : current)) });
      setUploading(null);
      toast({ tone: 'success', title: 'Video subido', description: `${video.title} ya está en la biblioteca.` });
    } catch (error) {
      if (isAbort(error)) { setUploading(null); return; }
      setUploading((current) => (current ? { ...current, error: videoError(error), uncertain: !(error instanceof ApiError) || error.status >= 500 } : current));
    }
  };

  const doReplace = async (video: LibraryVideo, file: File, onProgress: (fraction: number) => void) => {
    await replace.mutateAsync({ video, file, onProgress });
    setReplacing(null);
    toast({ tone: 'success', title: 'Archivo reemplazado', description: `${video.title} ya muestra el archivo nuevo.` });
  };

  const confirmDelete = async () => {
    if (!deleting) return;
    const video = deleting;
    try {
      await remove.mutateAsync(video);
      setDeleting(null);
      toast({ tone: 'success', title: 'Video eliminado', description: `${video.title} ya no está en la biblioteca.` });
    } catch (error) {
      if (isAbort(error)) return;
      setDeleting(null);
      toast({ tone: 'danger', title: 'No pudimos eliminar el video', description: videoError(error) });
    }
  };

  const busy = uploading !== null && uploading.error === null;
  const blocked = videos.error instanceof ApiError && (videos.error.status === 402 || videos.error.status === 403);

  let body;
  if (videos.isError && !videos.data) {
    body = (
      <div className="sx-card">
        {blocked && !canWrite ? (
          <EmptyState title="Los videos se habilitan con la cuota al día" role="alert"
            action={<Link className="sx-btn sx-btn--primary" to="/app/pagos"><Icon name="card" />Ver mis pagos</Link>}>
            Cuando registren tu pago en recepción vas a poder ver todos los videos de tu gimnasio.
          </EmptyState>
        ) : (
          <EmptyState title="No pudimos cargar la biblioteca" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => void videos.refetch()}>Probar de nuevo</Button>}>
            {videoError(videos.error)}
          </EmptyState>
        )}
      </div>
    );
  } else if (videos.data && items.length === 0 && !uploading) {
    body = (
      <div className="sx-card">
        {canWrite ? (
          <EmptyState title="Todavía no hay videos" action={<Button variant="primary" icon="upload" onClick={() => setChoosing(true)}>Subir video</Button>}>
            Subí videos cortos de cada ejercicio para que tus alumnos vean cómo hacerlos.
          </EmptyState>
        ) : (
          <EmptyState title="Tu gimnasio todavía no subió videos">Cuando tus entrenadores suban videos, los vas a ver acá.</EmptyState>
        )}
      </div>
    );
  } else {
    body = (
      <section className={styles.grid} aria-label="Videos" aria-busy={!videos.data || undefined}>
        {uploading ? (
          <article className={`${styles.card} ${styles.upload}${uploading.error ? ` ${styles.failed}` : ''}`} aria-live="polite">
            <div className="sx-drop is-over">
              <Icon name={uploading.error ? 'warning' : 'upload'} />
              <strong>{uploading.error ? 'No pudimos subir el video' : 'Subiendo el video'}</strong>
              <span className={styles.fileName}>{uploading.input.file.name}, {formatBytes(uploading.input.file.size)}</span>
              {uploading.error ? (
                <>
                  <span className="sx-meta" role="alert">{uploading.error}</span>
                  {uploading.uncertain ? <span className="sx-meta">Puede que el video se haya subido igual: revisá la biblioteca antes de reintentar para no duplicarlo.</span> : null}
                  <span className={styles.uploadActions}>
                    <Button size="sm" variant="primary" icon="refresh" onClick={() => void startUpload(uploading.input)}>Probar de nuevo</Button>
                    <Button size="sm" variant="ghost" onClick={() => setUploading(null)}>Descartar</Button>
                  </span>
                </>
              ) : (
                <>
                  <div className="sx-progress" role="progressbar" aria-label="Progreso de la carga" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(uploading.progress * 100)}>
                    <span style={{ width: `${Math.max(2, Math.round(uploading.progress * 100))}%` }} />
                  </div>
                  <span className="sx-meta">{uploading.progress >= 1 ? 'Verificando el archivo…' : `Subiendo… ${Math.round(uploading.progress * 100)}%`}</span>
                </>
              )}
            </div>
          </article>
        ) : null}
        {videos.data ? visible.map((video, index) => (
          <article key={video.id} className={styles.card}>
            <VideoThumb video={video} index={index} onPlay={() => setPlaying(video)} />
            <div className={styles.body}>
              <div>
                <h3>{video.title}</h3>
                <p><Chip>{CATEGORY_LABEL[video.category]}</Chip><span className="sx-meta">MP4, {formatBytes(video.length)}</span></p>
              </div>
              {canWrite ? (
                <ActionMenu label={`Opciones de ${video.title}`} actions={[
                  { label: 'Reproducir', icon: 'play', onSelect: () => setPlaying(video) },
                  { label: 'Reemplazar archivo', icon: 'upload', disabled: busy, onSelect: () => setReplacing(video) },
                  { label: 'Eliminar video', icon: 'trash', danger: true, disabled: busy, onSelect: () => setDeleting(video) },
                ]} />
              ) : null}
            </div>
          </article>
        )) : [0, 1, 2, 3, 4, 5].map((index) => (
          <div key={index} className={styles.card} aria-hidden="true">
            <Skeleton width="100%" height={140} />
            <div className={styles.body}><div><Skeleton width={180} height={14} /><Skeleton width={120} height={12} style={{ marginTop: 10 }} /></div></div>
          </div>
        ))}
        {videos.data && visible.length === 0 && items.length > 0 ? (
          <div className="sx-card" style={{ gridColumn: '1 / -1' }}>
            <EmptyState title="No hay videos con ese filtro" art="search" action={<Button onClick={() => { setSearch(''); setFilter('all'); }}>Ver todos los videos</Button>}>
              Probá con otra palabra o cambiá la categoría.
            </EmptyState>
          </div>
        ) : null}
      </section>
    );
  }

  return (
    <>
      <div className="sx-page-head">
        <div>
          <h1>Biblioteca de videos</h1>
          <p>{canWrite ? 'Videos privados del gimnasio. Los ven solo los alumnos con la cuota al día.' : 'Los videos de ejercicios de tu gimnasio.'}</p>
        </div>
        {canWrite ? (
          <div className="sx-actions"><Button variant="primary" icon="upload" disabled={busy} onClick={() => setChoosing(true)}>Subir video</Button></div>
        ) : null}
      </div>

      {videos.data && items.length > 0 ? (
        <div className={styles.bar}>
          <Segmented label="Categoría" value={filter} onChange={setFilter} options={[
            { value: 'all', label: 'Todos', count: items.length },
            { value: 'exercise', label: 'Ejercicio', count: count('exercise') },
            { value: 'informational', label: 'Informativo', count: count('informational') },
          ]} />
          <SearchField className={styles.search} label="Buscar videos por título" placeholder="Buscar por título" value={search} maxLength={200}
            onChange={(event) => setSearch(event.target.value)} />
          {canWrite ? <span className={`sx-meta ${styles.usage}`}>{formatBytes(used)} usados, MP4 hasta 100 MB por archivo</span> : null}
        </div>
      ) : null}

      {body}

      {choosing ? <UploadVideoModal onClose={() => setChoosing(false)} onSubmit={(input) => void startUpload(input)} /> : null}
      {playing ? <VideoPlayerModal video={playing} onClose={() => setPlaying(null)} /> : null}
      {replacing ? <ReplaceVideoModal video={replacing} onClose={() => setReplacing(null)} onReplace={(file, onProgress) => doReplace(replacing, file, onProgress)} /> : null}
      <DeleteVideoModal video={deleting} busy={remove.isPending} onCancel={() => setDeleting(null)} onConfirm={() => void confirmDelete()} />
    </>
  );
}
