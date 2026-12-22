import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { Link, Navigate, useBlocker, useNavigate, useParams } from 'react-router-dom';
import { Button, ConfirmDialog, EmptyState, Icon, Modal, Skeleton, useToast } from '@/components/ui';
import { useTabNavigation } from '@/components/ui/Tabs';
import { Action, Module } from '@/features/access-control/api';
import { RequirePermission } from '@/features/access-control/components/RequirePermission';
import { useCan } from '@/features/access-control/useCan';
import { fullName, useStudent } from '@/features/students/api';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { LIMITS, countLabel, dayTitle, routineEditorPath, useExerciseNameOptions, useSaveRoutine, useStudentRoutine, type Routine } from '../api';
import { ExerciseNameField } from '../components/ExerciseNameField';
import { RoutineView } from '../components/RoutineView';
import { cloneDay, cloneExercise, emptyDay, emptyExercise, fingerprint, rowDefaults, type DefaultField, toDraft, toPublish, type Draft, type DraftExercise, type DraftIssue, type FieldName } from '../draft';
import styles from './RoutineBuilder.module.css';


/**
 * Staff routine builder for one routine of a student: /students/:id/rutina/nueva creates (POST),
 * /students/:id/rutina/:routineId edits (GET/PUT /api/students/{id}/routines/{routineId}).
 */
function RoutineBuilderScreen() {
  const { id, routineId: routineParam } = useParams();
  const studentId = /^\d{1,10}$/.test(id ?? '') ? Number(id) : NaN;
  const creating = routineParam === 'nueva';
  const routineId = !creating && /^\d{1,10}$/.test(routineParam ?? '') ? Number(routineParam) : null;
  const student = useStudent(studentId);
  const routine = useStudentRoutine(studentId, routineId);
  const [generation, setGeneration] = useState(0);
  const name = student.data ? fullName(student.data) : '';
  usePageTitle(name ? `Rutina de ${name}` : 'Rutina');

  const notFound = !Number.isSafeInteger(studentId) || studentId <= 0 || (!creating && routineId === null) ||
    (routine.error instanceof ApiError && routine.error.status === 404);
  if (notFound) {
    return (
      <>
        <BackToStudent studentId={studentId} />
        <div className="sx-card">
          <EmptyState title="No encontramos esta rutina" art="search" action={<Link className="sx-btn sx-btn--primary" to="/students">Volver a Alumnos</Link>}>
            Puede que el enlace esté mal, que la hayan eliminado o que la ficha sea de otro gimnasio.
          </EmptyState>
        </div>
      </>
    );
  }
  if (!creating && routine.isError) {
    return (
      <>
        <BackToStudent studentId={studentId} />
        <div className="sx-card">
          <EmptyState title="No pudimos cargar la rutina" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => void routine.refetch()}>Probar de nuevo</Button>}>
            {errorMessage(routine.error)}
          </EmptyState>
        </div>
      </>
    );
  }
  if (!creating && routine.data === undefined) {
    return (
      <>
        <BackToStudent studentId={studentId} />
        <div className="sx-page-head"><div><Skeleton width={320} height={32} /><Skeleton width={220} height={12} style={{ marginTop: 12 }} /></div></div>
        <div className="sx-card" aria-busy="true"><div className={styles.skelStack}>
          <Skeleton width="100%" height={56} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} />
        </div></div>
      </>
    );
  }
  const data = creating ? null : routine.data ?? null;
  return (
    <RoutineEditor key={`${data?.id ?? 'new'}-${data?.revision ?? 'new'}-${generation}`} studentId={studentId} studentName={name} routine={data}
      onReload={async () => { await routine.refetch(); setGeneration((value) => value + 1); }} />
  );
}

const FIELD_LABEL: Record<FieldName, string> = { name: 'Ejercicio', sets: 'Series', target: 'Reps o tiempo', rest: 'Descanso', notes: 'Notas' };

