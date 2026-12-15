import { useState } from 'react';
import { Button } from '@/components/ui';
import { useReminderSchedule, type ReminderSchedule } from '../api';

const fields = [
  { label: 'Tres días antes', enabled: 'beforeEnabled', time: 'beforeTime' },
  { label: 'Día del vencimiento', enabled: 'dueEnabled', time: 'dueTime' },
  { label: 'Después del vencimiento', enabled: 'overdueEnabled', time: 'overdueTime' },
] as const;

export function ReminderScheduleForm() {
  const { schedule, save } = useReminderSchedule();
  const [draft, setDraft] = useState<ReminderSchedule | null>(null);
  const values = draft ?? schedule.data;

  return (
    <section className="sx-card" aria-label="Calendario de recordatorios">
      <div className="sx-card-head"><div><h2>Calendario de recordatorios</h2><p>Elija las etapas y las horas en horario de Buenos Aires.</p></div></div>
      <div className="sx-card-body">
        {schedule.isError ? <p role="alert">No se pudo cargar el calendario. <Button size="sm" onClick={() => void schedule.refetch()}>Reintentar</Button></p>
          : !values ? <p role="status">Cargando calendario…</p> : (
            <form onSubmit={(event) => { event.preventDefault(); if (!save.isPending && draft) save.mutate(draft, { onSuccess: () => setDraft(null) }); }}>
              <fieldset disabled={save.isPending}>
                <legend>Etapas y horarios</legend>
                {fields.map((field) => <div key={field.enabled} className="sx-actions">
                  <label><input type="checkbox" checked={values[field.enabled]}
                    onChange={(event) => setDraft({ ...values, [field.enabled]: event.target.checked })} /> {field.label}</label>
                  <label>Hora <input type="time" aria-label={`Hora: ${field.label}`} required value={values[field.time]}
                    onChange={(event) => setDraft({ ...values, [field.time]: event.target.value })} /></label>
                </div>)}
              </fieldset>
              <Button type="submit" size="sm" disabled={!draft} loading={save.isPending}>Guardar calendario</Button>
              {save.isSuccess && !draft ? <p role="status">Calendario guardado.</p> : null}
              {save.isError ? <p role="alert">No se pudo guardar el calendario. Revise las horas y vuelva a intentarlo.</p> : null}
            </form>
          )}
      </div>
    </section>
  );
}
