import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { accountKey, type Account } from '@/auth/session';
import { Button } from '@/components/ui/button';
import { ErrorNotice, Loading } from '@/components/feedback';
import { VideoLibraryPlayer } from '@/components/video-library-player';
import { VideoLibraryManagement, type VideoIntent } from '@/components/video-library-management';
import { canViewVideos, parseVideo, parseVideos, validateVideoWrite, videoError, VIDEO_PAGE_SIZE, VIDEO_PATH, type LibraryVideo, type VideoWrite } from '@/lib/video-library';

export default function VideoLibraryPage() {
  const { session, state } = useSession();
  if (state.status !== 'authenticated' || state.busy || !canViewVideos(state.account)) return null;
  // Identity and revision boundaries reset forms, pending intents and the native player together.
  return <VideoLibrary key={JSON.stringify([...accountKey(state.account), session.getEpoch()])} account={state.account} />;
}

function VideoLibrary({ account }: { account: Account }) {
  const { session } = useSession();
  const [page, setPage] = useState(1);
  const [category, setCategory] = useState('');
  const [selected, setSelected] = useState<LibraryVideo | null>(null);
  const [intent, setIntent] = useState<VideoIntent | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const inFlight = useRef(false);
  const alive = useRef(true);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  const epoch = session.getEpoch();
  const query = useQuery({
    queryKey: ['videos', ...accountKey(account), epoch, page, category],
    staleTime: 0,
    queryFn: async ({ signal }) => {
      const params = new URLSearchParams({ page: String(page), pageSize: String(VIDEO_PAGE_SIZE) });
      if (category) params.set('category', category);
      return parseVideos(await session.privateGet(`${VIDEO_PATH}?${params}`, signal));
    },
  });
  const ready = query.isSuccess && !query.isFetching;
  const currentPlayer = ready ? query.data.find((item) => item.id === selected?.id && item.revision === selected.revision) : undefined;

  async function write(input: VideoWrite) {
    if (inFlight.current) return;
    setMessage(''); setError('');
    try { validateVideoWrite(input); }
    catch (failure) { setError((failure as Error).message); return; }
    inFlight.current = true; setBusy(true); setSelected(null);
    const current = session.getEpoch();
    try {
      const path = input.kind === 'upload' ? VIDEO_PATH : `${VIDEO_PATH}/${input.video.id}${input.kind === 'replace' ? '/content' : ''}?expectedRevision=${input.video.revision}`;
      const result = await session.privateMutation(path, input.kind === 'delete' ? { method: 'DELETE' } : { method: input.kind === 'upload' ? 'POST' : 'PUT', body: input.body });
      if (!alive.current || current !== session.getEpoch()) return;
      if (input.kind !== 'delete') parseVideo(result);
      setMessage(input.kind === 'upload' ? 'Video cargado.' : input.kind === 'replace' ? 'Video reemplazado.' : 'Video eliminado.');
    } catch (failure) {
      if (!alive.current || current !== session.getEpoch()) return;
      setError(videoError(failure, 'No se confirmó la operación. Revise el catálogo actualizado antes de intentar nuevamente; no suponga que la operación falló.'));
    } finally {
      if (alive.current && current === session.getEpoch()) {
        setIntent(null);
        // Refresh all cached category/page variants; never publish request values optimistically.
        await session.queryClient.invalidateQueries({ queryKey: ['videos', ...accountKey(account), epoch] });
        if (alive.current && current === session.getEpoch()) { inFlight.current = false; setBusy(false); }
      }
    }
  }

  function changePage(next: number) { setSelected(null); setIntent(null); setPage(next); }
  return <section className="page-content" aria-labelledby="videos-title">
    <div className="page-heading"><div><p className="eyebrow">ENTRENAMIENTO / BIBLIOTECA DE VIDEOS</p><h1 id="videos-title">Biblioteca de videos<span className="heading-dot">.</span></h1>
      <p className="page-description">El movimiento, explicado. Videos privados de ejercicios e información de su gimnasio.</p></div><span className="readonly-label">{account.role === 2 ? 'ESPACIO DEL ENTRENADOR' : 'MIRE Y APRENDA'}</span></div>
    <p className="directory-footnote">El sistema verifica el acceso y la cobertura de pagos del alumno en cada solicitud, incluida la reproducción. El rol seleccionado por sí solo no autoriza el acceso.</p>
    {message ? <p role="status" className="operation-success">{message}</p> : null}
    {error ? <ErrorNotice message={error} /> : null}
    <div className="directory-panel">
      <div className="directory-toolbar">
        <div className="state-filter"><label htmlFor="video-filter">Filtrar por categoría</label><select id="video-filter" value={category} disabled={busy} onChange={(event) => { setCategory(event.target.value); changePage(1); }}><option value="">Todas las categorías</option><option value="exercise">Ejercicio</option><option value="informational">Informativo</option></select></div>
        <Button variant="outline" disabled={busy || query.isFetching} onClick={() => { setSelected(null); setIntent(null); void query.refetch(); }}>Actualizar catálogo</Button>
      </div>
      {query.isFetching || query.isPending ? <Loading>Cargando videos…</Loading> : query.isError ? <ErrorNotice message={videoError(query.error, 'No se pudieron cargar los videos. Revise su conexión e intente nuevamente.')} retry={() => { void query.refetch(); }} /> :
        query.data.length === 0 ? <div className="empty-state"><span aria-hidden="true">▷</span><h2>No se encontraron videos</h2><p>Pruebe con otra categoría o vuelva a la página anterior.</p></div> :
          <div className="video-grid">{query.data.map((video) => <article className="video-card" key={video.id}>
            <p className="eyebrow">{video.category === 'exercise' ? 'EJERCICIO' : 'INFORMATIVO'}</p><h2>{video.title}</h2>
            {video.description ? <p className="muted video-description">{video.description}</p> : null}
            <p className="field-hint">{new Intl.NumberFormat('es-AR').format(video.length)} bytes · MP4</p>
            <div className="video-actions"><Button disabled={busy} aria-label={`Reproducir ${video.title}`} onClick={() => setSelected(video)}>Reproducir video</Button>
              {account.role === 2 ? <><Button variant="outline" disabled={busy} aria-label={`Reemplazar ${video.title}`} onClick={() => { setSelected(null); setIntent({ kind: 'replace', video }); }}>Reemplazar</Button><Button variant="ghost" disabled={busy} aria-label={`Eliminar ${video.title}`} onClick={() => { setSelected(null); setIntent({ kind: 'delete', video }); }}>Eliminar</Button></> : null}</div>
          </article>)}</div>}
      <div className="pagination"><p aria-live="polite">Página {new Intl.NumberFormat('es-AR').format(page)}</p><div><Button variant="outline" aria-label="Página anterior de videos" disabled={busy || query.isFetching || page === 1} onClick={() => changePage(page - 1)}>Anterior</Button><Button variant="outline" aria-label="Página siguiente de videos" disabled={busy || !ready || query.data.length < VIDEO_PAGE_SIZE || page >= 100000} onClick={() => changePage(page + 1)}>Siguiente</Button></div></div>
    </div>
    {currentPlayer ? <VideoLibraryPlayer key={`${currentPlayer.id}:${currentPlayer.revision}`} video={currentPlayer} close={() => setSelected(null)} failed={() => { setSelected(null); setError('La reproducción no está disponible. Actualice su sesión si cambió el acceso o solicite a su entrenador que revise los códecs MP4.'); void query.refetch(); }} /> : null}
    {ready && account.role === 2 ? <VideoLibraryManagement busy={busy} intent={intent} cancel={() => setIntent(null)} submit={(input) => { void write(input); }} /> : null}
  </section>;
}