function RoutineEditor({ studentId, studentName, routine, onReload }: {
  studentId: number; studentName: string; routine: Routine | null; onReload: () => Promise<void>;
}) {
  const toast = useToast();
  const navigate = useNavigate();
  const canEdit = useCan().can(Module.Routines, Action.Update);
  const publish = useSaveRoutine(studentId, routine?.id ?? null);
  const [createdId, setCreatedId] = useState<number | null>(null);
  const [nameTaken, setNameTaken] = useState(false);
  const [revision, setRevision] = useState<string | null>(routine?.revision ?? null);
  const [draft, setDraft] = useState<Draft>(() => toDraft(routine));
  const [baseline, setBaseline] = useState(() => fingerprint(toDraft(routine)));

  const [activeDay, setActiveDay] = useState(0);
  const [selected, setSelected] = useState<string | null>(null);
  const [issues, setIssues] = useState<DraftIssue[]>([]);
  const [conflict, setConflict] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [previewing, setPreviewing] = useState(false);
  const [dragging, setDragging] = useState<number | null>(null);
  const [dropAt, setDropAt] = useState<number | null>(null);
  const [armed, setArmed] = useState<string | null>(null);
  const gripRefs = useRef<Map<string, HTMLButtonElement>>(new Map());
  const nameRefs = useRef<Map<string, HTMLInputElement>>(new Map());
  const moveRefs = useRef<Map<string, HTMLButtonElement>>(new Map());
  const nameOptions = useExerciseNameOptions(studentId);
  const { setTabRef, onTabKeyDown } = useTabNavigation();

  const dirty = fingerprint(draft) !== baseline;
  const day = draft.days[Math.min(activeDay, draft.days.length - 1)]!;
  const dayIndex = draft.days.indexOf(day);
  const exerciseCount = draft.days.reduce((sum, item) => sum + item.exercises.length, 0);

  const blocker = useBlocker(({ currentLocation, nextLocation }) => dirty && !publish.isPending && currentLocation.pathname !== nextLocation.pathname);
  useEffect(() => {
    if (!dirty) return;
    const onBeforeUnload = (event: BeforeUnloadEvent) => { event.preventDefault(); };
    window.addEventListener('beforeunload', onBeforeUnload);
    return () => window.removeEventListener('beforeunload', onBeforeUnload);
  }, [dirty]);

  const update = (change: (current: Draft) => Draft) => { setDraft(change); setIssues([]); setSaveError(null); setNameTaken(false); };
  const updateDay = (index: number, change: (current: Draft['days'][number]) => Draft['days'][number]) =>
    update((current) => ({ ...current, days: current.days.map((item, i) => (i === index ? change(item) : item)) }));
  const updateRow = (rowKey: string, field: FieldName, value: string) =>
    updateDay(dayIndex, (current) => ({ ...current, exercises: current.exercises.map((row) => (row.key === rowKey ? { ...row, [field]: value } : row)) }));
  const moveRow = (from: number, to: number) => {
    if (to < 0 || to >= day.exercises.length || from === to) return;
    updateDay(dayIndex, (current) => {
      const exercises = [...current.exercises];
      const [row] = exercises.splice(from, 1);
      exercises.splice(to, 0, row!);
      return { ...current, exercises };
    });
  };
  /** Inserts a row after `afterIndex` (end by default) and moves focus to its name. */
  const insertRow = (row: DraftExercise, afterIndex = day.exercises.length - 1) => {
    if (day.exercises.length >= LIMITS.exercises) { toast({ tone: 'warning', title: `Cada día admite hasta ${LIMITS.exercises} ejercicios` }); return; }
    updateDay(dayIndex, (current) => {
      const exercises = [...current.exercises];
      exercises.splice(afterIndex + 1, 0, row);
      return { ...current, exercises };
    });
    setSelected(row.key);
    requestAnimationFrame(() => nameRefs.current.get(row.key)?.focus());
  };
  const addExercise = () => insertRow(emptyExercise());
  const duplicateExercise = (index: number) => insertRow(cloneExercise(day.exercises[index]!), index);
  /** Enter in an exercise name jumps to the next row's name, adding a row after the last one. */
  const onNameKey = (event: KeyboardEvent<HTMLInputElement>, index: number) => {
    if (event.key !== 'Enter' || event.nativeEvent.isComposing) return;
    event.preventDefault();
    const next = day.exercises[index + 1];
    if (next) nameRefs.current.get(next.key)?.focus();
    else if (day.exercises[index]!.name.trim()) addExercise();
  };
  /** Tab forward out of an empty sets/target/rest cell fills in the suggested value shown as placeholder. */
  const onDefaultKey = (event: KeyboardEvent<HTMLInputElement>, row: DraftExercise, field: DefaultField, suggestion: string) => {
    if (event.key === 'Tab' && !event.shiftKey && !row[field].trim()) updateRow(row.key, field, suggestion);
  };
  const addDay = () => {
    if (draft.days.length >= LIMITS.days) return;
    update((current) => ({ ...current, days: [...current.days, emptyDay()] }));
    setActiveDay(draft.days.length);
  };
  const duplicateDay = () => {
    if (draft.days.length >= LIMITS.days) return;
    const copy = cloneDay(day);
    update((current) => ({ ...current, days: [...current.days.slice(0, dayIndex + 1), copy, ...current.days.slice(dayIndex + 1)] }));
    setActiveDay(dayIndex + 1);
    toast({ tone: 'success', title: `Duplicamos el Día ${dayIndex + 1}`, description: `La copia es el Día ${dayIndex + 2}.` });
  };
  const removeDay = () => {
    if (draft.days.length <= 1) return;
    update((current) => ({ ...current, days: current.days.filter((_, i) => i !== dayIndex) }));
    setActiveDay(Math.max(0, dayIndex - 1));
  };

  const issueFor = (rowIndex: number, field: FieldName) => issues.find((issue) => issue.day === dayIndex && issue.row === rowIndex && issue.field === field);

  /** Validates and publishes; resolves true only when the server confirmed the new revision. */
  const save = async (): Promise<boolean> => {
    const result = toPublish(draft, revision);
    if ('issues' in result) {
      setIssues(result.issues);
      const first = result.issues[0]!;
      if (first.day >= 0) setActiveDay(first.day);
      return false;
    }
    setSaveError(null);
    try {
      const saved = await publish.mutateAsync(result.body);
      setRevision(saved.revision);
      setBaseline(fingerprint(draft));
      setConflict(false);
      if (!routine) setCreatedId(saved.id);
      toast({ tone: 'success', title: 'Rutina publicada', description: `${studentName || 'El alumno'} ya ve esta versión en su app.` });
      return true;
    } catch (error) {
      if (isAbort(error)) return false;
      if (error instanceof ApiError && error.code === 'routine-name-taken') setNameTaken(true);
      else if (error instanceof ApiError && error.status === 409) setConflict(true);
      else setSaveError(error instanceof ApiError && error.status === 400 ? 'No pudimos guardar la rutina. Revisá los datos de los ejercicios.' : errorMessage(error));
      return false;
    }
  };

  /** Moves a row one step with the visible arrow buttons; focus stays on the moved row's button (or its sibling at an edge). */
  const moveWithButton = (index: number, direction: 'up' | 'down', key: string) => {
    const to = direction === 'up' ? index - 1 : index + 1;
    moveRow(index, to);
    const atEdge = direction === 'up' ? to === 0 : to === day.exercises.length - 1;
    const target = atEdge ? (direction === 'up' ? 'down' : 'up') : direction;
    requestAnimationFrame(() => moveRefs.current.get(`${target}:${key}`)?.focus());
  };
  const moveRef = (id: string) => (node: HTMLButtonElement | null) => { if (node) moveRefs.current.set(id, node); else moveRefs.current.delete(id); };

  const onGripKey = (event: KeyboardEvent, index: number, key: string) => {
    if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') return;
    event.preventDefault();
    const to = event.key === 'ArrowUp' ? index - 1 : index + 1;
    moveRow(index, to);
    requestAnimationFrame(() => gripRefs.current.get(key)?.focus());
  };

  // After the first publication, continue on the created routine's own address once the saved state settled;
  // without permission to edit it, go back to the ficha's Rutina tab, where it already shows.
  useEffect(() => {
    if (createdId !== null && !dirty) navigate(canEdit ? routineEditorPath(studentId, createdId) : `/students/${studentId}?tab=rutina`, { replace: true });
  }, [canEdit, createdId, dirty, navigate, studentId]);

  const issueText = (issue: DraftIssue) => {
    if (issue.day < 0) return issue.message;
    const where = issue.row === null ? dayTitle(draft.days[issue.day] ?? { name: null }, issue.day) : `${dayTitle(draft.days[issue.day] ?? { name: null }, issue.day)}, ejercicio ${issue.row + 1} (${FIELD_LABEL[issue.field as FieldName]})`;
    return `${where}: ${issue.message}`;
  };

  return (
    <>
      <BackToStudent studentId={studentId} />
      <div className="sx-page-head">
        <div>
          <h1>{draft.name.trim() || (routine ? 'Rutina sin nombre' : 'Nueva rutina')}</h1>
          <p>{countLabel(draft.days.length, 'día', 'días')}, {countLabel(exerciseCount, 'ejercicio', 'ejercicios')}{studentName ? `, para ${studentName}` : ''}</p>
        </div>
        <div className="sx-actions">
          {dirty ? <span className={styles.saved} role="status"><Icon name="clock" />Cambios sin guardar</span>
            : revision ? <span className={`${styles.saved} ${styles.savedOk}`} role="status"><Icon name="check" />Guardada</span> : null}
          <Button icon="eye" onClick={() => setPreviewing(true)}>Vista del alumno</Button>
          <Button variant="primary" icon="checkBold" loading={publish.isPending} disabled={!dirty && revision !== null} onClick={() => void save()}>
            {publish.isPending ? 'Publicando…' : 'Publicar rutina'}
          </Button>
        </div>
      </div>

      {conflict ? (
        <div className={`sx-callout ${styles.conflict}`} role="alert">
          <Icon name="warning" />
          <span>Otro entrenador guardó cambios en esta rutina mientras la editabas. No pisamos su versión: cargala para seguir desde ahí. Tus cambios sin guardar se pierden.</span>
          <Button size="sm" icon="refresh" onClick={() => void onReload()}>Cargar la versión guardada</Button>
        </div>
      ) : null}
      {issues.length > 0 ? (
        <div className={`sx-callout ${styles.issues}`} role="alert">
          <Icon name="warning" />
          <span>Revisá estos datos antes de guardar:
            <ul>{issues.slice(0, 4).map((issue, index) => <li key={index}>{issueText(issue)}</li>)}</ul>
            {issues.length > 4 ? `Y ${issues.length - 4} más.` : null}
          </span>
        </div>
      ) : null}
      {saveError ? <p className={`sx-callout ${styles.issues}`} role="alert"><Icon name="warning" />{saveError}</p> : null}

      <div className={styles.layout}>
        <div className="sx-card">
          <div className={styles.days}>
            <div role="tablist" aria-label="Días de la rutina" className={styles.tablist}>
              {draft.days.map((item, index) => (
                <button key={item.key} ref={(node) => setTabRef(index, node)} type="button" role="tab" aria-selected={index === dayIndex}
                  tabIndex={index === dayIndex ? 0 : -1}
                  className={`${styles.day}${index === dayIndex ? ` ${styles.dayActive}` : ''}${issues.some((issue) => issue.day === index) ? ` ${styles.dayInvalid}` : ''}`}
                  onClick={() => setActiveDay(index)} onKeyDown={(event) => onTabKeyDown(event, index, draft.days.length, setActiveDay)}>
                  <span>Día {index + 1}</span>
                  <strong>{item.name.trim() || 'Sin nombre'}</strong>
                  <small>{countLabel(item.exercises.length, 'ejercicio', 'ejercicios')}</small>
                </button>
              ))}
            </div>
            {draft.days.length < LIMITS.days ? (
              <button type="button" className={`${styles.day} ${styles.add}`} onClick={addDay}><Icon name="plus" />Agregar día</button>
            ) : null}
          </div>

          <div className={styles.dayBar}>
            <div>
              <label className="sx-label" htmlFor={`day-name-${day.key}`}>Nombre del Día {dayIndex + 1}</label>
              <input id={`day-name-${day.key}`} className="sx-input" value={day.name} maxLength={LIMITS.name} placeholder="Por ejemplo: Pecho y tríceps"
                onChange={(event) => updateDay(dayIndex, (current) => ({ ...current, name: event.target.value }))} />
            </div>
            <div className={styles.dayActions}>
              {draft.days.length < LIMITS.days ? <Button size="sm" variant="ghost" icon="copy" onClick={duplicateDay}>Duplicar Día {dayIndex + 1}</Button> : null}
              {draft.days.length > 1 ? <Button size="sm" variant="ghost" icon="trash" onClick={removeDay}>Quitar Día {dayIndex + 1}</Button> : null}
            </div>
          </div>

          <div className="sx-table-scroll">
            <table className={`sx-table ${styles.rt}`}>
              <thead><tr>
                <th scope="col"><span className="visually-hidden">Mover</span></th><th scope="col">#</th><th scope="col">Ejercicio</th>
                <th scope="col" className={styles.c}>Series</th><th scope="col" className={styles.c}>Reps o tiempo</th><th scope="col" className={styles.c}>Descanso</th>
                <th scope="col">Notas</th><th scope="col"><span className="visually-hidden">Quitar</span></th>
              </tr></thead>
              <tbody>
                {day.exercises.map((row: DraftExercise, index) => {
                  const suggested = rowDefaults(day.exercises, index);
                  const cell = (field: FieldName, className: string | undefined, label: string, placeholder?: string) => (
                    <input className={`${styles.cell} ${className}`} value={row[field]} aria-label={label} placeholder={placeholder}
                      aria-invalid={issueFor(index, field) ? true : undefined} maxLength={field === 'notes' ? LIMITS.notes : field === 'name' ? LIMITS.name : 24}
                      onKeyDown={field === 'sets' || field === 'target' || field === 'rest' ? (event) => onDefaultKey(event, row, field, suggested[field]) : undefined}
                      onChange={(event) => updateRow(row.key, field, event.target.value)} />
                  );
                  const classes = [selected === row.key ? styles.selected : '', dragging === index ? styles.dragging : '', dropAt === index && dragging !== index ? styles.dropTarget : ''].filter(Boolean).join(' ');
                  return (
                    <tr key={row.key} className={classes || undefined} draggable={armed === row.key}
                      onFocus={() => setSelected(row.key)}
                      onDragStart={(event) => { setDragging(index); event.dataTransfer.effectAllowed = 'move'; event.dataTransfer.setData('text/plain', String(index)); }}
                      onDragOver={(event) => { if (dragging !== null) { event.preventDefault(); setDropAt(index); } }}
                      onDrop={(event) => { event.preventDefault(); if (dragging !== null) moveRow(dragging, index); setDragging(null); setDropAt(null); setArmed(null); }}
                      onDragEnd={() => { setDragging(null); setDropAt(null); setArmed(null); }}>
                      <td className={styles.grip}>
                        <button type="button" className={styles.gripBtn} ref={(node) => { if (node) gripRefs.current.set(row.key, node); else gripRefs.current.delete(row.key); }}
                          aria-label={`Mover ejercicio ${index + 1}. Usá las flechas arriba y abajo.`} onPointerDown={() => setArmed(row.key)} onPointerUp={() => setArmed(null)}
                          onKeyDown={(event) => onGripKey(event, index, row.key)}>
                          <Icon name="grip" />
                        </button>
                      </td>
                      <td className={styles.num0}>{index + 1}</td>
                      <td>
                        <ExerciseNameField value={row.name} options={nameOptions} label={`Ejercicio ${index + 1}`} className={`${styles.cell} ${styles.cellStrong}`}
                          invalid={Boolean(issueFor(index, 'name'))} maxLength={LIMITS.name} onChange={(value) => updateRow(row.key, 'name', value)}
                          onEnter={(event) => onNameKey(event, index)}
                          inputRef={(node) => { if (node) nameRefs.current.set(row.key, node); else nameRefs.current.delete(row.key); }} />
                      </td>
                      <td>{cell('sets', `${styles.cellC}`, `Series del ejercicio ${index + 1}`, suggested.sets)}</td>
                      <td>{cell('target', `${styles.cellC}`, `Repeticiones o tiempo del ejercicio ${index + 1}`, suggested.target)}</td>
                      <td>{cell('rest', `${styles.cellC}`, `Descanso del ejercicio ${index + 1}`, suggested.rest)}</td>
                      <td>{cell('notes', styles.cellNote, `Notas del ejercicio ${index + 1}`, 'Agregar nota')}</td>
                      <td className={styles.act}>
                        <Button variant="ghost" iconOnly icon="arrowUp" aria-label={`Subir ejercicio ${index + 1}`} title="Subir" disabled={index === 0}
                          ref={moveRef(`up:${row.key}`)} onClick={() => moveWithButton(index, 'up', row.key)} />
                        <Button variant="ghost" iconOnly icon="arrowDown" aria-label={`Bajar ejercicio ${index + 1}`} title="Bajar" disabled={index === day.exercises.length - 1}
                          ref={moveRef(`down:${row.key}`)} onClick={() => moveWithButton(index, 'down', row.key)} />
                        <Button variant="ghost" iconOnly icon="copy" aria-label={`Duplicar ejercicio ${index + 1}`} title="Duplicar" disabled={day.exercises.length >= LIMITS.exercises}
                          onClick={() => duplicateExercise(index)} />
                        <Button variant="ghost" iconOnly icon="trash" aria-label={`Quitar ejercicio ${index + 1}`} disabled={day.exercises.length <= 1}
                          onClick={() => updateDay(dayIndex, (current) => ({ ...current, exercises: current.exercises.filter((item) => item.key !== row.key) }))} />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
          <div className={`sx-card-foot ${styles.addrow}`}>
            <Button size="sm" icon="plus" onClick={() => addExercise()} disabled={day.exercises.length >= LIMITS.exercises}>Agregar ejercicio</Button>
            <span className="sx-meta">Arrastrá desde <Icon name="grip" /> o usá las flechas para reordenar. Con Tab completás series, reps y descanso sugeridos; con Enter pasás al siguiente ejercicio.</span>
          </div>
          <div className={styles.instr}>
            <div>
              <label className="sx-label" htmlFor="routine-name">Nombre de la rutina</label>
              <input id="routine-name" className="sx-input" value={draft.name} maxLength={LIMITS.routineName} placeholder="Por ejemplo: Fuerza – Día A" required
                aria-invalid={nameTaken || issues.some((issue) => issue.field === 'routineName') || undefined} aria-describedby={nameTaken ? 'routine-name-taken' : undefined}
                onChange={(event) => update((current) => ({ ...current, name: event.target.value }))} />
              {nameTaken ? <p className="sx-error-text" id="routine-name-taken">Este alumno ya tiene otra rutina con ese nombre. Elegí uno distinto.</p> : null}
            </div>
            <div>
              <label className="sx-label" htmlFor="routine-review-on">Fecha de revisión (opcional)</label>
              <input id="routine-review-on" className="sx-input" type="date" value={draft.reviewOn ?? ''}
                onChange={(event) => update((current) => ({ ...current, reviewOn: event.target.value }))} />
              <p className="sx-meta">La rutina seguirá disponible hasta que publique una actualización.</p>
            </div>
            <div>
              <label className="sx-label" htmlFor="routine-instructions">Indicaciones generales</label>
              <textarea id="routine-instructions" className="sx-input" rows={2} value={draft.instructions} maxLength={LIMITS.instructions}
                placeholder="Por ejemplo: entrada en calor de 10 minutos en bici."
                onChange={(event) => update((current) => ({ ...current, instructions: event.target.value }))} />
            </div>
          </div>
        </div>
      </div>

      {previewing ? (
        <Modal open onClose={() => setPreviewing(false)} title="Vista del alumno" className={styles.preview}
          description={dirty ? 'Así la va a ver cuando publiques los cambios.' : 'Así la ve el alumno en su app.'}>
          <RoutineView routine={{ instructions: draft.instructions.trim() || null, days: draft.days.map((item) => ({
            name: item.name.trim() || null, instructions: item.instructions.trim() || null,
            exercises: item.exercises.filter((row) => row.name.trim()).map((row) => {
              const preview = toPublish({ name: 'Vista previa', instructions: '', days: [{ ...item, exercises: [row] }] }, null);
              const exercise = 'body' in preview ? preview.body.days[0]!.exercises[0]! : null;
              return exercise ?? { name: row.name.trim(), sets: Number(row.sets) || 0, repetitions: null, durationSeconds: null, restSeconds: null, notes: row.notes.trim() || null };
            }),
          })) }} initialDay={dayIndex} />
        </Modal>
      ) : null}

      <ConfirmDialog open={blocker.state === 'blocked'} onDismiss={() => blocker.reset?.()} busy={publish.isPending} title="¿Salir sin publicar la rutina?"
        cancelLabel="Descartar cambios" onCancel={() => blocker.proceed?.()} confirmIcon="checkBold" confirmLabel="Publicar y salir" busyLabel="Publicando…"
        onConfirm={() => void (async () => {
          const ok = await save();
          if (ok) blocker.proceed?.(); else blocker.reset?.();
        })()}
        effects={[<>Tenés cambios en la rutina de {studentName || 'este alumno'} que todavía no publicaste.</>,
          'Si descartás, el alumno sigue viendo la última versión publicada.']} />
    </>
  );
}

/** Builder route: a new routine needs Routines:Create and an existing one Routines:Update. */
export function RoutineBuilderRoute() {
  const { routineId } = useParams();
  return (
    <RequirePermission module={Module.Routines} action={routineId === 'nueva' ? Action.Create : Action.Update}>
      <RoutineBuilderScreen />
    </RequirePermission>
  );
}

/** Legacy /students/:id/rutina address: the routines now live in the ficha's Rutina tab. */
export function RoutineTabRedirect() {
  const { id } = useParams();
  return <Navigate to={`/students/${id ?? ''}?tab=rutina`} replace />;
}

/** «Regresar» link back to the student's Rutina tab, styled like the student record's back button. */
function BackToStudent({ studentId }: { studentId: number }) {
  return (
    <Link to={`/students/${studentId}?tab=rutina`} className={`sx-btn sx-btn--ghost sx-btn--sm ${styles.back}`}>
      <Icon name="chevronLeft" />Regresar
    </Link>
  );
}
