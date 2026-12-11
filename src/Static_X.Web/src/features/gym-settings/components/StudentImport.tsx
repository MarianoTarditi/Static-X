import { useId, useRef, useState, type DragEvent } from 'react';
import { Badge, Button, Icon, useToast } from '@/components/ui';
import { formatBytes, formatCount } from '@/lib/format';
import { ApiError, isAbort } from '@/lib/http';
import { LIMITS, importError, useStudentImport, type ImportRow } from '../api';
import { IMPORT_STATUS } from '../labels';
import styles from './GymSettings.module.css';

type Phase =
  | { kind: 'idle' }
  | { kind: 'previewing'; file: File; fraction: number }
  | { kind: 'preview'; file: File; rows: ImportRow[]; token: string }
  | { kind: 'confirming'; file: File; rows: ImportRow[] }
  | { kind: 'done'; file: File; rows: ImportRow[] };

const plural = (count: number, one: string, many: string) => `${formatCount(count)} ${count === 1 ? one : many}`;

function validateWorkbook(file: File): string | null {
  if (!/\.xlsx$/i.test(file.name)) return 'Elegí un archivo de Excel .xlsx.';
  if (file.size === 0) return 'El archivo está vacío. Elegí otro.';
  if (file.size > LIMITS.importBytes) return 'El archivo pesa más de 1 MB. Dividilo en archivos más chicos.';
  return null;
}

