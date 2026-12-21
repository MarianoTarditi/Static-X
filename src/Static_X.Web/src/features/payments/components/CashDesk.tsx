import { useId, useRef, useState } from 'react';
import { useAccount } from '@/app/SessionProvider';
import { Badge, Button, EmptyState, ConfirmDialog, Icon, Modal, Pagination, Skeleton, useToast } from '@/components/ui';
import { longDate } from '@/lib/dates';
import { centsToPesosInput, formatCount, formatDate, formatMoney, formatTime, pesosToCents } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import { useCashClosings, useCashPreview, useCloseCash, type CashClosing, type CashPreview, type CollectionMethod } from '../api';
import { methodLabel, PAYMENT_METHODS } from '../fees';
import { usePageReserve } from '@/components/ui/usePageReserve';
import styles from './CashDesk.module.css';

const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;
const validCount = (methods: CollectionMethod[]) => methods.reduce((sum, item) => sum + item.validCount, 0);
const MAX_EXPLANATION = 500;
const HISTORY_PAGE_SIZE = 10;
/** Height (px) of one detailed closing row in the history list. */
const CLOSING_ROW_HEIGHT = 64;

/** "faltan $ 2.000" / "sobran $ 2.000" for a signed difference (counted − expected). */
const differenceText = (cents: number, past = false) =>
  `${cents < 0 ? (past ? 'faltaron' : 'faltan') : (past ? 'sobraron' : 'sobran')} ${formatMoney(Math.abs(cents))}`;
const capitalize = (text: string) => text.charAt(0).toLocaleUpperCase('es-AR') + text.slice(1);

/** "Miércoles 02/12": weekday plus the short date. */
const dayLabel = (date: string) => `${longDate(date).split(' ')[0] ?? ''} ${formatDate(date, { short: true })}`;

function MatchBadge({ differenceCents }: { differenceCents: number }) {
  return differenceCents === 0
    ? <Badge tone="success">Coincide</Badge>
    : <Badge tone="warning">{capitalize(differenceText(differenceCents, true))}</Badge>;
}

/** One closing line: day, who/when/how many and the total with the match badge. */
function ClosingRow({ closing, ownId, detailed }: { closing: CashClosing; ownId: string; detailed?: boolean }) {
  const who = closing.closedBy === ownId ? 'Cerraste vos' : 'Cerrada';
  return (
    <li>
      <span className={styles.d}>
        <strong>{dayLabel(closing.businessDate)}</strong>
        <small>{who}{closing.closedBy === ownId ? ', ' : ' a las '}{formatTime(closing.closedAt)}, {plural(validCount(closing.methods), 'pago', 'pagos')}</small>
        {detailed ? <small>Efectivo esperado {formatMoney(closing.expectedCashCents)}, contado {formatMoney(closing.countedCashCents)}</small> : null}
        {detailed && closing.explanation ? <small className={styles.why}>“{closing.explanation}”</small> : null}
      </span>
      <span className={styles.r}>
        <span className="sx-amount">{formatMoney(closing.totalCollectedCents)}</span>
        <MatchBadge differenceCents={closing.differenceCents} />
      </span>
    </li>
  );
}

