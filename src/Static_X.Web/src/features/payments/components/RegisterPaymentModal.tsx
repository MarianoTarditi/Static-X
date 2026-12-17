import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Button, FeeBadge, Icon, Modal, Pagination, Person, SearchField, Skeleton } from '@/components/ui';
import { useAccount } from '@/app/SessionProvider';
import { displayEmail } from '@/features/students/api';
import { businessToday, daysBetween } from '@/lib/dates';
import { formatDate, formatMoney, formatTime } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import {
  latestValid, useCoverageList, usePaymentMutations, useStudentHistory, type Payment, type PaymentPreview,
} from '../api';
import { deriveFeeStatus, feeContext, methodHint, methodIcon, methodLabel, PAYMENT_METHODS, PaymentMethod, paidThroughFrom } from '../fees';
import { BreakdownRows, hasAdjustments } from './AmountBreakdown';
import styles from './Payments.module.css';

export interface PaymentStudent { id: number; name: string }

type Step = 'pick' | 'review' | 'done';
interface PreviewState { key: string; data?: PaymentPreview; error?: string }

/** Inclusive coverage label from an exclusive end: "03/12/2026 al 01/01/2027". */
const period = (start: string, endExclusive: string) => `${formatDate(start)} al ${formatDate(paidThroughFrom(endExclusive))}`;

/** Combined rule summary used when a rejection carries no recognized code. */
const GENERIC_REJECTION = 'No podemos cobrar con esa fecha. Tiene que ser de hoy o anterior, no previa al último pago, con la ficha activa y un precio vigente: la tarifa general o, si el alumno tiene un plan, el precio del plan al inicio del período.';
const STALE_PREVIEW = 'El cálculo cambió mientras lo revisabas: hubo otro pago, una anulación o cambió el día. Revisá los datos nuevos y confirmá otra vez.';

/** Maps a coded payment rejection to a specific safe Spanish message; server text is never shown. */
function rejectionMessage(error: ApiError): string {
  switch (error.code) {
    case 'payment-tariff-missing':
      return 'No hay un precio vigente para ese período. Configurá la tarifa general o, si el alumno tiene un plan, el precio del plan, y probá de nuevo.';
    case 'payment-student-inactive': return 'La ficha del alumno está inactiva. Reactivala para poder registrar el pago.';
    case 'payment-date-out-of-range': return 'La fecha de pago no puede ser futura ni anterior al último pago válido del alumno.';
    case 'payment-preview-stale': return STALE_PREVIEW;
    case 'payment-idempotency-conflict': return 'Esta confirmación ya se había usado con otros datos. Revisá el cálculo nuevo y confirmá otra vez.';
    default: return GENERIC_REJECTION;
  }
}

function newKey() {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
}

function StudentPicker({ onPick }: { onPick: (student: PaymentStudent) => void }) {
  const [draft, setDraft] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  useEffect(() => {
    const timer = window.setTimeout(() => { setPage(1); setSearch(draft.trim()); }, 300);
    return () => window.clearTimeout(timer);
  }, [draft]);
  const list = useCoverageList({ search, page, pageSize: 8 });
  const data = draft.trim() === search && !list.isPlaceholderData ? list.data : undefined;
  const rows = data?.items.filter((row) => row.active) ?? [];
  const today = businessToday();
  return (
    <>
      <SearchField label="Buscar alumno" placeholder="Nombre o apellido" value={draft} maxLength={320}
        onChange={(event) => setDraft(event.target.value)} />
      {list.isError ? <div className={styles.pickerError} role="alert">
        <p className={styles.err}>No pudimos buscar alumnos.</p>
        <Button size="sm" icon="refresh" onClick={() => void list.refetch()}>Probar de nuevo</Button>
      </div>
        : !data ? <div className={styles.skelCalc} aria-hidden="true"><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /></div>
          : rows.length === 0 ? <p className="sx-hint">{data.totalCount > 0
            ? 'No hay fichas activas en esta página. Buscá por nombre o pasá a la siguiente.'
            : search ? `No encontramos fichas con “${search}”.` : 'Todavía no hay fichas para elegir.'}</p>
            : (
              <ul className={`sx-rows ${styles.pickList}`}>
                {rows.map((row) => (
                  <li key={row.studentId}>
                    <Person name={row.fullName} detail={feeContext(row.status, row.paidThrough, today)} />
                    <Button size="sm" onClick={() => onPick({ id: row.studentId, name: row.fullName })}>Elegir</Button>
                  </li>
                ))}
              </ul>
            )}
      {data && data.totalCount > 8 ? <Pagination className={styles.pickPage} page={data.page} pageSize={8}
        totalCount={data.totalCount} noun="alumnos" onPageChange={setPage} /> : null}
    </>
  );
}

/**
 * Two-step payment registration (RegisterPaymentScreen): review with a trusted server preview, then the receipt.
 * Every date/method change requests a new protected preview; confirmation reuses one idempotency key per preview.
 */
