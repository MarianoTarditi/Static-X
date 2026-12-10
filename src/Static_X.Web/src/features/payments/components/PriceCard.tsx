import { useState } from 'react';
import { Badge, Button, Field, Modal, Skeleton, useToast } from '@/components/ui';
import { addDays, businessToday } from '@/lib/dates';
import { centsToPesosInput, formatDate, formatMoney, pesosToCents } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { tariffOn, usePaymentMutations, usePrices, type PassPrice } from '../api';
import styles from './Payments.module.css';

const MAX_CENTS = 10_000_000_000;

/** Sets the first tariff (today or a past date) or schedules tomorrow's immutable tariff. */
function PriceModal({ prices, onClose }: { prices: PassPrice[]; onClose: () => void }) {
  const toast = useToast();
  const { setPrice } = usePaymentMutations();
  const today = businessToday();
  const tomorrow = addDays(today, 1);
  const initial = prices.length === 0;
  const current = tariffOn(prices, today).current;
  const [amount, setAmount] = useState(current ? centsToPesosInput(current.amountCents) : '');
  const [from, setFrom] = useState(today);
  const [errors, setErrors] = useState<{ amount?: string; from?: string; form?: string }>({});
  const busy = setPrice.isPending;

  const submit = async () => {
    const cents = pesosToCents(amount);
    const next: typeof errors = {};
    if (cents === null || cents < 1 || cents > MAX_CENTS) next.amount = 'Ingresá el monto en pesos. Por ejemplo: 42.000';
    if (initial && (!/^\d{4}-\d{2}-\d{2}$/.test(from) || from > today)) next.from = `Elegí hoy o una fecha anterior. Por ejemplo: ${formatDate(today)}`;
    setErrors(next);
    if (Object.keys(next).length > 0 || cents === null) return;
    try {
      const saved = await setPrice.mutateAsync(initial ? { amountCents: cents, initialEffectiveFrom: from } : { amountCents: cents });
      onClose();
      toast({ tone: 'success', title: initial ? 'Tarifa guardada' : 'Nueva tarifa programada',
        description: `${formatMoney(saved.amountCents)} cada 30 días desde el ${formatDate(saved.effectiveFrom)}.` });
    } catch (error) {
      if (isAbort(error)) return;
      setErrors({ form: error instanceof ApiError && error.status === 409
        ? 'Ya hay una tarifa programada para mañana. Vas a poder cambiarla de nuevo a partir de mañana.'
        : errorMessage(error) });
    }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title={initial ? 'Cargar la tarifa' : 'Cambiar la tarifa'}
      description={initial ? 'Es el monto que se cobra por cada 30 días de cuota.' : `La nueva tarifa rige desde mañana, ${formatDate(tomorrow)}. Los pagos ya registrados no cambian.`}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" onClick={() => void submit()} loading={busy}>{initial ? 'Guardar tarifa' : 'Programar tarifa'}</Button>
      </>}>
      <div className={styles.stackGap}>
        <Field label="Monto por 30 días, en pesos" inputMode="decimal" autoComplete="off" value={amount} error={errors.amount}
          hint="Sin el signo $. Usá coma solo para los centavos." onChange={(event) => setAmount(event.target.value)} />
        {initial ? (
          <Field label="Rige desde" type="date" max={today} value={from} error={errors.from}
            hint="Hoy o una fecha anterior. No se aceptan pagos antes de esta fecha." onChange={(event) => setFrom(event.target.value)} />
        ) : (
          <p className="sx-hint" style={{ margin: 0 }}>Cada cambio es definitivo: no se puede editar ni programar otro para el mismo día.</p>
        )}
        {errors.form ? <p className={styles.err} role="alert">{errors.form}</p> : null}
      </div>
    </Modal>
  );
}

/** Current and scheduled tariff; GymAdmin can set or schedule a change. */
export function PriceCard({ canEdit }: { canEdit: boolean }) {
  const prices = usePrices();
  const [editing, setEditing] = useState(false);
  const today = businessToday();
  const { current, next } = tariffOn(prices.data ?? [], today);
  const previous = (prices.data ?? []).filter((price) => price.effectiveFrom < (current?.effectiveFrom ?? today)).reverse().slice(0, 3);
  return (
    <div className="sx-card">
      <div className="sx-card-head">
        <div><h3>Tarifa</h3><p>Monto de cada cuota de 30 días</p></div>
        {canEdit && prices.data ? (
          <Button size="sm" icon="edit" onClick={() => setEditing(true)} disabled={Boolean(next) && prices.data.length > 0}>
            {prices.data.length === 0 ? 'Cargar' : 'Cambiar'}
          </Button>
        ) : null}
      </div>
      <div className="sx-card-body">
        {prices.isError ? <p className={styles.err} role="alert">No pudimos cargar la tarifa. Probá de nuevo en un momento.</p>
          : !prices.data ? <div className={styles.skelCalc} aria-hidden="true"><Skeleton width="60%" height={12} /><Skeleton width="80%" height={12} /></div>
            : !current && !next ? (
              <p className="sx-hint" style={{ margin: 0 }}>
                Todavía no hay tarifa. {canEdit ? 'Cargala para empezar a registrar pagos.' : 'Pedile a la administración que la cargue para registrar pagos.'}
              </p>
            ) : (
              <dl className="sx-summary">
                {current ? <><dt>Vigente</dt><dd>{formatMoney(current.amountCents)}</dd><dt>Desde</dt><dd>{formatDate(current.effectiveFrom)}</dd></> : null}
                {next ? <><dt>Desde el {formatDate(next.effectiveFrom, { short: true })}</dt><dd>{formatMoney(next.amountCents)} <Badge tone="info">Programada</Badge></dd></> : null}
                {previous.map((price) => <span key={price.id} style={{ display: 'contents' }}><dt className={styles.muted}>Desde el {formatDate(price.effectiveFrom)}</dt><dd className={styles.muted}>{formatMoney(price.amountCents)}</dd></span>)}
              </dl>
            )}
      </div>
      {canEdit && next ? (
        <div className="sx-card-foot"><p className="sx-hint" style={{ margin: 0 }}>Ya hay un cambio programado para mañana. Podés hacer otro a partir de mañana.</p></div>
      ) : null}
      {editing && prices.data ? <PriceModal prices={prices.data} onClose={() => setEditing(false)} /> : null}
    </div>
  );
}
