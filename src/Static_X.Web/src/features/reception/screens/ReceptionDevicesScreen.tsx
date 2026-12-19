import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { ActionMenu, Badge, Breadcrumbs, Button, EmptyState, ConfirmDialog, Field, Modal, Person, SkeletonRows, useToast } from '@/components/ui';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { fullName, useStudent } from '@/features/students/api';
import { formatDate, formatTime } from '@/lib/format';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import {
  SERVER_PAGE_SIZE, useDevices, useOfflineRecords, useReceptionMutations,
  type OfflineDisposition, type OfflineRecord, type ReceptionDevice, type ReceptionDeviceRegistration,
} from '../api';
import { parseDeviceLink, saveDeviceLink, useDeviceHeartbeat } from '../deviceLink';
import { DeviceLinkControl } from '../components/DeviceLinkControl';
import { kindLabel } from '../labels';
import styles from './ReceptionDevices.module.css';
import dt from '@/components/ui/DataTable.module.css';

const when = (value: string) => `${formatDate(value, { short: true })} ${formatTime(value)}`;
const NAME_MAX = 80;

function DeviceState({ device }: { device: ReceptionDevice }) {
  if (device.revokedAt) return <Badge>Revocada</Badge>;
  return device.isOnline ? <Badge tone="success">Conectada</Badge> : <Badge tone="warning">Sin conexión</Badge>;
}

function RegisterDeviceModal({ onClose }: { onClose: () => void }) {
  const { registerDevice } = useReceptionMutations();
  const [name, setName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<ReceptionDeviceRegistration | null>(null);
  const [copied, setCopied] = useState(false);
  const [linkedHere, setLinkedHere] = useState(false);
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const value = name.trim();
    if (!value) { setError('Indicá un nombre para la tablet. Por ejemplo: Recepción principal'); return; }
    setError(null);
    try {
      setResult(await registerDevice.mutateAsync(value));
    } catch (failure) {
      if (isAbort(failure)) return;
      setError(failure instanceof ApiError && failure.status === 400 ? 'Indicá un nombre válido de hasta 80 caracteres.' : errorMessage(failure));
    }
  };
  const copy = async () => {
    if (!result) return;
    try { await navigator.clipboard.writeText(result.token); setCopied(true); } catch { setCopied(false); }
  };
  if (result) {
    const local = parseDeviceLink(result.id, result.token);
    return (
      <Modal open title="Tablet registrada" onClose={onClose}
        description="En la tablet, abra esta pantalla, seleccione Vincular tablet e ingrese estos datos. La credencial solo se muestra una vez."
        footer={<Button variant="primary" onClick={onClose}>Listo, ya la guardé</Button>}>
        <div className={styles.secret}>
          <span className="sx-label">Identificador</span>
          <code className={styles.code}>{result.id}</code>
          <span className="sx-label">Credencial</span>
          <code className={styles.code}>{result.token}</code>
          <span className={styles.secretActions}>
            <Button size="sm" icon="file" onClick={() => void copy()}>{copied ? 'Credencial copiada' : 'Copiar credencial'}</Button>
            {local ? <Button size="sm" icon="tablet" disabled={linkedHere} onClick={() => { saveDeviceLink(local); setLinkedHere(true); }}>
              {linkedHere ? 'Vinculada a este dispositivo' : 'Usar en este dispositivo'}
            </Button> : null}
          </span>
        </div>
      </Modal>
    );
  }
  return (
    <Modal open title="Registrar tablet" onClose={onClose} busy={registerDevice.isPending}
      description="La tablet usa una credencial propia para informar su conexión. No sirve para iniciar sesión ni para validar pases."
      footer={<><Button onClick={onClose} disabled={registerDevice.isPending}>Cancelar</Button><Button variant="primary" type="submit" form="register-device" loading={registerDevice.isPending}>Registrar tablet</Button></>}>
      <form id="register-device" onSubmit={(event) => void submit(event)} noValidate>
        <Field label="Nombre" error={error ?? undefined} value={name} maxLength={NAME_MAX} placeholder="Recepción principal"
          hint="Hasta 80 caracteres." onChange={(event) => setName(event.target.value)} />
      </form>
    </Modal>
  );
}

