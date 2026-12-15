import { useEffect, useRef } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Badge, Button, EmptyState, Skeleton } from '@/components/ui';
import { formatDate, formatMoney, formatTime } from '@/lib/format';
import { ApiError, errorMessage } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { useReceipt, type ReceiptScope } from '../api';
import { hasAdjustments } from '../components/AmountBreakdown';
import { methodLabel, paidThroughFrom } from '../fees';
import styles from './Receipt.module.css';

const RECEIPT_ID = /^\d{1,18}$/;

/**
 * Printable payment receipt (FeedbackStatesScreen "Recibo"): white paper in both themes, printed with window.print().
 * Staff read same-gym receipts; a Student reads only their own. `?imprimir=1` opens the print dialog once loaded.
 */
export function ReceiptScreen({ scope }: { scope: ReceiptScope }) {
  const { paymentId = '' } = useParams();
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const id = RECEIPT_ID.test(paymentId) ? Number(paymentId) : 0;
  const receipt = useReceipt(scope, id);
  const data = receipt.data;
  usePageTitle(data ? `Recibo N° ${data.id}` : 'Recibo');
  const printed = useRef(false);
  const autoPrint = params.get('imprimir') === '1';

  useEffect(() => {
    if (!autoPrint || !data || printed.current) return;
    printed.current = true;
    window.print();
  }, [autoPrint, data]);

  const back = () => {
    if (window.history.state && typeof window.history.state.idx === 'number' && window.history.state.idx > 0) navigate(-1);
    else navigate(scope === 'staff' ? '/payments' : '/app/pagos');
  };

  let content;
  if (!id || (receipt.isError && receipt.error instanceof ApiError && receipt.error.status === 404)) {
    content = (
      <div className={styles.state}>
        <EmptyState title="No encontramos el recibo" art="search" role="alert">
          Revisá el número. Si el pago es de otro gimnasio o de otra persona, no se puede ver desde esta cuenta.
        </EmptyState>
      </div>
    );
  } else if (receipt.isError) {
    content = (
      <div className={styles.state}>
        <EmptyState title="No pudimos cargar el recibo" art="error" role="alert"
          action={<Button icon="refresh" onClick={() => void receipt.refetch()}>Probar de nuevo</Button>}>
          {errorMessage(receipt.error)}
        </EmptyState>
      </div>
    );
  } else if (!data) {
    content = (
      <div className={styles.paper} aria-busy="true" aria-label="Cargando el recibo">
        <Skeleton width="60%" height={20} /><Skeleton width="100%" height={12} /><Skeleton width="100%" height={12} /><Skeleton width="80%" height={12} />
      </div>
    );
  } else {
    const adjusted = hasAdjustments(data);
    content = (
      <article className={styles.paper} aria-label={`Recibo N° ${data.id}`}>
        <header>
          <span className={styles.gm} aria-hidden="true">{data.gymName.trim().charAt(0).toLocaleUpperCase('es-AR') || 'S'}</span>
          <div><strong>{data.gymName}</strong><small>Comprobante de pago</small></div>
          <div className={styles.rn}><span>Recibo</span><b>N° {data.id}</b></div>
        </header>
        {data.isVoid ? (
          <p className={styles.void} role="note"><Badge tone="danger">Anulado</Badge>Este pago fue anulado. El recibo se conserva sin valor.</p>
        ) : null}
        <dl>
          <div><dt>Fecha de pago</dt><dd>{formatDate(data.paidOn)}</dd></div>
          <div><dt>Registrado</dt><dd>{formatDate(data.registeredAt)}, {formatTime(data.registeredAt)}</dd></div>
          <div><dt>Alumno</dt><dd>{data.studentName}</dd></div>
          <div><dt>Concepto</dt><dd>Cuota, cobertura del {formatDate(data.extensionStart)} al {formatDate(paidThroughFrom(data.coverageEndExclusive))}</dd></div>
          <div><dt>Medio de pago</dt><dd>{methodLabel(data.method)}</dd></div>
          {adjusted ? <div><dt>Cuota</dt><dd>{formatMoney(data.baseAmountCents)}</dd></div> : null}
          {data.enrollmentFeeCents > 0 ? <div><dt>Inscripción</dt><dd>{formatMoney(data.enrollmentFeeCents)}</dd></div> : null}
          {data.cashDiscountCents > 0 ? <div><dt>Descuento por efectivo</dt><dd>{formatMoney(-data.cashDiscountCents)}</dd></div> : null}
        </dl>
        <div className={styles.tot}><span>Total</span><b className={data.isVoid ? styles.struck : undefined}>{formatMoney(data.amountCents)}</b></div>
        <footer>Comprobante de pago interno, no válido como factura.<span>Hecho con Static-X</span></footer>
      </article>
    );
  }

  return (
    <main className={styles.page}>
      <div className={styles.bar}>
        <Button variant="ghost" size="sm" icon="chevronLeft" onClick={back}>Volver</Button>
        <Button variant="primary" size="sm" icon="receipt" onClick={() => window.print()} disabled={!data}>Imprimir</Button>
      </div>
      {content}
    </main>
  );
}
