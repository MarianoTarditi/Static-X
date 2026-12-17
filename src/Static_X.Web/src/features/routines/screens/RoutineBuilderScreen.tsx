import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { Link, useBlocker, useParams } from 'react-router-dom';
import { Breadcrumbs, Button, EmptyState, Icon, Modal, SearchField, Segmented, Skeleton, useToast } from '@/components/ui';
import { useTabNavigation } from '@/components/ui/Tabs';
import { fullName, useStudent } from '@/features/students/api';
import { CATEGORY_LABEL, useVideos, type LibraryVideo, type VideoCategory } from '@/features/videos/api';
import { VideoPlayerModal } from '@/features/videos/components/VideoModals';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { usePageTitle } from '@/lib/usePageTitle';
import { LIMITS, countLabel, dayTitle, useDiscardRoutineSuggestion, useGenerateRoutineSuggestion, usePublishRoutine, useStudentRoutine, type Routine, type RoutineAiBrief, type RoutineSuggestion } from '../api';
import { RoutineAiBriefModal } from '../components/RoutineAiBriefModal';
import { RoutineView } from '../components/RoutineView';
import { emptyDay, emptyExercise, fingerprint, toDraft, toPublish, type Draft, type DraftExercise, type DraftIssue, type FieldName } from '../draft';
import styles from './RoutineBuilder.module.css';

/** Trainer routine builder for one student (/students/:id/rutina): GET/PUT /api/students/{id}/routine. */
export function RoutineBuilderScreen() {
  const { id } = useParams();
  const studentId = /^\d{1,10}$/.test(id ?? '') ? Number(id) : NaN;
  const student = useStudent(studentId);
  const routine = useStudentRoutine(studentId);
  const [generation, setGeneration] = useState(0);
  const name = student.data ? fullName(student.data) : '';
  usePageTitle(name ? `Rutina de ${name}` : 'Rutina');

  const crumbs = [{ label: 'Alumnos', to: '/students' }, { label: name || 'Alumno', to: `/students/${studentId}?tab=rutina` }, { label: 'Rutina' }];
  const notFound = !Number.isSafeInteger(studentId) || studentId <= 0 || (routine.error instanceof ApiError && routine.error.status === 404);
  if (notFound) {
    return (
      <>
        <Breadcrumbs items={[{ label: 'Alumnos', to: '/students' }, { label: 'Rutina no encontrada' }]} />
        <div className="sx-card">
          <EmptyState title="No encontramos a este alumno" art="search" action={<Link className="sx-btn sx-btn--primary" to="/students">Volver a Alumnos</Link>}>
            Puede que el enlace esté mal o que la ficha sea de otro gimnasio.
          </EmptyState>
        </div>
      </>
    );
  }
  if (routine.isError) {
    return (
      <>
        <Breadcrumbs items={crumbs} />
        <div className="sx-card">
          <EmptyState title="No pudimos cargar la rutina" art="error" role="alert"
            action={<Button icon="refresh" onClick={() => void routine.refetch()}>Probar de nuevo</Button>}>
            {errorMessage(routine.error)}
          </EmptyState>
        </div>
      </>
    );
  }
  if (routine.data === undefined) {
    return (
      <>
        <Breadcrumbs items={crumbs} />
        <div className="sx-page-head"><div><Skeleton width={320} height={32} /><Skeleton width={220} height={12} style={{ marginTop: 12 }} /></div></div>
        <div className="sx-card" aria-busy="true"><div className={styles.skelStack}>
          <Skeleton width="100%" height={56} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} /><Skeleton width="100%" height={40} />
        </div></div>
      </>
    );
  }
  return (
    <RoutineEditor key={`${routine.data?.revision ?? 'new'}-${generation}`} studentId={studentId} studentName={name} crumbs={crumbs} routine={routine.data}
      onReload={async () => { await routine.refetch(); setGeneration((value) => value + 1); }} />
  );
}

const FIELD_LABEL: Record<FieldName, string> = { name: 'Ejercicio', sets: 'Series', target: 'Reps o tiempo', rest: 'Descanso', notes: 'Notas' };