/** Paginated closing history (GET /api/payments/cash/closings). */
function ClosingHistoryModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const account = useAccount();
  const [page, setPage] = useState(1);
  const list = useCashClosings(page, HISTORY_PAGE_SIZE, open);
  // Several pages keep the list at a full page's height so the pagination bar never moves on the last page.
  const { attach: attachReserve, style: reserveStyle } = usePageReserve({ enabled: !!list.data && list.data.totalCount > HISTORY_PAGE_SIZE, pageSize: HISTORY_PAGE_SIZE, rowCount: list.data?.items.length, rowHeight: CLOSING_ROW_HEIGHT });
  const data = list.data;
  return (
    <Modal open={open} onClose={onClose} title="Cierres de caja" className={styles.historyModal}
      footer={<Button variant="primary" onClick={onClose}>Listo</Button>}>
      {list.isError && !data ? (
        <EmptyState title="No pudimos cargar los cierres" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>}>{errorMessage(list.error)}</EmptyState>
      ) : !data ? <div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={44} /><Skeleton width="100%" height={44} /></div>
        : data.totalCount === 0 ? <p className="sx-hint">Todavía no se cerró ninguna caja.</p> : (
          <>
            <div ref={attachReserve} style={reserveStyle}>
              <ul className={`sx-rows ${styles.hist}`} aria-busy={list.isFetching || undefined}>
                {data.items.map((closing) => <ClosingRow key={closing.businessDate} closing={closing} ownId={account.id} detailed />)}
              </ul>
            </div>
            {data.totalCount > HISTORY_PAGE_SIZE ? (
              <Pagination page={data.page} pageSize={HISTORY_PAGE_SIZE} totalCount={data.totalCount}
                noun={data.totalCount === 1 ? 'cierre' : 'cierres'} onPageChange={setPage} />
            ) : null}
          </>
        )}
    </Modal>
  );
}

/** Confirmation for an irreversible close with a discrepancy: explanation required, closing is not blocked. */
function DiscrepancyModal({ open, preview, countedCents, busy, error, onBack, onConfirm }: {
  open: boolean; preview: CashPreview; countedCents: number; busy: boolean; error: string | null;
  onBack: () => void; onConfirm: (explanation: string) => void;
}) {
  const fieldId = useId();
  const [text, setText] = useState('');
  const [missing, setMissing] = useState(false);
  const [wasOpen, setWasOpen] = useState(open);
  // Each reopening starts with an empty explanation instead of the previous attempt's text.
  if (open !== wasOpen) {
    setWasOpen(open);
    if (open) { setText(''); setMissing(false); }
  }
  const difference = countedCents - preview.expectedCashCents;
  const submit = () => {
    if (!text.trim()) { setMissing(true); return; }
    onConfirm(text.trim());
  };
  const message = missing ? 'Contá qué pasó para cerrar con diferencia. Por ejemplo: Se dio mal un vuelto a la tarde' : error;
  return (
    <ConfirmDialog open={open} onCancel={onBack} busy={busy} tone="danger" title="La caja no coincide" cancelLabel="Volver a contar"
      confirmLabel="Cerrar con diferencia" busyLabel="Cerrando…" onConfirm={submit}>
      <dl className={`sx-summary ${styles.sm}`}>
        <dt>Efectivo según los pagos</dt><dd>{formatMoney(preview.expectedCashCents)}</dd>
        <dt>Efectivo contado</dt><dd>{formatMoney(countedCents)}</dd>
        <dt className={styles.dif}>Diferencia</dt><dd className={styles.dif}>{differenceText(difference)}</dd>
      </dl>
      <label className="sx-label" htmlFor={fieldId}>Qué pasó</label>
      <textarea id={fieldId} className={`sx-input ${styles.ta}${message ? ' is-error' : ''}`} maxLength={MAX_EXPLANATION} value={text}
        aria-invalid={message ? true : undefined} aria-describedby={`${fieldId}-hint`}
        onChange={(event) => { setText(event.target.value); setMissing(false); }} />
      {message ? <p className="sx-error-text" id={`${fieldId}-hint`} role="alert">{message}</p>
        : <p className="sx-hint" id={`${fieldId}-hint`}>Queda en el historial de cierres, a la vista de la administración. Hasta 500 caracteres.</p>}
    </ConfirmDialog>
  );
}

/**
 * PaymentsScreen "Caja de hoy" and "Cierres anteriores" for the selected GymAdmin: today's live totals by method
 * (registration time, Buenos Aires day), counted cash, the signed difference and the immutable closing.
 */
