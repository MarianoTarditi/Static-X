import { useEffect, useRef } from 'react';
import { Button } from '@/components/ui/button';
import { VIDEO_PATH, type LibraryVideo } from '@/lib/video-library';

export function VideoLibraryPlayer({ video, close, failed }: { video: LibraryVideo; close: () => void; failed: () => void }) {
  const ref = useRef<HTMLVideoElement>(null);
  useEffect(() => {
    const element = ref.current;
    return () => {
      if (!element) return;
      element.pause();
      element.removeAttribute('src');
      element.load();
    };
  }, []);
  return <section className="video-player" aria-label="Reproducción">
    <div className="video-player-heading"><h2>{video.title}</h2><Button variant="outline" onClick={close}>Cerrar reproductor</Button></div>
    <video ref={ref} aria-label={`Reproductor de video: ${video.title}`} src={`/api${VIDEO_PATH}/${video.id}/content`} controls playsInline preload="none" onError={failed} />
    <p className="field-hint">La reproducción requiere acceso vigente al gimnasio. La compatibilidad con los códecs MP4 depende de su navegador.</p>
  </section>;
}
