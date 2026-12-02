import type { FormEvent } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import type { LibraryVideo, VideoWrite } from '@/lib/video-library';

export type VideoIntent = { kind: 'replace' | 'delete'; video: LibraryVideo };

function videoForm(form: HTMLFormElement, metadata: boolean) {
  const body = new FormData();
  if (metadata) {
    for (const name of ['title', 'category', 'description']) {
      body.append(name, (form.elements.namedItem(name) as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value);
    }
  }
  const file = (form.elements.namedItem('file') as HTMLInputElement).files?.[0];
  if (file) body.append('file', file);
  return body;
}

export function VideoLibraryManagement({ busy, intent, cancel, submit }: { busy: boolean; intent: VideoIntent | null; cancel: () => void; submit: (write: VideoWrite) => void }) {
  function upload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    submit({ kind: 'upload', body: videoForm(event.currentTarget, true) });
  }
  return <div className="video-management">
    <section>
      <h2>Cargar en su gimnasio</h2>
      <form onSubmit={upload} aria-label="Cargar video">
        <fieldset disabled={busy}>
          <legend className="sr-only">Nuevo video</legend>
          <div className="video-form-grid">
            <div><label htmlFor="video-title">Título</label><Input id="video-title" name="title" required maxLength={200} /></div>
            <div><label htmlFor="video-category">Categoría de carga</label><select id="video-category" name="category" defaultValue="exercise"><option value="exercise">Ejercicio</option><option value="informational">Informativo</option></select></div>
          </div>
          <label htmlFor="video-description">Descripción (opcional)</label><textarea id="video-description" name="description" maxLength={2000} rows={3} />
          <label htmlFor="video-file">Cargar MP4</label><Input id="video-file" name="file" type="file" accept="video/mp4,.mp4" required aria-describedby="video-file-hint" />
          <p className="field-hint" id="video-file-hint">Un archivo MP4 no vacío de hasta 100 MB (100.000.000 bytes). El servidor valida su contenido.</p>
          <Button type="submit" disabled={busy}>Cargar video</Button>
        </fieldset>
      </form>
    </section>
    {intent ? <section className="confirmation" aria-label={`${intent.kind === 'delete' ? 'Eliminar' : 'Reemplazar'} ${intent.video.title}`}>
      <h2>{intent.kind === 'delete' ? '¿Eliminar el video?' : 'Reemplazar el archivo del video'}</h2>
      <p>{intent.video.title}</p>
      {intent.kind === 'delete' ? <><p>El video se eliminará del catálogo y se programará la limpieza del archivo privado. Esta acción no se puede deshacer.</p><Button disabled={busy} onClick={() => submit({ kind: 'delete', video: intent.video })}>Confirmar eliminación</Button></> :
        <form aria-label="Reemplazar video" onSubmit={(event) => { event.preventDefault(); submit({ kind: 'replace', video: intent.video, body: videoForm(event.currentTarget, false) }); }}>
          <fieldset disabled={busy}><legend className="sr-only">Archivo de reemplazo</legend>
            <p>El título, la categoría y la descripción no se modificarán.</p>
            <label htmlFor="replacement-file">MP4 de reemplazo</label><Input id="replacement-file" name="file" type="file" accept="video/mp4,.mp4" required />
            <Button type="submit" disabled={busy}>Reemplazar video</Button>
          </fieldset>
        </form>}
      <Button variant="outline" disabled={busy} onClick={cancel}>Cancelar</Button>
    </section> : null}
  </div>;
}
