import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button, Field, Modal, Select } from '@/components/ui';
import type { Trainer } from '@/features/trainers/api';
import { displayEmail } from '@/features/students/api';
import { addDays } from '@/lib/dates';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import type { ClassSettings, StaffClass } from '../api';
import { businessClock, businessDateOf, businessInstant, dayMonth, longDay } from '../time';
import styles from './Classes.module.css';

const CLOCK = /^([01]\d|2[0-3]):[0-5]\d$/;
const DATE = /^\d{4}-\d{2}-\d{2}$/;

interface Draft { name: string; trainerAccountId: string; date: string; start: string; end: string; capacity: string; room: string }
type Errors = Partial<Record<keyof Draft, string>>;

function initialDraft(target: StaffClass | null, date: string, trainers: Trainer[]): Draft {
  if (target) {
    return {
      name: target.name, trainerAccountId: target.trainerAccountId, date: businessDateOf(target.startsAt),
      start: businessClock(target.startsAt), end: businessClock(target.endsAt), capacity: String(target.capacity), room: target.room ?? '',
    };
  }
  return { name: '', trainerAccountId: trainers.find((trainer) => trainer.isEnabled)?.accountId ?? '', date, start: '18:00', end: '19:00', capacity: '15', room: '' };
}

/** Validates the draft and builds the API settings; an end clock at or before the start means the next day. */
function validate(draft: Draft): { errors: Errors; settings?: ClassSettings } {
  const errors: Errors = {};
  const name = draft.name.trim();
  if (!name) errors.name = 'Escribí el nombre de la clase. Por ejemplo: Funcional.';
  else if (name.length > 120) errors.name = 'Usá hasta 120 caracteres.';
  if (!draft.trainerAccountId) errors.trainerAccountId = 'Elegí quién da la clase.';
  if (!DATE.test(draft.date)) errors.date = 'Elegí la fecha.';
  if (!CLOCK.test(draft.start)) errors.start = 'Indicá la hora de inicio.';
  if (!CLOCK.test(draft.end)) errors.end = 'Indicá la hora de fin.';
  else if (draft.end === draft.start) errors.end = 'La clase tiene que durar al menos un minuto.';
  const capacity = Number(draft.capacity);
  if (!/^\d+$/.test(draft.capacity.trim()) || capacity < 1 || capacity > 10_000) errors.capacity = 'Indicá un cupo de 1 a 10.000 lugares.';
  const room = draft.room.trim();
  if (room.length > 120) errors.room = 'Usá hasta 120 caracteres.';
  if (Object.keys(errors).length) return { errors };
  const endDate = draft.end < draft.start ? addDays(draft.date, 1) : draft.date;
  return {
    errors,
    settings: {
      name, trainerAccountId: draft.trainerAccountId, startsAt: businessInstant(draft.date, draft.start),
      endsAt: businessInstant(endDate, draft.end), capacity, room: room || null,
    },
  };
}

function saveError(error: unknown, editing: boolean): string {
  if (error instanceof ApiError && error.status === 409) {
    return editing
      ? 'No pudimos guardar los cambios. Puede que el entrenador ya tenga otra clase en ese horario, que haya reservas u ofertas que impidan mover el horario o bajar el cupo, o que la clase haya cambiado mientras la editabas. Actualizamos la agenda: revisala y probá de nuevo.'
      : 'El entrenador ya tiene una clase programada en ese horario. Elegí otro horario o entrenador.';
  }
  if (error instanceof ApiError && error.status === 400) return 'Revisá los datos. Puede que el entrenador ya no esté disponible en este gimnasio.';
  if (error instanceof ApiError && error.status === 404) return 'La clase ya no existe. Actualizamos la agenda.';
  return errorMessage(error);
}

