import { useState, type FormEvent } from 'react';
import { Button, Modal } from '@/components/ui';
import type { RoutineAiBrief } from '../api';

const EQUIPMENT = [
  ['bodyweight', 'Peso corporal'], ['dumbbells', 'Mancuernas'], ['barbell', 'Barra'],
  ['machines', 'Máquinas'], ['bands', 'Bandas'], ['cardio', 'Equipos de cardio'],
] as const;
const RESTRICTIONS = [
  ['no-jumping', 'Evitar saltos'], ['no-overhead', 'Evitar movimientos sobre la cabeza'],
  ['low-impact', 'Bajo impacto'], ['limited-knee-flexion', 'Limitar la flexión de rodilla'],
] as const;

/** Collects only non-identifying training parameters for a reviewable draft. */
export function RoutineAiBriefModal({ open, busy, error, onClose, onGenerate }: {
  open: boolean; busy: boolean; error: string | null; onClose: () => void;
  onGenerate: (brief: RoutineAiBrief, localInstructions: string) => void;
}) {
  const [goal, setGoal] = useState('strength');
  const [level, setLevel] = useState('beginner');
  const [daysPerWeek, setDaysPerWeek] = useState(3);
  const [minutesPerSession, setMinutesPerSession] = useState(45);
  const [equipment, setEquipment] = useState<string[]>(['bodyweight']);
  const [restrictions, setRestrictions] = useState<string[]>([]);
  const [localInstructions, setLocalInstructions] = useState('');
  const toggle = (values: string[], set: (items: string[]) => void, value: string) =>
    set(values.includes(value) ? values.filter(item => item !== value) : [...values, value]);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    onGenerate({ goal, level, daysPerWeek, minutesPerSession, equipment, restrictions }, localInstructions.trim());
  };

  return <Modal open={open} title="Generar borrador con IA" onClose={onClose} busy={busy}
    description="Completá los datos de entrenamiento. El borrador no se publica hasta que lo revises y elijas Publicar rutina."
    footer={<><Button disabled={busy} onClick={onClose}>Cancelar</Button>
      <Button variant="primary" type="submit" form="routine-ai-brief" loading={busy}>{busy ? 'Generando borrador…' : 'Generar borrador'}</Button></>}>
    <form id="routine-ai-brief" onSubmit={submit} className="sx-form-stack">
      <div className="sx-form-field">
        <label className="sx-label" htmlFor="routine-ai-goal">Objetivo</label>
        <select id="routine-ai-goal" className="sx-input" value={goal} onChange={event => setGoal(event.target.value)}>
          <option value="strength">Fuerza</option><option value="hypertrophy">Hipertrofia</option>
          <option value="fat-loss">Pérdida de grasa</option><option value="endurance">Resistencia</option>
          <option value="general-health">Salud general</option>
        </select>
      </div>
      <div className="sx-form-field">
        <label className="sx-label" htmlFor="routine-ai-level">Nivel</label>
        <select id="routine-ai-level" className="sx-input" value={level} onChange={event => setLevel(event.target.value)}>
          <option value="beginner">Principiante</option><option value="intermediate">Intermedio</option><option value="advanced">Avanzado</option>
        </select>
      </div>
      <div className="sx-form-field">
        <label className="sx-label" htmlFor="routine-ai-days">Días por semana</label>
        <input id="routine-ai-days" className="sx-input" type="number" min={1} max={7} required value={daysPerWeek}
          onChange={event => setDaysPerWeek(Number(event.target.value))} />
      </div>
      <div className="sx-form-field">
        <label className="sx-label" htmlFor="routine-ai-minutes">Minutos por sesión</label>
        <input id="routine-ai-minutes" className="sx-input" type="number" min={15} max={180} required value={minutesPerSession}
          onChange={event => setMinutesPerSession(Number(event.target.value))} />
      </div>
      <fieldset className="sx-form-options"><legend className="sx-label">Equipamiento disponible</legend>
        {EQUIPMENT.map(([value, label]) => <label key={value} className="sx-choice"><input className="sx-cb" type="checkbox" checked={equipment.includes(value)}
          onChange={() => toggle(equipment, setEquipment, value)} /> {label}</label>)}
      </fieldset>
      <fieldset className="sx-form-options"><legend className="sx-label">Restricciones funcionales</legend>
        {RESTRICTIONS.map(([value, label]) => <label key={value} className="sx-choice"><input className="sx-cb" type="checkbox" checked={restrictions.includes(value)}
          onChange={() => toggle(restrictions, setRestrictions, value)} /> {label}</label>)}
      </fieldset>
      <div className="sx-form-field">
        <label className="sx-label" htmlFor="routine-ai-local-instructions">Indicaciones adicionales para la revisión</label>
        <textarea id="routine-ai-local-instructions" className="sx-input" rows={2} maxLength={1000}
          value={localInstructions} onChange={event => setLocalInstructions(event.target.value)} />
        <p className="sx-meta">Estas indicaciones quedan en tu editor y no se envían al generador. No ingreses datos personales ni diagnósticos.</p>
      </div>
      {error ? <p role="alert" className="sx-error-text">{error}</p> : null}
    </form>
  </Modal>;
}
