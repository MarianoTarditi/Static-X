import { useState, type FormEvent } from 'react';
import { Button, Skeleton, Switch, useToast } from '@/components/ui';
import { centsToPesosInput, formatMoney, pesosToCents } from '@/lib/format';
import { isAbort } from '@/lib/http';
import { LIMITS, settingsError, useSettingsMutations, useStudentPaymentSettings, type StudentPaymentSettings } from '../api';
import { basisPointsToInput, formatBasisPoints, percentToBasisPoints } from '../labels';
import styles from './GymSettings.module.css';

interface Values { enrollmentOn: boolean; enrollment: string; discountOn: boolean; discount: string }
type Errors = Partial<Record<'enrollment' | 'discount' | 'form', string>>;

function Form({ id, settings, showSubmit, onSaved }: { id: string; settings: StudentPaymentSettings; showSubmit: boolean; onSaved?: () => void }) {
  const toast = useToast();
  const { saveStudentPayments } = useSettingsMutations();
  const [values, setValues] = useState<Values>({
    enrollmentOn: settings.enrollmentFeeCents > 0, enrollment: settings.enrollmentFeeCents > 0 ? centsToPesosInput(settings.enrollmentFeeCents) : '',
    discountOn: settings.cashDiscountBasisPoints > 0, discount: settings.cashDiscountBasisPoints > 0 ? basisPointsToInput(settings.cashDiscountBasisPoints) : '',
  });
  const [errors, setErrors] = useState<Errors>({});

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (saveStudentPayments.isPending) return;
    const fee = values.enrollmentOn ? pesosToCents(values.enrollment) : 0;
    const discount = values.discountOn ? percentToBasisPoints(values.discount) : 0;
    const next: Errors = {};
    if (fee === null || fee < 0 || fee > LIMITS.maxEnrollmentFeeCents || (values.enrollmentOn && fee === 0)) next.enrollment = 'Ingresá el monto en pesos. Por ejemplo: 10.000';
    if (discount === null || discount > LIMITS.maxCashDiscountBasisPoints || (values.discountOn && discount === 0)) next.discount = 'Ingresá un porcentaje entre 0,01 y 99,99. Por ejemplo: 10';
    setErrors(next);
    if (Object.keys(next).length > 0 || fee === null || discount === null) return;
    try {
      const saved = await saveStudentPayments.mutateAsync({ enrollmentFeeCents: fee, cashDiscountBasisPoints: discount });
      toast({
        tone: 'success', title: 'Cobros guardados',
        description: `${saved.enrollmentFeeCents > 0 ? `Inscripción de ${formatMoney(saved.enrollmentFeeCents)}` : 'Sin inscripción'}, ${
          saved.cashDiscountBasisPoints > 0 ? `${formatBasisPoints(saved.cashDiscountBasisPoints)} de descuento en efectivo` : 'sin descuento en efectivo'}.`,
      });
      onSaved?.();
    } catch (error) {
      if (!isAbort(error)) setErrors({ form: settingsError(error) });
    }
  };

  return (
    <form id={id} className={styles.stack} onSubmit={(event) => void submit(event)} noValidate>
      <div className={styles.two}>
        <div className="sx-card">
          <div className="sx-card-head"><div><h3>Otros cobros</h3><p>Fuera de la cuota</p></div></div>
          <div className={`sx-card-body ${styles.rows}`}>
            <Switch label="Inscripción" description="Una sola vez, en el primer pago del alumno" checked={values.enrollmentOn}
              onChange={(event) => setValues((current) => ({ ...current, enrollmentOn: event.target.checked }))} />
            {values.enrollmentOn ? (
              <div>
                <label className="sx-label" htmlFor={`${id}-fee`}>Monto de la inscripción</label>
                <span className={styles.money}><b aria-hidden="true">$</b>
                  <input id={`${id}-fee`} className={errors.enrollment ? 'sx-input is-error' : 'sx-input'} inputMode="decimal" autoComplete="off"
                    value={values.enrollment} aria-invalid={Boolean(errors.enrollment) || undefined}
                    aria-describedby={errors.enrollment ? `${id}-fee-error` : undefined}
                    onChange={(event) => setValues((current) => ({ ...current, enrollment: event.target.value }))} />
                </span>
                {errors.enrollment ? <p className="sx-error-text" id={`${id}-fee-error`}>{errors.enrollment}</p> : null}
              </div>
            ) : null}
          </div>
        </div>
        <div className="sx-card">
          <div className="sx-card-head"><div><h3>Descuentos</h3><p>Se aplican al cobrar</p></div></div>
          <div className={`sx-card-body ${styles.rows}`}>
            <Switch label="Pago en efectivo" description="Se descuenta de la cuota cuando el alumno paga en efectivo" checked={values.discountOn}
              onChange={(event) => setValues((current) => ({ ...current, discountOn: event.target.checked }))} />
            {values.discountOn ? (
              <div>
                <label className="sx-label" htmlFor={`${id}-discount`}>Porcentaje de descuento</label>
                <span className={`${styles.money} ${styles.percent}`}>
                  <input id={`${id}-discount`} className={errors.discount ? 'sx-input is-error' : 'sx-input'} inputMode="decimal" autoComplete="off"
                    value={values.discount} aria-invalid={Boolean(errors.discount) || undefined}
                    aria-describedby={errors.discount ? `${id}-discount-error` : undefined}
                    onChange={(event) => setValues((current) => ({ ...current, discount: event.target.value }))} /><b aria-hidden="true">%</b>
                </span>
                {errors.discount ? <p className="sx-error-text" id={`${id}-discount-error`}>{errors.discount}</p> : null}
              </div>
            ) : null}
          </div>
        </div>
      </div>
      {errors.form ? <p className={styles.err} role="alert">{errors.form}</p> : null}
      {showSubmit ? (
        <div className={styles.formActions}>
          <Button type="submit" variant="primary" loading={saveStudentPayments.isPending}>Guardar cobros</Button>
        </div>
      ) : null}
    </form>
  );
}

/** Enrollment fee and cash discount (GET/PUT /api/gym/settings/student-payments), applied by the payment preview. */
export function StudentPaymentsForm({ id, showSubmit = true, onSaved }: { id: string; showSubmit?: boolean; onSaved?: () => void }) {
  const settings = useStudentPaymentSettings();
  if (settings.isError) return <p className={styles.err} role="alert">{settingsError(settings.error, 'No pudimos cargar los cobros. Probá de nuevo en un momento.')}</p>;
  if (!settings.data) return <div className={styles.two} aria-hidden="true"><Skeleton width="100%" height={140} /><Skeleton width="100%" height={140} /></div>;
  return <Form id={id} settings={settings.data} showSubmit={showSubmit} onSaved={onSaved} />;
}
