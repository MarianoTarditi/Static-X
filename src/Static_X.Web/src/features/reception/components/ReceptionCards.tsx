import { useState } from 'react';
import { Button, Segmented, Skeleton, useToast } from '@/components/ui';
import { errorMessage, isAbort } from '@/lib/http';
import { MAX_WARNING_DAYS, useReceptionMutations, useReceptionSettings, type ReceptionReport } from '../api';
import { currentBusinessHour } from '../labels';
import styles from './ReceptionCards.module.css';

const WARNING_OPTIONS = [
  { value: '0', label: 'Sin aviso' }, { value: '1', label: '1 día' }, { value: '2', label: '2 días' }, { value: '3', label: '3 días' },
] satisfies Array<{ value: string; label: string }>;

/** Entry rules: only the expiry warning is configurable, and only with Reception:Update; otherwise the card just shows it. */
export function RulesCard({ canEdit }: { canEdit: boolean }) {
  const toast = useToast();
  const settings = useReceptionSettings();
  const { saveSettings } = useReceptionMutations();
  const [draft, setDraft] = useState<string | null>(null);
  const saved = settings.data ? String(settings.data.warningDays) : null;
  const value = draft ?? saved ?? '0';
  const save = async () => {
    try {
      const result = await saveSettings.mutateAsync(Math.min(MAX_WARNING_DAYS, Number(value)));
      setDraft(null);
      toast({ tone: 'success', title: 'Reglas guardadas', description: result.warningDays === 0 ? 'La tablet no avisa antes del vencimiento.' : `La tablet avisa desde ${result.warningDays === 1 ? '1 día' : `${result.warningDays} días`} antes del vencimiento.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos guardar las reglas', description: errorMessage(error) });
    }
  };
  return (
    <section className="sx-card" aria-label="Reglas de ingreso">
      <div className="sx-card-head"><div><h3>Reglas de ingreso</h3><p>Se aplican en la tablet al instante</p></div></div>
      <div className={`sx-card-body ${styles.rules}`}>
        {settings.isError ? <p className={styles.err} role="alert">No pudimos cargar las reglas. {errorMessage(settings.error)}</p>
          : !settings.data ? <Skeleton width="100%" height={64} />
            : (
              <div className={styles.fld}>
                <span className="sx-label">Avisar antes del vencimiento</span>
                {canEdit ? (
                  <div className={styles.full}>
                    <Segmented label="Días de aviso antes del vencimiento" options={WARNING_OPTIONS} value={value} onChange={setDraft} />
                  </div>
                ) : <strong>{WARNING_OPTIONS.find((option) => option.value === value)?.label}</strong>}
                <small className="sx-hint">Quien está por vencer entra igual y ve el aviso «Por vencer».</small>
              </div>
            )}
        <p className={styles.fixed}>La cuota vencida y las fichas sin pagos siempre frenan el ingreso.</p>
      </div>
      {canEdit ? (
        <div className="sx-card-foot">
          <Button variant="primary" size="sm" icon="check" loading={saveSettings.isPending} disabled={!settings.data || value === saved} onClick={() => void save()}>Guardar reglas</Button>
        </div>
      ) : null}
    </section>
  );
}

/** Admitted visits per hour today; the current Buenos Aires hour is highlighted. */
export function HoursCard({ report, error }: { report: ReceptionReport | undefined; error: boolean }) {
  const hour = currentBusinessHour();
  let body;
  if (error) body = <p className={styles.err} role="alert">No pudimos cargar los ingresos por hora.</p>;
  else if (!report) body = <Skeleton width="100%" height={150} />;
  else {
    const firstActive = report.hours.findIndex((entry) => entry.admittedVisits > 0);
    const start = Math.max(0, Math.min(firstActive === -1 ? hour : firstActive, hour), hour - 11);
    const shown = report.hours.slice(start, hour + 1);
    const max = Math.max(1, ...shown.map((entry) => entry.admittedVisits));
    body = report.totalAdmittedVisits === 0 ? <p className={styles.muted}>Todavía no hubo ingresos hoy.</p> : (
      <div className={styles.hours} style={{ gridTemplateColumns: `repeat(${shown.length}, minmax(0, 1fr))` }} role="img"
        aria-label={`Ingresos por hora: ${shown.map((entry) => `${entry.hour} h ${entry.admittedVisits}`).join(', ')} hasta ahora`}>
        {shown.map((entry) => (
          <div key={entry.hour} className={entry.hour === hour ? `${styles.hb} ${styles.now}` : styles.hb}>
            <span className={styles.hv}>{entry.admittedVisits}</span>
            <span className={styles.hbar} style={{ height: `${Math.max(4, Math.round((entry.admittedVisits / max) * 100))}%` }} />
            <span className={styles.hl}>{entry.hour} h</span>
          </div>
        ))}
      </div>
    );
  }
  return (
    <section className="sx-card" aria-label="Ingresos por hora">
      <div className="sx-card-head"><div><h3>Ingresos por hora</h3><p>Hoy, hasta las {String(hour).padStart(2, '0')} h</p></div></div>
      <div className="sx-card-body">{body}</div>
    </section>
  );
}
