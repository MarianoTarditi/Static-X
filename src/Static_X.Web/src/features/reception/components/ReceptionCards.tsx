import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, Pagination, Person, Segmented, Skeleton, useToast } from '@/components/ui';
import { usePageReserve } from '@/components/ui/usePageReserve';
import { formatCount, formatDate, formatTime } from '@/lib/format';
import { errorMessage, isAbort } from '@/lib/http';
import { MAX_WARNING_DAYS, useDevices, useOccupants, useReceptionMutations, useReceptionSettings, type ReceptionDevice, type ReceptionReport } from '../api';
import { currentBusinessHour } from '../labels';
import { useClientPage, useLoadAllPages } from '../useClientPages';
import styles from './ReceptionCards.module.css';

const when = (value: string) => `${formatDate(value, { short: true })} ${formatTime(value)}`;
/** Approximate height of one occupant row, in px, used to keep the pagination bar fixed. */
const OCCUPANT_ROW_HEIGHT = 52;

/** Tablet connection summary for the page head (null without data or active tablets): online when a non-revoked tablet sent a heartbeat in the last 90 s. */
export function deviceStatus(devices: ReceptionDevice[] | undefined): { online: boolean; title: string; detail: string } | null {
  if (!devices) return null;
  const active = devices.filter((device) => device.revokedAt === null);
  if (active.length === 0) return null;
  const online = active.filter((device) => device.isOnline);
  const latest = active.map((device) => device.lastContactAt).filter((value): value is string => value !== null)
    .reduce<string | null>((best, value) => (best === null || Date.parse(value) > Date.parse(best) ? value : best), null);
  const title = active.length === 1 ? 'Tablet de recepción' : `${formatCount(active.length)} tablets de recepción`;
  if (online.length > 0) return { online: true, title, detail: latest ? `Conectada, último contacto ${formatTime(latest)}` : 'Conectada' };
  return { online: false, title, detail: latest ? `Sin conexión, último contacto ${when(latest)}` : 'Todavía no se conectó' };
}

/** Page-head chip with the tablet state; links to the tablet management screen. */
export function DeviceChip() {
  const devices = useDevices(1);
  const status = deviceStatus(devices.data);
  if (!status) return null;
  return (
    <Link to="/recepcion/tablets" className={styles.dev}>
      <span className={status.online ? styles.live : styles.offline} aria-hidden="true" />
      <span><strong>{status.title}</strong><small>{status.detail}</small></span>
    </Link>
  );
}

const WARNING_OPTIONS = [
  { value: '0', label: 'Sin aviso' }, { value: '1', label: '1 día' }, { value: '2', label: '2 días' }, { value: '3', label: '3 días' },
] satisfies Array<{ value: string; label: string }>;

/** Entry rules: only the expiry warning is configurable; grace days and exceptions are disabled by the API. */
export function RulesCard() {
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
                <div className={styles.full}>
                  <Segmented label="Días de aviso antes del vencimiento" options={WARNING_OPTIONS} value={value} onChange={setDraft} />
                </div>
                <small className="sx-hint">Quien está por vencer entra igual y ve el aviso «Por vencer».</small>
              </div>
            )}
        <p className={styles.fixed}>La cuota vencida y las fichas sin pagos siempre frenan el ingreso. No hay días de gracia ni excepciones.</p>
      </div>
      <div className="sx-card-foot">
        <Button variant="primary" size="sm" icon="check" loading={saveSettings.isPending} disabled={!settings.data || value === saved} onClick={() => void save()}>Guardar reglas</Button>
      </div>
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

/** People with an open visit; staff record the exit (it can include open visits from previous days). */
export function OccupantsCard() {
  const toast = useToast();
  const occupants = useOccupants();
  const { recordExit } = useReceptionMutations();
  const [leaving, setLeaving] = useState<number | null>(null);
  useLoadAllPages(occupants);
  const items = occupants.data?.pages.flat() ?? [];
  const pager = useClientPage(occupants.data ? items : undefined);
  const loadingMore = occupants.hasNextPage || occupants.isFetchingNextPage;
  // Several pages keep the list at a full page's height so the pagination bar never moves on the last page.
  const { attach: attachReserve, style: reserveStyle } = usePageReserve({ enabled: pager.totalCount > pager.pageSize,
    pageSize: pager.pageSize, rowCount: pager.rows?.length, rowHeight: OCCUPANT_ROW_HEIGHT });
  const exit = async (visitId: number, name: string) => {
    setLeaving(visitId);
    try {
      await recordExit.mutateAsync(visitId);
      toast({ tone: 'success', title: 'Salida registrada', description: `${name} ya no figura en el gimnasio.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos registrar la salida', description: errorMessage(error) });
    } finally { setLeaving(null); }
  };
  return (
    <section className="sx-card" aria-label="En el gimnasio ahora">
      <div className="sx-card-head">
        <div><h3>En el gimnasio ahora</h3><p>{occupants.data ? (items.length === 0 ? 'No hay visitas abiertas' : `${formatCount(items.length)}${loadingMore ? ' o más' : ''} con la visita abierta`) : 'Cargando…'}</p></div>
      </div>
      {occupants.isError && !occupants.data ? (
        <p className={styles.empty} role="alert">No pudimos cargar quién está en el gimnasio. <button type="button" className={styles.inlineLink} onClick={() => void occupants.refetch()}>Probar de nuevo</button></p>
      ) : !occupants.data ? (
        <div className={styles.skel} aria-hidden="true"><Skeleton width="100%" height={36} /><Skeleton width="100%" height={36} /></div>
      ) : items.length === 0 ? (
        <p className={styles.empty}>Cuando alguien entra, aparece acá hasta que registres su salida.</p>
      ) : (
        <div ref={attachReserve} style={reserveStyle}>
        <ul className={`sx-rows ${styles.occupants}`}>
          {(pager.rows ?? []).map((item) => (
            <li key={item.visitId}>
              <Person name={item.studentName} detail={`Entró ${formatDate(item.enteredAt, { short: true })} a las ${formatTime(item.enteredAt)}`} />
              <Button size="sm" icon="logout" loading={leaving === item.visitId} disabled={leaving !== null && leaving !== item.visitId}
                aria-label={`Registrar la salida de ${item.studentName}`} onClick={() => void exit(item.visitId, item.studentName)}>Salida</Button>
            </li>
          ))}
        </ul>
        </div>
      )}
      {pager.totalCount > pager.pageSize ? (
        <Pagination page={pager.page} pageSize={pager.pageSize} totalCount={pager.totalCount} noun="personas" onPageChange={pager.setPage} />
      ) : null}
    </section>
  );
}