function RoutineEditor({ studentId, studentName, crumbs, routine, onReload }: {
  studentId: number; studentName: string; crumbs: Array<{ label: string; to?: string }>; routine: Routine | null; onReload: () => Promise<void>;
}) {
  const toast = useToast();
  const publish = usePublishRoutine(studentId);
  const generate = useGenerateRoutineSuggestion(studentId);
  const discard = useDiscardRoutineSuggestion(studentId);
  const [briefOpen, setBriefOpen] = useState(false);
  const [generationError, setGenerationError] = useState<string | null>(null);
  const [pendingSuggestion, setPendingSuggestion] = useState<RoutineSuggestion | null>(null);
  const [aiSuggestionId, setAiSuggestionId] = useState<string | null>(null);
  const [suggestionNotice, setSuggestionNotice] = useState<string | null>(null);
  const [revision, setRevision] = useState<string | null>(routine?.revision ?? null);
  const [draft, setDraft] = useState<Draft>(() => toDraft(routine));
  const [baseline, setBaseline] = useState(() => fingerprint(toDraft(routine)));
  const [started, setStarted] = useState(routine !== null);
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
  const { setTabRef, onTabKeyDown } = useTabNavigation();

  const dirty = started && (fingerprint(draft) !== baseline || aiSuggestionId !== null);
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

  const update = (change: (current: Draft) => Draft) => { setDraft(change); setIssues([]); setSaveError(null); };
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
  const addExercise = (exerciseName = '', videoId?: string) => {
    if (day.exercises.length >= LIMITS.exercises) { toast({ tone: 'warning', title: `Cada día admite hasta ${LIMITS.exercises} ejercicios` }); return; }
    const row = { ...emptyExercise(exerciseName), videoId };
    updateDay(dayIndex, (current) => ({ ...current, exercises: [...current.exercises, row] }));
    setSelected(row.key);
    if (exerciseName) toast({ tone: 'info', title: 'Ejercicio agregado', description: `${exerciseName} quedó al final de ${dayTitle(day, dayIndex)}. Completá series y repeticiones.` });
  };
  const addDay = () => {
    if (draft.days.length >= LIMITS.days) return;
    update((current) => ({ ...current, days: [...current.days, emptyDay()] }));
    setActiveDay(draft.days.length);
  };
  const removeDay = () => {
    if (draft.days.length <= 1) return;
    update((current) => ({ ...current, days: current.days.filter((_, i) => i !== dayIndex) }));
    setActiveDay(Math.max(0, dayIndex - 1));
  };

  const issueFor = (rowIndex: number, field: FieldName) => issues.find((issue) => issue.day === dayIndex && issue.row === rowIndex && issue.field === field);

  const acceptSuggestion = (suggestion: RoutineSuggestion) => {
    setDraft(toDraft(suggestion.draft));
    setAiSuggestionId(suggestion.id);
    setSuggestionNotice(suggestion.notice);
    setStarted(true);
    setActiveDay(0);
    setIssues([]);
    setSaveError(null);
    setPendingSuggestion(null);
  };
  const requestSuggestion = async (brief: RoutineAiBrief, localInstructions: string) => {
    setGenerationError(null);
    try {
      if (aiSuggestionId) await discard.mutateAsync(aiSuggestionId);
      setAiSuggestionId(null);
      setSuggestionNotice(null);
      const generatedSuggestion = await generate.mutateAsync(brief);
      const suggestion = localInstructions ? { ...generatedSuggestion, draft: {
        ...generatedSuggestion.draft,
        instructions: [generatedSuggestion.draft.instructions?.slice(0, LIMITS.instructions - localInstructions.length - 2), localInstructions]
          .filter(Boolean).join('\n\n'),
      } } : generatedSuggestion;
      setBriefOpen(false);
      if (dirty) setPendingSuggestion(suggestion);
      else acceptSuggestion(suggestion);
    } catch (error) {
      if (!isAbort(error)) setGenerationError(errorMessage(error));
    }
  };
  const discardSuggestion = async () => {
    if (!aiSuggestionId) return;
    try {
      await discard.mutateAsync(aiSuggestionId);
      setDraft(toDraft(routine));
      setBaseline(fingerprint(toDraft(routine)));
      setAiSuggestionId(null);
      setSuggestionNotice(null);
      setSaveError(null);
      toast({ tone: 'info', title: 'Borrador descartado' });
    } catch (error) {
      if (!isAbort(error)) setSaveError(errorMessage(error));
    }
  };
  const rejectPendingSuggestion = async () => {
    if (!pendingSuggestion) return;
    try {
      await discard.mutateAsync(pendingSuggestion.id);
      setPendingSuggestion(null);
    } catch (error) {
      if (!isAbort(error)) setGenerationError(errorMessage(error));
    }
  };
  const suggestionDialogs = <>
    <RoutineAiBriefModal open={briefOpen} busy={generate.isPending || discard.isPending} error={generationError}
      onClose={() => setBriefOpen(false)} onGenerate={(brief, localInstructions) => void requestSuggestion(brief, localInstructions)} />
    <Modal open={pendingSuggestion !== null} busy={discard.isPending} title="¿Reemplazar los cambios sin guardar?"
      onClose={() => void rejectPendingSuggestion()} footer={<>
        <Button disabled={discard.isPending} onClick={() => void rejectPendingSuggestion()}>Conservar mis cambios</Button>
        <Button variant="primary" disabled={discard.isPending} onClick={() => pendingSuggestion && acceptSuggestion(pendingSuggestion)}>Cargar borrador</Button>
      </>}>
      <p>Si cargás el borrador generado, vas a perder los cambios que todavía no guardaste.</p>
      {generationError ? <p role="alert">{generationError}</p> : null}
    </Modal>
  </>;

  /** Validates and publishes; resolves true only when the server confirmed the new revision. */
  const save = async (): Promise<boolean> => {
    const result = toPublish(draft, revision, aiSuggestionId ?? undefined);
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
      setAiSuggestionId(null);
      setSuggestionNotice(null);
      setConflict(false);
      toast({ tone: 'success', title: 'Rutina publicada', description: `${studentName || 'El alumno'} ya ve esta versión en su app.` });
      return true;
    } catch (error) {
      if (isAbort(error)) return false;
      if (error instanceof ApiError && error.status === 409 && error.code !== 'routine-ai-suggestion-closed') setConflict(true);
      else setSaveError(error instanceof ApiError && error.status === 400 ? 'No se pudo guardar la rutina. Revisá los datos de los ejercicios y que los videos sigan disponibles.' : errorMessage(error));
      return false;
    }
  };

  const onGripKey = (event: KeyboardEvent, index: number, key: string) => {
    if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') return;
    event.preventDefault();
    const to = event.key === 'ArrowUp' ? index - 1 : index + 1;
    moveRow(index, to);
    requestAnimationFrame(() => gripRefs.current.get(key)?.focus());
  };

  if (!started) {
    return (
      <>
        <Breadcrumbs items={crumbs} />
        <div className="sx-page-head"><div><h1>Rutina</h1><p>{studentName ? `${studentName} todavía no tiene una rutina.` : 'Este alumno todavía no tiene una rutina.'}</p></div></div>
        <div className="sx-card">
          <EmptyState title="Todavía no tiene rutina" action={<div className="sx-actions">
            <Button onClick={() => setBriefOpen(true)}>Generar borrador con IA</Button>
            <Button variant="primary" icon="plus" onClick={() => setStarted(true)}>Armar rutina</Button>
          </div>}>
            Armá los días con sus ejercicios. El alumno la ve en su app cuando la publiques.
          </EmptyState>
        </div>
        {suggestionDialogs}
      </>
    );
  }

  const issueText = (issue: DraftIssue) => {
    if (issue.day < 0) return issue.message;
    const where = issue.row === null ? dayTitle(draft.days[issue.day] ?? { name: null }, issue.day) : `${dayTitle(draft.days[issue.day] ?? { name: null }, issue.day)}, ejercicio ${issue.row + 1} (${FIELD_LABEL[issue.field as FieldName]})`;
    return `${where}: ${issue.message}`;
  };

  return (
    <>
      <Breadcrumbs items={crumbs} />
      <div className="sx-page-head">
        <div>
          <h1>{draft.title.trim() || 'Rutina sin título'}</h1>
          <p>{countLabel(draft.days.length, 'día', 'días')}, {countLabel(exerciseCount, 'ejercicio', 'ejercicios')}{studentName ? `, para ${studentName}` : ''}</p>
        </div>
        <div className="sx-actions">
          {dirty ? <span className={styles.saved} role="status"><Icon name="clock" />Cambios sin guardar</span>
            : revision ? <span className={`${styles.saved} ${styles.savedOk}`} role="status"><Icon name="check" />Guardada</span> : null}
          <Button icon="eye" onClick={() => setPreviewing(true)}>Vista del alumno</Button>
          <Button disabled={generate.isPending || publish.isPending} onClick={() => setBriefOpen(true)}>Generar borrador con IA</Button>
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
      {suggestionNotice ? <div className="sx-callout" role="status">{suggestionNotice} <Button size="sm" loading={discard.isPending} onClick={() => void discardSuggestion()}>Descartar borrador</Button></div> : null}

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
            {draft.days.length > 1 ? <Button size="sm" variant="ghost" icon="trash" onClick={removeDay}>Quitar Día {dayIndex + 1}</Button> : null}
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
                  const cell = (field: FieldName, className: string | undefined, label: string, placeholder?: string) => (
                    <input className={`${styles.cell} ${className}`} value={row[field]} aria-label={label} placeholder={placeholder}
                      aria-invalid={issueFor(index, field) ? true : undefined} maxLength={field === 'notes' ? LIMITS.notes : field === 'name' ? LIMITS.name : 24}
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
                      <td>{cell('name', styles.cellStrong, `Ejercicio ${index + 1}`, 'Nombre del ejercicio')}
                        {row.videoId ? <Button size="sm" variant="ghost" onClick={() => updateDay(dayIndex, current => ({
                          ...current, exercises: current.exercises.map(item => item.key === row.key ? { ...item, videoId: undefined } : item),
                        }))}>Quitar video</Button> : null}
                      </td>
                      <td>{cell('sets', `${styles.cellC}`, `Series del ejercicio ${index + 1}`, '3')}</td>
                      <td>{cell('target', `${styles.cellC}`, `Repeticiones o tiempo del ejercicio ${index + 1}`, '10 reps')}</td>
                      <td>{cell('rest', `${styles.cellC}`, `Descanso del ejercicio ${index + 1}`, '60 s')}</td>
                      <td>{cell('notes', styles.cellNote, `Notas del ejercicio ${index + 1}`, 'Agregar nota')}</td>
                      <td className={styles.act}>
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
            <span className="sx-meta">Arrastrá desde <Icon name="grip" /> para reordenar</span>
          </div>
          <div className={styles.instr}>
            <div>
              <label className="sx-label" htmlFor="routine-title">Título de la rutina</label>
              <input id="routine-title" className="sx-input" value={draft.title} maxLength={LIMITS.title} placeholder="Por ejemplo: Hipertrofia, bloque 2"
                aria-invalid={issues.some((issue) => issue.field === 'title') || undefined} onChange={(event) => update((current) => ({ ...current, title: event.target.value }))} />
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

        <LibraryPanel onAdd={(video) => addExercise(video.title, video.category === 'exercise' ? video.id : undefined)}
          onLink={day.exercises.some(row => row.key === selected) ? (video) => updateDay(dayIndex, current => ({
            ...current, exercises: current.exercises.map(row => row.key === selected ? { ...row, videoId: video.id } : row),
          })) : undefined} />
      </div>

      {previewing ? (
        <Modal open onClose={() => setPreviewing(false)} title="Vista del alumno" className={styles.preview}
          description={dirty ? 'Así la va a ver cuando publiques los cambios.' : 'Así la ve el alumno en su app.'}>
          <RoutineView routine={{ instructions: draft.instructions.trim() || null, days: draft.days.map((item) => ({
            name: item.name.trim() || null, instructions: item.instructions.trim() || null,
            exercises: item.exercises.filter((row) => row.name.trim()).map((row) => {
              const preview = toPublish({ title: '', instructions: '', days: [{ ...item, exercises: [row] }] }, null);
              const exercise = 'body' in preview ? preview.body.days[0]!.exercises[0]! : null;
              return exercise ?? { name: row.name.trim(), sets: Number(row.sets) || 0, repetitions: null, durationSeconds: null, restSeconds: null, notes: row.notes.trim() || null };
            }),
          })) }} initialDay={dayIndex} />
        </Modal>
      ) : null}

      {suggestionDialogs}

      <Modal open={blocker.state === 'blocked'} onClose={() => blocker.reset?.()} busy={publish.isPending} title="¿Salir sin publicar la rutina?"
        footer={<>
          <Button variant="secondary" disabled={publish.isPending} onClick={() => blocker.proceed?.()}>Descartar cambios</Button>
          <Button variant="primary" icon="checkBold" loading={publish.isPending} onClick={() => void (async () => {
            const ok = await save();
            if (ok) blocker.proceed?.(); else blocker.reset?.();
          })()}>{publish.isPending ? 'Publicando…' : 'Publicar y salir'}</Button>
        </>}>
        <ul className={styles.issues} style={{ margin: 0, paddingLeft: 20 }}>
          <li>Tenés cambios en la rutina de {studentName || 'este alumno'} que todavía no publicaste.</li>
          <li>Si descartás, el alumno sigue viendo la última versión publicada.</li>
        </ul>
      </Modal>
    </>
  );
}

