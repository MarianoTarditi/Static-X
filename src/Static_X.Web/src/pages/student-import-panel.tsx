import { useState } from 'react';
import type { Session } from '@/auth/session';
import { Button } from '@/components/ui/button';
import { ErrorNotice } from '@/components/feedback';
import { ApiError, safeError } from '@/lib/api';

const statuses = {
  Ready: 'Lista para importar', Created: 'Ficha creada', InvalidName: 'Revise el nombre y el apellido',
  InvalidEmail: 'Revise el correo electrónico', DuplicateInFile: 'Correo repetido en el archivo', AlreadyExists: 'La ficha ya existe',
};

type Row = { row: number; firstName: string | null; lastName: string | null; email: string | null; status: keyof typeof statuses };
type ImportResult = { rows: Row[]; previewToken: string | null };

function parseImport(value: unknown): ImportResult {
  if (!value || typeof value !== 'object') throw new Error('Invalid import response');
  const { rows, previewToken } = value as Record<string, unknown>;
  if (!Array.isArray(rows) || (previewToken !== null && typeof previewToken !== 'string')) throw new Error('Invalid import response');
  for (const row of rows) {
    if (!row || !Number.isInteger(row.row) || typeof row.status !== 'string' || !Object.hasOwn(statuses, row.status) ||
      [row.firstName, row.lastName, row.email].some(value => value !== null && typeof value !== 'string')) throw new Error('Invalid import row');
  }
  return { rows, previewToken };
}

export function StudentImportPanel({ session, disabled }: { session: Session; disabled: boolean }) {
  const [file, setFile] = useState<File>();
  const [result, setResult] = useState<ImportResult>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const ready = result?.rows.filter(row => row.status === 'Ready').length ?? 0;
  const created = result?.rows.filter(row => row.status === 'Created').length ?? 0;

  async function submit(confirm: boolean) {
    if (!file || (confirm && !result?.previewToken)) return;
    const form = new FormData();
    form.append('file', file);
    if (confirm && result?.previewToken) form.append('previewToken', result.previewToken);
    setBusy(true);
    setError('');
    if (!confirm) setResult(undefined);
    try {
      const response = await session.privateMutation(`/students/import/${confirm ? 'confirm' : 'preview'}`, { method: 'POST', body: form });
      setResult(parseImport(response));
    } catch (failure) {
      setError(failure instanceof ApiError && failure.status === 409
        ? 'Vuelva a generar la vista previa antes de importar.'
        : failure instanceof ApiError && [400, 413].includes(failure.status)
          ? 'Revise el formato, las columnas y el tamaño del archivo.'
          : safeError(failure, 'No se pudo procesar el archivo. Intente nuevamente.'));
    } finally { setBusy(false); }
  }

  return <section className="setup-import" aria-labelledby="student-import-title">
    <h3 id="student-import-title">Importar alumnos desde Excel</h3>
    <p>Este paso es opcional. Use un archivo .xlsx de hasta 1 MB y 200 filas, con las columnas Nombre, Apellido y Correo electrónico.</p>
    <div className="setup-form">
      <label>Archivo de alumnos<input type="file" accept=".xlsx" disabled={busy || disabled} onChange={event => {
        setFile(event.target.files?.[0]); setResult(undefined); setError('');
      }} /></label>
      <Button variant="outline" disabled={!file || busy || disabled} onClick={() => { void submit(false); }}>Generar vista previa</Button>
    </div>
    {busy ? <p role="status">Procesando archivo…</p> : null}
    {error ? <ErrorNotice message={error} /> : null}
    {result ? <>
      <p role="status">{result.previewToken ? `Filas listas para importar: ${ready} de ${result.rows.length}.`
        : `Fichas creadas: ${created} de ${result.rows.length}.`}</p>
      <div className="table-scroll" tabIndex={0} role="region" aria-label="Resultados por fila">
        <table><thead><tr><th scope="col">Fila</th><th scope="col">Nombre y apellido</th><th scope="col">Correo electrónico</th><th scope="col">Resultado</th></tr></thead>
          <tbody>{result.rows.map(row => <tr key={row.row}><td>{row.row}</td><td>{[row.firstName, row.lastName].filter(Boolean).join(' ') || '—'}</td>
            <td>{row.email || '—'}</td><td>{statuses[row.status]}</td></tr>)}</tbody>
        </table>
      </div>
      {result.previewToken && ready > 0 ? <Button disabled={busy || disabled} onClick={() => { void submit(true); }}>Importar filas válidas</Button> : null}
    </> : null}
  </section>;
}
