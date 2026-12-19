import { useState } from 'react';
import { useToast } from '@/components/ui';
import { errorMessage, isAbort } from '@/lib/http';
import { displayEmail, fullName, useStudentMutations, type Student, type StudentInput } from './api';

/** Shared container logic for create/edit, ficha deactivate/reactivate and student unenroll/reactivate with toasts and undo. */
export function useStudentActions() {
  const toast = useToast();
  const { create, update, deactivate, reactivate, unenroll } = useStudentMutations();
  const [editing, setEditing] = useState<Student | null>(null);
  const [creating, setCreating] = useState(false);
  const [deactivating, setDeactivating] = useState<Student | null>(null);
  const [restoring, setRestoring] = useState<Student | null>(null);
  const [unenrolling, setUnenrolling] = useState<Student | null>(null);
  const [unenrollError, setUnenrollError] = useState<string | null>(null);
  // Confirmation failures stay inline in the open dialog (retry or cancel), never close it behind a toast.
  const [deactivateError, setDeactivateError] = useState<string | null>(null);
  const [restoreError, setRestoreError] = useState<string | null>(null);

  const doReactivate = async (student: Student) => {
    try {
      await reactivate.mutateAsync(student.id);
      toast({ tone: 'success', title: 'Ficha reactivada', description: `${fullName(student)} vuelve a estar en Activas.` });
    } catch (error) {
      if (!isAbort(error)) toast({ tone: 'danger', title: 'No pudimos reactivar la ficha', description: errorMessage(error) });
    }
  };

  const confirmDeactivate = async () => {
    if (!deactivating) return;
    const student = deactivating;
    setDeactivateError(null);
    try {
      await deactivate.mutateAsync(student.id);
      setDeactivating(null);
      toast({
        tone: 'success', title: 'Ficha desactivada', description: `${fullName(student)} pasó a Inactivas.`,
        action: { label: 'Deshacer', onAction: () => void doReactivate(student) },
      });
    } catch (error) {
      if (isAbort(error)) return;
      setDeactivateError(errorMessage(error));
    }
  };

  /** Unenrolls a registered student: its access is suspended while the ficha and its history stay active. */
  const confirmUnenroll = async () => {
    if (!unenrolling) return;
    const student = unenrolling;
    setUnenrollError(null);
    try {
      await unenroll.mutateAsync(student.id);
      setUnenrolling(null);
      toast({ tone: 'success', title: 'Alumno dado de baja', description: `${fullName(student)} ya no puede ingresar a la app. Conservamos su historial.` });
    } catch (error) {
      if (isAbort(error)) return;
      setUnenrollError(errorMessage(error));
    }
  };

  /** Reactivates an unenrolled student through the reactivation endpoint, which clears the gym suspension. */
  const confirmReactivateStudent = async () => {
    if (!restoring) return;
    const student = restoring;
    setRestoreError(null);
    try {
      await reactivate.mutateAsync(student.id);
      setRestoring(null);
      toast({ tone: 'success', title: 'Alumno reactivado', description: `${fullName(student)} ya puede volver a ingresar a la app.` });
    } catch (error) {
      if (isAbort(error)) return;
      setRestoreError(errorMessage(error));
    }
  };

  return {
    creating, editing, deactivating, restoring, unenrolling, deactivateError, restoreError, unenrollError,
    deactivateBusy: deactivate.isPending,
    restoreBusy: reactivate.isPending,
    unenrollBusy: unenroll.isPending,
    openUnenroll: setUnenrolling,
    closeUnenroll: () => { setUnenrolling(null); setUnenrollError(null); },
    confirmUnenroll,
    openReactivateStudent: setRestoring,
    closeReactivateStudent: () => { setRestoring(null); setRestoreError(null); },
    confirmReactivateStudent,
    openCreate: () => setCreating(true),
    closeCreate: () => setCreating(false),
    openEdit: setEditing,
    closeEdit: () => setEditing(null),
    openDeactivate: setDeactivating,
    closeDeactivate: () => { setDeactivating(null); setDeactivateError(null); },
    confirmDeactivate,
    reactivate: doReactivate,
    submitCreate: async (input: StudentInput) => {
      const student = await create.mutateAsync(input);
      setCreating(false);
      toast({ tone: 'success', title: 'Ficha creada', description: `${fullName(student)} ya está en Alumnos.` });
      return student;
    },
    submitEdit: async (input: StudentInput) => {
      if (!editing) return;
      const student = await update.mutateAsync({ id: editing.id, input });
      setEditing(null);
      toast({ tone: 'success', title: 'Cambios guardados', description: `Actualizamos la ficha de ${fullName(student)}.` });
    },
    editInitial: editing ? { nombre: editing.nombre, apellido: editing.apellido, email: displayEmail(editing.email) } : undefined,
  };
}