/** Previews gym videos and adds exercises with optional demonstrations. */
function LibraryPanel({ onAdd, onLink }: { onAdd: (video: LibraryVideo) => void; onLink?: (video: LibraryVideo) => void }) {
  const videos = useVideos();
  const [filter, setFilter] = useState<'all' | VideoCategory>('all');
  const [search, setSearch] = useState('');
  const [playing, setPlaying] = useState<LibraryVideo | null>(null);
  const tones = [styles.t0, styles.t1, styles.t2];
  const visible = useMemo(() => {
    const query = search.trim().toLocaleLowerCase('es-AR');
    return (videos.data ?? []).filter((video) => (filter === 'all' || video.category === filter) && (!query || video.title.toLocaleLowerCase('es-AR').includes(query)));
  }, [videos.data, filter, search]);
  return (
    <aside className="sx-card" aria-label="Biblioteca de videos">
      <div className="sx-card-head"><div><h3>Biblioteca de videos</h3><p>Agregá un ejercicio con su video de demostración.</p></div></div>
      <div className={styles.libSearch}><SearchField label="Buscar video" placeholder="Buscar video" value={search} onChange={(event) => setSearch(event.target.value)} maxLength={200} /></div>
      <div className={styles.libSeg}>
        <Segmented label="Categoría de video" value={filter} onChange={setFilter}
          options={[{ value: 'all', label: 'Todos' }, { value: 'exercise', label: 'Ejercicio' }, { value: 'informational', label: 'Informativo' }]} />
      </div>
      {videos.isError ? (
        <p className={styles.libNote} role="alert">No pudimos cargar la biblioteca. <button type="button" className="sx-link" style={{ border: 0, background: 'none', padding: 0, font: 'inherit', cursor: 'pointer' }} onClick={() => void videos.refetch()}>Probar de nuevo</button></p>
      ) : !videos.data ? (
        <div className={styles.skelStack} aria-hidden="true"><Skeleton width="100%" height={48} /><Skeleton width="100%" height={48} /><Skeleton width="100%" height={48} /></div>
      ) : visible.length === 0 ? (
        <p className={styles.libNote}>{videos.data.length === 0 ? <>Todavía no hay videos. <Link className="sx-link" to="/videos">Subí el primero</Link>.</> : 'No hay videos con ese filtro.'}</p>
      ) : (
        <ul className={styles.lib}>
          {visible.map((video, index) => (
            <li key={video.id}>
              <button type="button" className={`${styles.thumb} ${tones[index % 3]}`} aria-label={`Ver ${video.title}`} onClick={() => setPlaying(video)}><Icon name="play" /></button>
              <span className={styles.lt}><strong>{video.title}</strong><small>{CATEGORY_LABEL[video.category]}</small></span>
              <Button variant="ghost" iconOnly icon="plus" aria-label={`Agregar ${video.title}`} onClick={() => onAdd(video)} />
              {onLink && video.category === 'exercise' ? <Button size="sm" variant="ghost"
                aria-label={`Vincular ${video.title} al ejercicio seleccionado`} onClick={() => onLink(video)}>Vincular</Button> : null}
            </li>
          ))}
        </ul>
      )}
      {playing ? <VideoPlayerModal video={playing} onClose={() => setPlaying(null)} /> : null}
    </aside>
  );
}