function DevicesCard() {
  const toast = useToast();
  const [page, setPage] = useState(1);
  const devices = useDevices(page);
  const { revokeDevice } = useReceptionMutations();
  const [registering, setRegistering] = useState(false);
  const [revoking, setRevoking] = useState<ReceptionDevice | null>(null);
  const [revokeError, setRevokeError] = useState<string | null>(null);
  const closeRevoke = () => { setRevoking(null); setRevokeError(null); };
  const confirmRevoke = async () => {
    if (!revoking) return;
    const device = revoking;
    setRevokeError(null);
    try {
      await revokeDevice.mutateAsync(device.id);
      closeRevoke();
      toast({ tone: 'success', title: 'Tablet revocada', description: `${device.name} ya no puede informar su conexión.` });
    } catch (error) {
      // Failures stay inline in the open dialog so the person can retry or cancel.
      if (!isAbort(error)) setRevokeError(errorMessage(error));
    }
  };
  const items = devices.data ?? [];
  return (
    <section className="sx-table-wrap" aria-label="Tablets">
      <div className="sx-card-head">
        <div><h3>Tablets</h3><p>Una tablet figura conectada si informó su conexión en el último minuto y medio.</p></div>
        <Button variant="primary" size="sm" icon="plus" onClick={() => setRegistering(true)}>Registrar tablet</Button>
      </div>
      {devices.isError && !devices.data ? (
        <EmptyState title="No pudimos cargar las tablets" art="error" role="alert" action={<Button icon="refresh" onClick={() => void devices.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo.
        </EmptyState>
      ) : devices.data && items.length === 0 && page === 1 ? (
        <EmptyState title="Todavía no registraste tablets">Registrá la tablet de recepción para ver si está conectada.</EmptyState>
      ) : (
        <div className="sx-table-scroll">
          <table className={`sx-table ${styles.table} ${dt.table} ${dt.fixed}`} style={{ minWidth: 600 }}>
            <colgroup><col /><col style={{ width: 160 }} /><col style={{ width: 260 }} /><col className={dt.colActions} /></colgroup>
            <thead><tr><th scope="col">Tablet</th><th scope="col">Estado</th><th scope="col">Último contacto</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
            <tbody aria-busy={!devices.data || undefined}>
              {devices.data ? items.map((device) => (
                <tr key={device.id}>
                  <td className={dt.ellipsis} title={device.name}><strong>{device.name}</strong></td>
                  <td><DeviceState device={device} /></td>
                  <td className={styles.muted}>{device.lastContactAt ? when(device.lastContactAt) : 'Nunca'}{device.revokedAt ? `, revocada el ${when(device.revokedAt)}` : ''}</td>
                  <td className={dt.act}>
                    {device.revokedAt ? null : (
                      <ActionMenu portal label={`Más acciones para ${device.name}`} actions={[{ label: 'Revocar tablet', icon: 'ban', danger: true, onSelect: () => setRevoking(device) }]} />
                    )}
                  </td>
                </tr>
              )) : <SkeletonRows rows={3} columns={4} />}
            </tbody>
          </table>
        </div>
      )}
      {page > 1 || items.length === SERVER_PAGE_SIZE ? (
        <div className="sx-card-foot">
          <Button size="sm" variant="ghost" icon="chevronLeft" disabled={page === 1} onClick={() => setPage(page - 1)}>Anterior</Button>
          <Button size="sm" variant="ghost" disabled={items.length < SERVER_PAGE_SIZE} onClick={() => setPage(page + 1)}>Siguiente</Button>
        </div>
      ) : null}
      {registering ? <RegisterDeviceModal onClose={() => setRegistering(false)} /> : null}
      <ConfirmDialog open={revoking !== null} title={`¿Revocar ${revoking?.name ?? 'la tablet'}?`} onCancel={closeRevoke} busy={revokeDevice.isPending} error={revokeError}
        description="Su credencial deja de funcionar y se conserva el último contacto. Para volver a usarla, registrala de nuevo."
        tone="danger" confirmLabel="Revocar tablet" busyLabel="Revocando…" onConfirm={() => void confirmRevoke()} />
    </section>
  );
}

function OfflineStudent({ studentId }: { studentId: number }) {
  const student = useStudent(studentId);
  const name = student.data ? fullName(student.data) : `Ficha ${studentId}`;
  return <Link to={`/students/${studentId}`} className={dt.personLink}><Person name={name} /></Link>;
}

function OfflineCard({ deviceNames }: { deviceNames: Map<string, string> }) {
  const toast = useToast();
  const records = useOfflineRecords();
  const { reviewOffline } = useReceptionMutations();
  const [busy, setBusy] = useState<number | null>(null);
  const items = records.data?.pages.flat() ?? [];
  const review = async (record: OfflineRecord, disposition: OfflineDisposition) => {
    setBusy(record.id);
    try {
      await reviewOffline.mutateAsync({ recordId: record.id, disposition });
      toast({ tone: 'success', title: disposition === 'Acknowledged' ? 'Registro confirmado' : 'Registro descartado',
        description: 'Queda en la auditoría. No cambia la ocupación ni registra un ingreso.' });
    } catch (error) {
      if (isAbort(error)) return;
      toast({ tone: 'danger', title: 'No pudimos revisar el registro',
        description: error instanceof ApiError && error.status === 409 ? 'Otra persona ya lo revisó con una decisión distinta.' : errorMessage(error) });
    } finally { setBusy(null); }
  };
  return (
    <section className="sx-table-wrap" aria-label="Registros sin conexión">
      <div className="sx-card-head">
        <div><h3>Registros sin conexión</h3><p>Entradas y salidas que una tablet anotó sin conexión y esperan revisión.</p></div>
      </div>
      {records.isError && !records.data ? (
        <EmptyState title="No pudimos cargar los registros" art="error" role="alert" action={<Button icon="refresh" onClick={() => void records.refetch()}>Probar de nuevo</Button>}>
          Revisá tu conexión y probá de nuevo.
        </EmptyState>
      ) : records.data && items.length === 0 ? (
        <EmptyState title="No hay registros pendientes">Cuando una tablet vuelva a conectarse, sus registros aparecen acá para revisarlos.</EmptyState>
      ) : (
        <div className="sx-table-scroll">
          <table className={`sx-table ${styles.table} ${dt.table} ${dt.fixed}`} style={{ minWidth: 820 }}>
            <colgroup><col /><col style={{ width: 112 }} /><col style={{ width: 200 }} /><col style={{ width: 180 }} /><col style={{ width: 232 }} /></colgroup>
            <thead><tr><th scope="col">Alumno</th><th scope="col">Tipo</th><th scope="col">Anotado</th><th scope="col">Tablet</th><th scope="col"><span className="visually-hidden">Acciones</span></th></tr></thead>
            <tbody aria-busy={!records.data || undefined}>
              {!records.data ? <SkeletonRows rows={3} columns={5} /> : items.map((record) => (
                <tr key={record.id}>
                  <td className={dt.account}><OfflineStudent studentId={record.studentId} /></td>
                  <td><Badge tone={record.kind === 'Entry' ? 'info' : 'neutral'}>{kindLabel(record.kind)}</Badge></td>
                  <td className={styles.muted}>{when(record.capturedAt)}<small className={styles.sub}>Recibido {when(record.receivedAt)}</small></td>
                  <td className={styles.muted}>{deviceNames.get(record.deviceId) ?? 'Tablet de recepción'}</td>
                  <td className={dt.act}>
                    <span className={styles.actions}>
                      <Button size="sm" icon="check" loading={busy === record.id && reviewOffline.variables?.disposition === 'Acknowledged'} disabled={busy !== null}
                        aria-label={`Confirmar el registro ${record.id}`} onClick={() => void review(record, 'Acknowledged')}>Confirmar</Button>
                      <Button size="sm" variant="ghost" disabled={busy !== null}
                        aria-label={`Descartar el registro ${record.id}`} onClick={() => void review(record, 'Discarded')}>Descartar</Button>
                    </span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {records.hasNextPage ? (
        <div className="sx-card-foot"><Button size="sm" variant="ghost" loading={records.isFetchingNextPage} onClick={() => void records.fetchNextPage()}>Ver más</Button></div>
      ) : null}
      <p className={styles.tip}>Confirmar solo deja constancia: no valida pases ni cambia quién está en el gimnasio. Si la persona está presente, registrá su ingreso o salida desde Check-in.</p>
    </section>
  );
}

/** Reception tablets (GymAdmin) and offline reconciliation review (selected staff). */
export function ReceptionDevicesScreen() {
  usePageTitle('Tablets de recepción');
  const account = useAccount();
  const isAdmin = access.gymAdmin(account);
  const devices = useDevices(1, isAdmin);
  const link = useDeviceHeartbeat();
  const deviceNames = new Map((devices.data ?? []).map((device) => [device.id, device.name]));
  return (
    <>
      <Breadcrumbs items={[{ label: 'Check-in', to: '/recepcion' }, { label: 'Tablets de recepción' }]} />
      <div className="sx-page-head">
        <div>
          <h1>Tablets de recepción</h1>
          <p>{isAdmin ? 'Registrá las tablets, mirá si están conectadas y revisá lo que anotaron sin conexión.' : 'Revisá lo que las tablets anotaron sin conexión.'}</p>
        </div>
      </div>
      <div className={styles.stack}>
        <DeviceLinkControl link={link.link} state={link.state} onChange={link.setLink} />
        {isAdmin ? <DevicesCard /> : null}
        <OfflineCard deviceNames={deviceNames} />
      </div>
    </>
  );
}