function RowsTable({ rows, caption }: { rows: ImportRow[]; caption: string }) {
  return (
    <div className={styles.importTable}>
      <table className="sx-table">
        <caption className="visually-hidden">{caption}</caption>
        <thead><tr><th scope="col">Fila</th><th scope="col">Nombre</th><th scope="col">Correo</th><th scope="col">Estado</th></tr></thead>
        <tbody>
          {rows.map((row) => {
            const status = IMPORT_STATUS[row.status];
            const problem = status.tone === 'warning';
            const name = [row.firstName, row.lastName].filter(Boolean).join(' ');
            return (
              <tr key={row.row} className={problem ? styles.problemRow : undefined}>
                <td className="sx-num">{row.row}</td>
                <td>{name || <span className={styles.muted}>Sin nombre</span>}</td>
                <td className={styles.email}>{row.email || <span className={styles.muted}>Sin correo</span>}</td>
                <td><Badge tone={status.tone}>{status.label}</Badge></td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/**
 * Excel student import: preview (POST /api/students/import/preview) shows each row's result without saving; confirm
 * sends the same workbook and its previewToken (POST …/confirm) and only creates the eligible rows.
 */
export function StudentImport({ onImported }: { onImported?: (created: number) => void }) {
  const toast = useToast();
  const inputId = useId();
  const input = useRef<HTMLInputElement>(null);
  const { preview, confirm } = useStudentImport();
  const [phase, setPhase] = useState<Phase>({ kind: 'idle' });
  const [over, setOver] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const busy = phase.kind === 'previewing' || phase.kind === 'confirming';

  const runPreview = async (file: File) => {
    setPhase({ kind: 'previewing', file, fraction: 0 });
    try {
      const result = await preview.mutateAsync({ file, onProgress: (fraction) => setPhase((current) => (current.kind === 'previewing' ? { ...current, fraction } : current)) });
      setPhase({ kind: 'preview', file, rows: result.rows, token: result.previewToken! });
    } catch (failure) {
      if (isAbort(failure)) return;
      setPhase({ kind: 'idle' });
      setError(importError(failure));
    }
  };

  const choose = (file: File | undefined) => {
    if (!file || busy) return;
    const invalid = validateWorkbook(file);
    setError(invalid);
    if (!invalid) void runPreview(file);
  };

  const onDrop = (event: DragEvent) => {
    event.preventDefault();
    setOver(false);
    choose(event.dataTransfer.files[0]);
  };

  const runConfirm = async () => {
    if (phase.kind !== 'preview') return;
    const { file, rows, token } = phase;
    setError(null);
    setPhase({ kind: 'confirming', file, rows });
    try {
      const result = await confirm.mutateAsync({ file, previewToken: token });
      setPhase({ kind: 'done', file, rows: result.rows });
      const created = result.rows.filter((row) => row.status === 'Created').length;
      toast({ tone: 'success', title: created === 1 ? 'Importamos 1 alumno' : `Importamos ${formatCount(created)} alumnos` });
      onImported?.(created);
    } catch (failure) {
      if (isAbort(failure)) return;
      const definite = failure instanceof ApiError && failure.status < 500;
      setError(definite ? importError(failure) : 'No sabemos si la importación se aplicó. Revisá el listado de alumnos antes de confirmar de nuevo.');
      // A mismatch (or any rejection) never reuses the old token: review the same file again for a fresh preview.
      if (failure instanceof ApiError && failure.status === 409) void runPreview(file);
      else setPhase({ kind: 'preview', file, rows, token });
    }
  };

  const reset = () => { setPhase({ kind: 'idle' }); setError(null); };

  const ready = phase.kind === 'preview' || phase.kind === 'confirming' ? phase.rows.filter((row) => row.status === 'Ready').length : 0;
  const problems = phase.kind === 'preview' || phase.kind === 'confirming' ? phase.rows.length - ready : 0;
  const created = phase.kind === 'done' ? phase.rows.filter((row) => row.status === 'Created').length : 0;

  return (
    <div className={styles.stack}>
      <input ref={input} id={inputId} type="file" className="visually-hidden" tabIndex={-1}
        accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" aria-label="Elegir el archivo de Excel"
        onChange={(event) => { choose(event.target.files?.[0]); event.target.value = ''; }} />
      {phase.kind === 'idle' ? (
        <div className={over ? `sx-drop is-over ${styles.drop}` : `sx-drop ${styles.drop}`}
          onDragOver={(event) => { event.preventDefault(); setOver(true); }} onDragLeave={() => setOver(false)} onDrop={onDrop}>
          <Icon name="sheet" />
          <span><strong>Soltá el archivo acá</strong> o{' '}
            <button type="button" className={styles.linkButton} onClick={() => input.current?.click()}>elegilo</button>
          </span>
          <small>Excel .xlsx de hasta 1 MB y 200 alumnos. La primera hoja tiene que tener las columnas Nombre, Apellido y Correo electrónico.</small>
        </div>
      ) : (
        <div className="sx-file" role={busy ? 'status' : undefined}>
          <span className={`sx-file-thumb ${styles.sheetThumb}`}><Icon name="sheet" /></span>
          <span className="sx-file-body">
            <strong>{phase.file.name}</strong>
            <small>
              {phase.kind === 'previewing' ? `Revisando… ${Math.round(phase.fraction * 100)} % · ${formatBytes(phase.file.size)}`
                : phase.kind === 'confirming' ? 'Importando alumnos…'
                  : `${plural(phase.rows.length, 'fila', 'filas')} · ${formatBytes(phase.file.size)}`}
            </small>
            {phase.kind === 'previewing' ? <span className="sx-progress" role="progressbar" aria-label="Progreso de la carga del archivo" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(phase.fraction * 100)}><span style={{ width: `${Math.round(phase.fraction * 100)}%` }} /></span> : null}
          </span>
          {phase.kind === 'preview' ? <Button size="sm" variant="ghost" onClick={reset}>Cambiar</Button> : null}
        </div>
      )}
      {error ? <p className={styles.err} role="alert">{error}</p> : null}

      {phase.kind === 'preview' || phase.kind === 'confirming' ? (
        <>
          <div className={styles.importSummary}>
            <div className={styles.ok}><Icon name="success" /><span><b>{formatCount(ready)}</b> {ready === 1 ? 'listo para importar' : 'listos para importar'}</span></div>
            {problems > 0 ? (
              <div className={styles.warn}><Icon name="warning" /><span><b>{formatCount(problems)}</b> {problems === 1 ? 'fila no se importa' : 'filas no se importan'}: revisá el motivo en la tabla</span></div>
            ) : null}
          </div>
          <RowsTable rows={phase.rows} caption="Vista previa de la importación" />
          <div className={styles.formActions}>
            <Button variant="ghost" onClick={reset} disabled={phase.kind === 'confirming'}>Elegir otro archivo</Button>
            <Button variant="primary" icon="upload" onClick={() => void runConfirm()} loading={phase.kind === 'confirming'} disabled={ready === 0}>
              {ready === 1 ? 'Importar 1 alumno' : `Importar ${formatCount(ready)} alumnos`}
            </Button>
          </div>
          {ready === 0 ? <p className="sx-hint" style={{ margin: 0 }}>No hay filas para importar. Corregí el archivo y elegilo de nuevo.</p> : null}
        </>
      ) : null}

      {phase.kind === 'done' ? (
        <>
          <div className={styles.importSummary} role="status">
            <div className={styles.ok}><Icon name="success" /><span><b>{formatCount(created)}</b> {created === 1 ? 'alumno importado' : 'alumnos importados'}</span></div>
            {phase.rows.length - created > 0 ? (
              <div className={styles.warn}><Icon name="warning" /><span><b>{formatCount(phase.rows.length - created)}</b> sin importar: las fichas existentes no cambiaron</span></div>
            ) : null}
          </div>
          <RowsTable rows={phase.rows} caption="Resultado de la importación" />
          <div className={styles.formActions}><Button onClick={reset}>Importar otro archivo</Button></div>
        </>
      ) : null}
    </div>
  );
}