/** Create or edit an occurrence. Editing sends the class revision, so a concurrent change is rejected instead of overwritten. */
export function ClassFormModal({ target, date, trainers, trainerName, hasBookings, onClose, onSave }: {
  target: StaffClass | null; date: string; trainers: Trainer[]; trainerName: (accountId: string) => string; hasBookings: boolean;
  onClose: () => void; onSave: (settings: ClassSettings) => Promise<void>;
}) {
  const [draft, setDraft] = useState(() => initialDraft(target, date, trainers));
  const [errors, setErrors] = useState<Errors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (key: keyof Draft) => (value: string) => { setDraft((current) => ({ ...current, [key]: value })); setErrors((current) => ({ ...current, [key]: undefined })); };

  const options = trainers.filter((trainer) => trainer.isEnabled).map((trainer) => ({ value: trainer.accountId, label: displayEmail(trainer.email) }));
  if (target && !options.some((option) => option.value === target.trainerAccountId)) {
    options.unshift({ value: target.trainerAccountId, label: `${trainerName(target.trainerAccountId)} (sin acceso activo)` });
  }
  const noTrainers = options.length === 0;

  const submit = async () => {
    const result = validate(draft);
    setErrors(result.errors);
    if (!result.settings) return;
    setBusy(true);
    setFormError(null);
    try {
      await onSave(result.settings);
    } catch (error) {
      if (isAbort(error)) return;
      setFormError(saveError(error, target !== null));
    } finally { setBusy(false); }
  };

  const title = target ? 'Editar clase' : 'Nueva clase';
  return (
    <Modal open onClose={onClose} busy={busy} title={title}
      description={target ? `${longDay(businessDateOf(target.startsAt))} ${dayMonth(businessDateOf(target.startsAt))}, de ${businessClock(target.startsAt)} a ${businessClock(target.endsAt)}` : 'Programá una clase única en la agenda del gimnasio.'}
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="check" onClick={() => void submit()} loading={busy} disabled={noTrainers}>{busy ? 'Guardando…' : target ? 'Guardar cambios' : 'Programar clase'}</Button>
      </>}>
      <form className={styles.form} noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <Field label="Nombre" maxLength={120} value={draft.name} error={errors.name} placeholder="Funcional" onChange={(event) => set('name')(event.target.value)} />
        {noTrainers ? (
          <p className={styles.err} role="alert">Para programar una clase necesitás al menos un entrenador con acceso activo. <Link className="sx-link" to="/trainers">Invitá a tu equipo</Link>.</p>
        ) : (
          <Select label="Entrenador" options={[{ value: '', label: 'Elegí un entrenador' }, ...options]} value={draft.trainerAccountId}
            error={errors.trainerAccountId} onChange={(event) => set('trainerAccountId')(event.target.value)} />
        )}
        <div className={styles.row3}>
          <Field label="Fecha" type="date" value={draft.date} error={errors.date} onChange={(event) => set('date')(event.target.value)} />
          <Field label="Inicio" type="time" value={draft.start} error={errors.start} onChange={(event) => set('start')(event.target.value)} />
          <Field label="Fin" type="time" value={draft.end} error={errors.end} hint={draft.end && draft.end < draft.start ? 'Termina al día siguiente.' : undefined}
            onChange={(event) => set('end')(event.target.value)} />
        </div>
        <div className={styles.row2}>
          <Field label="Cupo" type="number" inputMode="numeric" min={1} max={10000} value={draft.capacity} error={errors.capacity}
            hint="Lugares que se pueden reservar." onChange={(event) => set('capacity')(event.target.value)} />
          <Field label="Sala (opcional)" maxLength={120} value={draft.room} error={errors.room} placeholder="Sala 1" onChange={(event) => set('room')(event.target.value)} />
        </div>
        {target && hasBookings ? <p className="sx-hint" style={{ margin: 0 }}>Con reservas u ofertas vigentes no se puede cambiar el horario ni bajar el cupo por debajo de los lugares tomados.</p> : null}
        {formError ? <p className={styles.err} role="alert">{formError}</p> : null}
      </form>
    </Modal>
  );
}

/** Confirmation before cancelling an occurrence; the API releases seats and closes the waitlist atomically. */
export function CancelClassModal({ target, busy, onCancel, onConfirm }: { target: StaffClass | null; busy: boolean; onCancel: () => void; onConfirm: () => void }) {
  const day = target ? businessDateOf(target.startsAt) : '';
  return (
    <Modal open={target !== null} onClose={onCancel} busy={busy}
      title={target ? `¿Cancelar ${target.name} del ${longDay(day).toLocaleLowerCase('es-AR')} ${dayMonth(day)} a las ${businessClock(target.startsAt)}?` : ''}
      footer={<>
        <Button variant="secondary" onClick={onCancel} disabled={busy}>Volver</Button>
        <Button variant="danger" onClick={onConfirm} loading={busy}>{busy ? 'Cancelando…' : 'Cancelar clase'}</Button>
      </>}>
      <ul className={styles.effects}>
        <li>Se liberan todas las reservas y se cierra la lista de espera, con sus ofertas.</li>
        <li>La clase queda en la agenda como cancelada, con su historial. No se puede volver a programar.</li>
        <li>No se envía ningún aviso automático a los alumnos.</li>
      </ul>
    </Modal>
  );
}
