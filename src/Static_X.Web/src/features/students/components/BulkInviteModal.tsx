import { useEffect, useRef, useState } from 'react';
import { Badge, Button, EmptyState, Modal, Person, Skeleton, useToast } from '@/components/ui';
import type { BadgeTone } from '@/components/ui/Badge';
import { formatCount } from '@/lib/format';
import { ApiError, isAbort } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import {
  displayEmail, invitationConfirmError, invitationPreviewError, useBulkInvitations,
  type InvitationPreview, type InvitationResultStatus, type PreviewStatus,
} from '../api';
import styles from './Students.module.css';

const PREVIEW_LABEL: Record<PreviewStatus, { tone: BadgeTone; label: string }> = {
  Ready: { tone: 'success', label: 'Lista para invitar' },
  AlreadyInvited: { tone: 'neutral', label: 'Ya tiene cuenta o invitación' },
  Unavailable: { tone: 'neutral', label: 'Ficha no disponible' },
  InvalidEmail: { tone: 'warning', label: 'Email no válido' },
};
const RESULT_LABEL: Record<InvitationResultStatus, { tone: BadgeTone; label: string }> = {
  Queued: { tone: 'success', label: 'Envío solicitado' },
  Unavailable: { tone: 'neutral', label: 'Ficha no disponible' },
  InvalidEmail: { tone: 'warning', label: 'Email no válido' },
  Conflict: { tone: 'warning', label: 'Cambió el email: revisala de nuevo' },
};

const fichas = (count: number) => `${formatCount(count)} ${count === 1 ? 'ficha' : 'fichas'}`;

/**
 * "Invitar a la app": read-only preview of the selection, then "Confirmar envío" for the ready rows only.
 * One batch ID is kept for the whole dialog so retries and new reviews never queue a ficha twice.
 */
export function BulkInviteModal({ studentIds, onClose }: { studentIds: number[]; onClose: () => void }) {
  const toast = useToast();
  const { preview, confirm } = useBulkInvitations();
  const [batchId] = useState(newRequestKey);
  const [review, setReview] = useState<InvitationPreview | null>(null);
  const [previewFailure, setPreviewFailure] = useState<string>();
  const [results, setResults] = useState<Map<number, InvitationResultStatus> | null>(null);
  const [failure, setFailure] = useState<string>();
  const [stale, setStale] = useState(false);
  const [previewing, setPreviewing] = useState(false);
  const started = useRef(false);

  const runPreview = async () => {
    setPreviewFailure(undefined); setFailure(undefined); setStale(false); setResults(null); setReview(null); setPreviewing(true);
    try {
      setReview(await preview.mutateAsync({ batchId, studentIds }));
    } catch (error) {
      if (!isAbort(error)) setPreviewFailure(invitationPreviewError(error));
    } finally {
      setPreviewing(false);
    }
  };

  useEffect(() => {
    if (started.current) return;
    started.current = true;
    void runPreview();
    // The preview runs once per dialog; later reviews are explicit.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const ready = review?.rows.filter((row) => row.status === 'Ready') ?? [];

  const send = async () => {
    if (!review || ready.length === 0) return;
    setFailure(undefined);
    try {
      const outcome = await confirm.mutateAsync({ batchId, studentIds: ready.map((row) => row.studentId), previewToken: review.previewToken });
      const byId = new Map(outcome.map((result) => [result.studentId, result.status]));
      setResults(byId);
      const queued = outcome.filter((result) => result.status === 'Queued').length;
      toast({ tone: queued > 0 ? 'success' : 'info', title: queued > 0 ? 'Invitaciones solicitadas' : 'No se solicitaron invitaciones',
        description: queued > 0 ? `Pedimos el envío de ${formatCount(queued)} ${queued === 1 ? 'invitación' : 'invitaciones'}. El correo puede tardar unos minutos.`
          : 'Revisá el estado de cada ficha.' });
    } catch (error) {
      if (isAbort(error)) return;
      if (error instanceof ApiError && error.status === 409) {
        setStale(true);
        setFailure('La vista previa ya no coincide con este lote. Volvé a revisar las invitaciones antes de enviarlas.');
      } else {
        setFailure(invitationConfirmError(error));
      }
    }
  };

  const conflicts = results ? [...results.values()].filter((status) => status === 'Conflict').length : 0;
  const queued = results ? [...results.values()].filter((status) => status === 'Queued').length : 0;
  const busy = previewing || confirm.isPending;

  let body;
  if (previewFailure) {
    body = (
      <EmptyState title="No pudimos revisar las invitaciones" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void runPreview()}>Probar de nuevo</Button>}>{previewFailure}</EmptyState>
    );
  } else if (!review) {
    body = <div aria-busy="true" className={styles.inviteList}><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /></div>;
  } else {
    body = (
      <>
        <p className={styles.inviteSummary} aria-live="polite">
          {results
            ? `${queued === 1 ? 'Se solicitó 1 invitación' : `Se solicitaron ${formatCount(queued)} invitaciones`}${conflicts > 0 ? `; ${fichas(conflicts)} ${conflicts === 1 ? 'cambió' : 'cambiaron'} y ${conflicts === 1 ? 'necesita' : 'necesitan'} otra revisión` : ''}.`
            : ready.length > 0
              ? `${fichas(ready.length)} ${ready.length === 1 ? 'lista' : 'listas'} para invitar${review.rows.length > ready.length ? `; ${fichas(review.rows.length - ready.length)} no se van a invitar` : ''}.`
              : 'Ninguna de las fichas seleccionadas está lista para invitar.'}
        </p>
        <ul className={`sx-rows ${styles.inviteList}`} aria-label="Fichas seleccionadas">
          {review.rows.map((row) => {
            const result = results?.get(row.studentId);
            const badge = result ? RESULT_LABEL[result] : PREVIEW_LABEL[row.status];
            return (
              <li key={row.studentId}>
                <span className={styles.inviteWho}><Person name={row.name ?? `Ficha ${row.studentId}`} detail={row.email ? displayEmail(row.email) : 'Sin datos disponibles'} /></span>
                <Badge tone={badge.tone}>{badge.label}</Badge>
              </li>
            );
          })}
        </ul>
        {failure ? <p className={styles.err} role="alert">{failure}</p> : null}
      </>
    );
  }

  const needsReview = stale || conflicts > 0;
  let footer;
  if (results) {
    footer = <>
      {conflicts > 0 ? <Button variant="secondary" icon="refresh" onClick={() => void runPreview()}>Revisar de nuevo</Button> : null}
      <Button variant="primary" onClick={onClose}>Listo</Button>
    </>;
  } else {
    footer = <>
      <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
      {needsReview ? (
        <Button variant="primary" icon="refresh" loading={previewing} onClick={() => void runPreview()}>Revisar de nuevo</Button>
      ) : (
        <Button variant="primary" icon="mail" loading={confirm.isPending} disabled={!review || ready.length === 0 || previewing} onClick={() => void send()}>
          {confirm.isPending ? 'Enviando…' : ready.length > 0 ? `Confirmar envío (${formatCount(ready.length)})` : 'Confirmar envío'}
        </Button>
      )}
    </>;
  }

  return (
    <Modal open onClose={onClose} busy={busy} title="Invitar a la app" className={styles.inviteModal}
      description="Revisá los nombres y los correos. Solo se invita a las fichas listas; las demás quedan como están."
      footer={footer}>
      {body}
    </Modal>
  );
}
