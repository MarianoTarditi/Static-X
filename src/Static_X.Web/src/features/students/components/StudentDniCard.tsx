import { useRef, useState, type FormEvent } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Button } from '@/components/ui';
import { ApiError } from '@/lib/http';

export function StudentDniCard({ studentId }: { studentId: number }) {
  const { session, state } = useSession();
  const client = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const path = `/students/${studentId}/dni`;
  const key = ['students', 'dni', ...(state.status === 'authenticated' ? accountKey(state.account) : []), studentId];
  const status = useQuery({
    queryKey: key,
    queryFn: async ({ signal }) => {
      const value = await session.privateGet(path, signal);
      if (typeof value !== 'boolean') throw new Error('Invalid DNI status.');
      return value;
    },
  });

  async function save(dni: string | null) {
    setError('');
    setBusy(true);
    try {
      await client.cancelQueries({ queryKey: key });
      await session.privatePut(path, { dni });
      if (input.current) input.current.value = '';
      client.setQueryData(key, dni !== null);
    } catch (cause) {
      const code = cause instanceof ApiError ? cause.status : null;
      setError(code === 409 ? 'Ese DNI ya está registrado en otra ficha.' : code === 400 ?
        'Ingrese un DNI de 7 u 8 dígitos.' : 'No se pudo actualizar el DNI. Intente nuevamente.');
    } finally {
      setBusy(false);
    }
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const value = input.current?.value.trim();
    if (!busy && value) void save(value);
  }

  return (
    <section className="sx-card" aria-label="DNI para recepción">
      <div className="sx-card-head"><h3>DNI para recepción</h3></div>
      <div className="sx-card-body">
        {status.isError ? <p role="alert">No se pudo consultar el DNI. <Button size="sm" onClick={() => void status.refetch()}>Reintentar</Button></p> :
          status.data === undefined ? <p role="status">Consultando el DNI…</p> : <>
            <p role="status">{status.data ? 'DNI registrado' : 'Sin DNI registrado'}</p>
            <form onSubmit={submit}>
              <label className="sx-label" htmlFor="student-reception-dni">{status.data ? 'Nuevo DNI' : 'DNI'}</label>
              <input ref={input} id="student-reception-dni" className="sx-input" inputMode="numeric" autoComplete="off"
                spellCheck={false} maxLength={24} required readOnly={busy} />
              <div className="sx-actions">
                <Button type="submit" size="sm" disabled={busy}>Guardar DNI</Button>
                {status.data ? <Button type="button" size="sm" disabled={busy} onClick={() => void save(null)}>Quitar DNI</Button> : null}
              </div>
            </form>
          </>}
        {error ? <p role="alert">{error}</p> : null}
      </div>
    </section>
  );
}