export function RegisterPaymentModal({ open, student, onClose, onRegistered }: {
  open: boolean; student: PaymentStudent | null; onClose: () => void;
  /** Receives the confirmed payment as soon as the API registers it. */
  onRegistered?: (payment: Payment) => void;
}) {
  const navigate = useNavigate();
  const account = useAccount();
  const { preview, register } = usePaymentMutations();
  const today = businessToday();
  const [chosen, setChosen] = useState<PaymentStudent | null>(student);
  const [step, setStep] = useState<Step>(student ? 'review' : 'pick');
  const [paidOn, setPaidOn] = useState(today);
  const [method, setMethod] = useState<PaymentMethod>(PaymentMethod.Cash);
  const [previewState, setPreviewState] = useState<PreviewState | null>(null);
  const [confirmError, setConfirmError] = useState<string | null>(null);
  const [receipt, setReceipt] = useState<{ payment: Payment; preview: PaymentPreview } | null>(null);
  const [nonce, setNonce] = useState(0);
  const attempt = useRef<{ token: string; key: string } | null>(null);
  // Protected writes run one at a time per session, so previews are chained instead of overlapping.
  const chain = useRef<Promise<unknown>>(Promise.resolve());

  const studentId = chosen?.id ?? 0;
  const history = useStudentHistory(studentId, open && step === 'review');
  const latest = history.data ? latestValid(history.data.pages[0] ?? []) : undefined;
  const coverageEnd = latest === undefined ? undefined : latest?.coverageEndExclusive ?? null;
  const status = coverageEnd === undefined ? null : deriveFeeStatus(coverageEnd, today);
  const dateValid = /^\d{4}-\d{2}-\d{2}$/.test(paidOn) && paidOn <= today;
  const key = `${studentId}|${paidOn}|${method}|${nonce}`;

  useEffect(() => {
    if (!open || step !== 'review' || !studentId || !dateValid) return;
    let cancelled = false;
    const timer = window.setTimeout(() => {
      const run = chain.current.catch(() => undefined).then(() => (cancelled ? null : preview.mutateAsync({ studentId, paidOn, method })));
      chain.current = run;
      run
        .then((data) => { if (!cancelled && data) setPreviewState({ key, data }); })
        .catch((error: unknown) => {
          if (cancelled || isAbort(error)) return;
          setPreviewState({
            key,
            error: error instanceof ApiError && (error.status === 400 || error.status === 409)
              ? rejectionMessage(error)
              : errorMessage(error),
          });
        });
    }, 250);
    return () => { cancelled = true; window.clearTimeout(timer); };
    // The preview mutation object is stable enough; re-run only when the inputs change.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, step, studentId, paidOn, method, nonce, dateValid]);

  const current = previewState?.key === key ? previewState : null;
  const ready = current?.data;
  const busy = register.isPending;

  const confirm = async () => {
    if (!ready || !chosen) return;
    if (attempt.current?.token !== ready.previewToken) attempt.current = { token: ready.previewToken, key: newKey() };
    setConfirmError(null);
    try {
      const payment = await register.mutateAsync({
        studentId: chosen.id, input: { paidOn, method, previewToken: ready.previewToken, idempotencyKey: attempt.current.key },
      });
      // Confirmation rechecks the breakdown under the gym lock, so the confirmed payment carries this preview's breakdown.
      setReceipt({ payment, preview: ready });
      onRegistered?.(payment);
      setStep('done');
    } catch (error) {
      if (isAbort(error)) return;
      // Any conflict, or a date rejected at confirmation, re-runs the preview so the screen shows the current state.
      if (error instanceof ApiError && (error.status === 409 || error.code === 'payment-date-out-of-range')) {
        attempt.current = null;
        setNonce((value) => value + 1);
        setConfirmError(error.code ? rejectionMessage(error) : STALE_PREVIEW);
      } else {
        setConfirmError(`${errorMessage(error)} Si el pago llegó a registrarse, confirmar de nuevo no lo duplica.`);
      }
    }
  };

  if (!open) return null;

  if (step === 'done' && receipt && chosen) {
    const first = chosen.name.split(' ')[0] ?? chosen.name;
    const { payment, preview: confirmed } = receipt;
    const registered = payment.registeredAt ?? new Date().toISOString();
    return (
      <Modal open onClose={onClose} title="Pago registrado" headless className={styles.modalDone} bodyClassName={styles.doneBody}
        banner={<div className={styles.okBand}><span className={styles.okIco}><Icon name="checkBold" /></span></div>}
        footer={<div className={`sx-actions ${styles.doneFoot}`}>
          <Button variant="ghost" onClick={onClose}>Cerrar</Button>
          <Button variant="primary" icon="receipt" onClick={() => { onClose(); navigate(`/payments/${payment.id}/recibo`); }}>Ver recibo</Button>
        </div>}>
        <span className={`sx-eyebrow ${styles.doneStep}`}>Paso 2 de 2</span>
        <h2 className={`sx-title ${styles.doneTitle}`}>Pago registrado</h2>
        <p className={styles.doneLead}>{first} tiene la cuota cubierta hasta el {formatDate(paidThroughFrom(payment.coverageEndExclusive))}.</p>
        <div className={styles.ticket}>
          <div className={styles.tkHead}>
            <Link to={`/payments/${payment.id}/recibo`} onClick={onClose} className={styles.tkLink}>Recibo N° {payment.id}</Link>
            <span>{formatDate(registered)}, {formatTime(registered)}</span>
          </div>
          <dl className="sx-summary">
            <dt>Alumno</dt><dd>{chosen.name}</dd>
            <dt>Medio</dt><dd>{methodLabel(payment.method)}</dd>
            <dt>Período</dt><dd>{period(payment.extensionStart, payment.coverageEndExclusive)}</dd>
            {hasAdjustments(confirmed) && confirmed.amountCents === payment.amountCents ? <BreakdownRows value={confirmed} baseLabel="Cuota" /> : null}
            <dt>Registró</dt><dd className={styles.wrapText}>{displayEmail(account.email)}</dd>
          </dl>
          <div className={styles.tkTotal}><span>Total</span><strong>{formatMoney(payment.amountCents)}</strong></div>
        </div>
      </Modal>
    );
  }

  if (step === 'pick' || !chosen) {
    return (
      <Modal open onClose={onClose} title="Registrar pago" eyebrow="Elegí al alumno" className={styles.modalWide}
        footer={<Button variant="ghost" onClick={onClose}>Cancelar</Button>}>
        <StudentPicker onPick={(picked) => { setChosen(picked); setStep('review'); setPreviewState(null); }} />
      </Modal>
    );
  }

  const lapsed = ready ? ready.extensionStart === paidOn : false;
  return (
    <Modal open onClose={onClose} busy={busy} title="Registrar pago" eyebrow="Paso 1 de 2: revisá antes de confirmar" className={styles.modalWide}
      footer={<>
        <Button variant="ghost" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="check" onClick={() => void confirm()} loading={busy} disabled={!ready}>
          {ready ? `Confirmar pago de ${formatMoney(ready.amountCents)}` : 'Confirmar pago'}
        </Button>
      </>}>
      <div className={styles.who}>
        <Person name={chosen.name} detail={status === null ? 'Cargando la cuota…'
          : feeContext(status, coverageEnd ? paidThroughFrom(coverageEnd) : null, today)} />
        {status === null ? <Skeleton width={72} height={24} style={{ borderRadius: 999 }} /> : <FeeBadge status={status} />}
      </div>

      <div className={styles.f}>
        <label className="sx-label" htmlFor="payment-date">Fecha de pago</label>
        <input id="payment-date" className={dateValid ? 'sx-input' : 'sx-input is-error'} type="date" max={today} value={paidOn}
          aria-invalid={dateValid ? undefined : true} aria-describedby="payment-date-hint"
          onChange={(event) => { setPaidOn(event.target.value); setConfirmError(null); }} />
        {dateValid ? <p className="sx-hint" id="payment-date-hint">Puede ser anterior a hoy, nunca futura.</p>
          : <p className="sx-error-text" id="payment-date-hint">Elegí una fecha de hoy o anterior. Por ejemplo: {formatDate(today)}</p>}
      </div>

      <fieldset className={`${styles.f} ${styles.methods}`}>
        <legend className="sx-label">Medio de pago</legend>
        {PAYMENT_METHODS.map((option) => (
          <label key={option} className={option === method ? 'sx-option-card is-checked' : 'sx-option-card'}>
            <input type="radio" className="sx-radio" name="payment-method" checked={option === method}
              onChange={() => { setMethod(option); setConfirmError(null); }} />
            <span><Icon name={methodIcon(option)} /><strong>{methodLabel(option)}</strong><small>{methodHint(option)}</small></span>
          </label>
        ))}
      </fieldset>

      <div className={styles.calc} aria-live="polite" aria-busy={!current || undefined}>
        {current?.error ? <p className={styles.err} role="alert">{current.error}</p>
          : ready ? (
            <>
              <dl className="sx-summary">
                <BreakdownRows value={ready} />
                {hasAdjustments(ready) ? <><dt className={styles.calcTotal}>Total</dt><dd className={styles.calcTotal}>{formatMoney(ready.amountCents)}</dd></> : null}
                <dt>Cubre</dt><dd>{period(ready.extensionStart, ready.coverageEndExclusive)}</dd>
              </dl>
              <p className={styles.note}><Icon name="infoCircle" />
                {lapsed
                  ? 'Como la cuota no estaba al día, el nuevo período arranca el día del pago.'
                  : `Se suma al vencimiento actual: el nuevo período arranca el ${formatDate(ready.extensionStart)}.`}
              </p>
            </>
          ) : !dateValid ? <p className={`sx-hint ${styles.noMargin}`}>Elegí una fecha válida para calcular el monto.</p>
            : <div className={styles.skelCalc} aria-hidden="true"><Skeleton width="70%" height={12} /><Skeleton width="90%" height={12} /></div>}
      </div>
      {confirmError ? <p className={`${styles.err} ${styles.confirmError}`} role="alert">{confirmError}</p> : null}
      {ready && daysBetween(paidOn, today) > 0 ? <p className="sx-hint">Vas a registrar un pago con fecha {formatDate(paidOn)}.</p> : null}
    </Modal>
  );
}