export function CashDesk() {
  const account = useAccount();
  const toast = useToast();
  const inputId = useId();
  const preview = useCashPreview();
  const recent = useCashClosings(1, 3);
  const close = useCloseCash();
  const [counted, setCounted] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const [historyOpen, setHistoryOpen] = useState(false);
  // One request key per exact request: an unknown outcome is retried with the same key, any change gets a new one.
  const attempt = useRef<{ signature: string; key: string } | null>(null);

  const data = preview.data;
  const countedCents = counted.trim() ? pesosToCents(counted) : null;
  const invalid = counted.trim() !== '' && countedCents === null;
  const difference = data && countedCents !== null ? countedCents - data.expectedCashCents : null;
  const closedToday = data ? recent.data?.items.find((item) => item.businessDate === data.businessDate) ?? null : null;
  const busy = close.isPending;

  const submit = async (explanation: string | null) => {
    if (!data || countedCents === null) return;
    const input = { businessDate: data.businessDate, expectedCashCents: data.expectedCashCents, countedCashCents: countedCents, explanation };
    const signature = JSON.stringify(input);
    if (attempt.current?.signature !== signature) attempt.current = { signature, key: newRequestKey() };
    setError(null);
    try {
      const saved = await close.mutateAsync({ requestKey: attempt.current.key, ...input });
      attempt.current = null;
      setConfirming(false);
      setCounted('');
      toast({
        tone: saved.differenceCents === 0 ? 'success' : 'warning', title: 'Caja cerrada',
        description: `${dayLabel(saved.businessDate)}: ${formatMoney(saved.totalCollectedCents)} cobrados. ${saved.differenceCents === 0
          ? 'El efectivo coincide con los pagos.' : `En efectivo ${differenceText(saved.differenceCents, true)}.`}`,
      });
    } catch (caught) {
      if (isAbort(caught)) return;
      if (caught instanceof ApiError && caught.status === 409) {
        attempt.current = null;
        setConfirming(false);
        void preview.refetch();
        setError('La caja cambió mientras la contabas: hubo un pago o una anulación, cambió el día o ya estaba cerrada. Revisá los totales y confirmá otra vez.');
      } else if (caught instanceof ApiError && caught.status === 400) {
        setError('Revisá el efectivo contado y, si no coincide, contá qué pasó.');
      } else {
        setError(`${errorMessage(caught)} Si el cierre llegó a guardarse, confirmar de nuevo no lo duplica.`);
      }
    }
  };

  const onClose = () => {
    if (countedCents === null || !data) { setError('Ingresá el efectivo que contaste en la caja. Por ejemplo: 126.000'); return; }
    if (countedCents === data.expectedCashCents) void submit(null);
    else { setError(null); setConfirming(true); }
  };

  let body;
  if (preview.isError && !data) {
    body = (
      <EmptyState title="No pudimos cargar la caja" art="error" role="alert"
        action={<Button icon="refresh" onClick={() => void preview.refetch()}>Probar de nuevo</Button>}>{errorMessage(preview.error)}</EmptyState>
    );
  } else if (!data) {
    body = <div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={12} /><Skeleton width="100%" height={12} /><Skeleton width="100%" height={12} /></div>;
  } else {
    body = (
      <>
        <dl className="sx-summary">
          {[...PAYMENT_METHODS, ...data.methods.filter((entry) => !PAYMENT_METHODS.includes(entry.method) && entry.validCount > 0).map((entry) => entry.method)].map((method) => {
            const item = data.methods.find((entry) => entry.method === method);
            return (
              <span key={method} style={{ display: 'contents' }}>
                <dt>{methodLabel(method)}<small>{plural(item?.validCount ?? 0, 'pago', 'pagos')}</small></dt>
                <dd>{formatMoney(item?.validCents ?? 0)}</dd>
              </span>
            );
          })}
          <dt className={styles.tot}>Total</dt><dd className={styles.tot}>{formatMoney(data.totalCollectedCents)}</dd>
        </dl>
        {closedToday ? (
          <div className={styles.count}>
            <p className={closedToday.differenceCents === 0 ? styles.match : `${styles.match} ${styles.off}`}>
              <Icon name={closedToday.differenceCents === 0 ? 'success' : 'warning'} />
              {closedToday.closedBy === account.id ? 'La cerraste' : 'Se cerró'} a las {formatTime(closedToday.closedAt)}, con {formatMoney(closedToday.countedCashCents)} contados
              {closedToday.differenceCents === 0 ? '.' : ` (${differenceText(closedToday.differenceCents, true)}).`}
            </p>
            <p className={styles.hint}>Los pagos o anulaciones posteriores cambian estos totales, pero no el cierre guardado.</p>
          </div>
        ) : (
          <div className={styles.count}>
            <label className="sx-label" htmlFor={inputId}>Efectivo contado en la caja</label>
            <input id={inputId} className={`sx-input${invalid ? ' is-error' : ''}`} inputMode="decimal" autoComplete="off"
              placeholder={`$ ${centsToPesosInput(data.expectedCashCents)}`} value={counted} disabled={busy}
              aria-invalid={invalid || undefined} aria-describedby={`${inputId}-state`}
              onChange={(event) => { setCounted(event.target.value); setError(null); }} />
            <p id={`${inputId}-state`} className={invalid ? `${styles.match} ${styles.bad}` : difference === null ? styles.pending
              : difference === 0 ? styles.match : `${styles.match} ${styles.off}`} aria-live="polite">
              {invalid ? <><Icon name="danger" />Escribí el monto en pesos. Por ejemplo: 126.000</>
                : difference === null ? `Esperado en efectivo: ${formatMoney(data.expectedCashCents)}`
                  : difference === 0 ? <><Icon name="success" />Coincide con los pagos en efectivo</>
                    : <><Icon name="warning" />{capitalize(differenceText(difference))} contra los pagos en efectivo</>}
            </p>
            {error && !confirming ? <p className="sx-error-text" role="alert">{error}</p> : null}
            <Button variant="primary" icon="lock" className={styles.full} onClick={onClose} loading={busy && !confirming} disabled={invalid}>
              Cerrar caja
            </Button>
          </div>
        )}
      </>
    );
  }

  return (
    <>
      <div className={`sx-card ${styles.cash}`}>
        <div className="sx-card-head">
          <div><h3>Caja de hoy</h3><p>{data ? `${longDate(data.businessDate)}, por hora de registro` : 'Pagos registrados hoy'}</p></div>
          {data ? closedToday ? <Badge>Cerrada</Badge> : <Badge tone="success">Abierta</Badge> : null}
        </div>
        <div className="sx-card-body">{body}</div>
      </div>

      <div className="sx-card">
        <div className="sx-card-head">
          <div><h3>Cierres anteriores</h3></div>
          {recent.data && recent.data.totalCount > 0 ? (
            <button type="button" className={`sx-link ${styles.linkButton}`} onClick={() => setHistoryOpen(true)}>Ver todos<Icon name="chevronRight" /></button>
          ) : null}
        </div>
        {recent.isError && !recent.data ? (
          <div className="sx-card-body"><p className="sx-error-text" role="alert">No pudimos cargar los cierres. {errorMessage(recent.error)}</p></div>
        ) : !recent.data ? (
          <div className="sx-card-body"><div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={36} /><Skeleton width="100%" height={36} /></div></div>
        ) : recent.data.totalCount === 0 ? (
          <div className="sx-card-body"><p className={styles.hint}>Todavía no se cerró ninguna caja. El primer cierre aparece acá.</p></div>
        ) : (
          <ul className={`sx-rows ${styles.hist}`}>
            {recent.data.items.map((closing) => <ClosingRow key={closing.businessDate} closing={closing} ownId={account.id} />)}
          </ul>
        )}
      </div>

      {confirming && data && countedCents !== null ? (
        <DiscrepancyModal open preview={data} countedCents={countedCents} busy={busy} error={error}
          onBack={() => { setConfirming(false); setError(null); }} onConfirm={(explanation) => void submit(explanation)} />
      ) : null}
      {historyOpen ? <ClosingHistoryModal open onClose={() => setHistoryOpen(false)} /> : null}
    </>
  );
}
