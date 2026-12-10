import { useState } from 'react';
import { useToast } from '@/components/ui';
import { errorMessage, isAbort } from '@/lib/http';
import { displayEmail, fullName, useStudentMutations, type Student, type StudentInput } from './api';

/** Shared container logic for create/edit/deactivate/reactivate with toasts and undo. */
export function useStudentActions() {
  const toast = useToast();
  const { create, update, deactivate, reactivate } = useStudentMutations();
  const [editing, setEditing] = useState<Student | null>(null);
  const [creating, setCreating] = useState(false);
  const [deactivating, setDeactivating] = useState<Student | null>(null);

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
    try {
      await deactivate.mutateAsync(student.id);
      setDeactivating(null);
      toast({
        tone: 'success', title: 'Ficha desactivada', description: `${fullName(student)} pasó a Inactivas.`,
        action: { label: 'Deshacer', onAction: () => void doReactivate(student) },
      });
    } catch (error) {
      if (isAbort(error)) return;
      setDeactivating(null);
      toast({ tone: 'danger', title: 'No pudimos desactivar la ficha', description: errorMessage(error) });
    }
  };

  return {
    creating, editing, deactivating,
    deactivateBusy: deactivate.isPending,
    openCreate: () => setCreating(true),
    closeCreate: () => setCreating(false),
    openEdit: setEditing,
    closeEdit: () => setEditing(null),
    openDeactivate: setDeactivating,
    closeDeactivate: () => setDeactivating(null),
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
