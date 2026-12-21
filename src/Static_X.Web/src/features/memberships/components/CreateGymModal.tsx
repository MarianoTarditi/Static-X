import { useState } from 'react';
import { Button, Field, Modal } from '@/components/ui';
import { ApiError, errorMessage, isAbort } from '@/lib/http';
import { newRequestKey } from '@/lib/keys';
import { useCreateOwnGym } from '../api';

/** Creates another gym owned by the signed-in administrator. One request key per attempt keeps retries idempotent. */
export function CreateGymModal({ onClose, onDone }: { onClose: () => void; onDone: (gymId: number) => void }) {
  const create = useCreateOwnGym();
  const [key, setKey] = useState(newRequestKey);
  const [gymName, setGymName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const busy = create.isPending;

  const submit = async () => {
    const name = gymName.trim();
    const invalid = !name ? 'Escribí el nombre del gimnasio. Por ejemplo: Fénix Training Centro.'
      : name.length > 200 ? 'El nombre puede tener hasta 200 caracteres.' : null;
    setError(invalid);
    if (invalid) return;
    setFormError(null);
    try {
      onDone(await create.mutateAsync({ key, gymName: name }));
    } catch (failure) {
      if (isAbort(failure)) return;
      if (failure instanceof ApiError && failure.status === 409) {
        setKey(newRequestKey());
        setFormError('No pudimos crear el gimnasio: puede que ya tengas gimnasios pendientes de habilitación o que un intento anterior haya llegado. Revisá tu lista de gimnasios.');
      } else if (failure instanceof ApiError && failure.status === 400) setError('Ingresá un nombre de gimnasio válido.');
      else if (failure instanceof ApiError && failure.status === 403) setFormError('Solo quien administra un gimnasio puede crear otro.');
      else if (failure instanceof ApiError && failure.status === 429) setFormError('Hiciste demasiados intentos. Probá de nuevo más tarde.');
      else setFormError(`${errorMessage(failure)} Si lo volvés a intentar con el mismo nombre no se crea un gimnasio duplicado.`);
    }
  };

  return (
    <Modal open onClose={onClose} busy={busy} title="Crear gimnasio"
      description="El gimnasio nuevo queda a tu nombre y pendiente de habilitación. Static-X define el precio y lo habilita."
      footer={<>
        <Button variant="secondary" onClick={onClose} disabled={busy}>Cancelar</Button>
        <Button variant="primary" icon="plus" loading={busy} onClick={() => void submit()}>{busy ? 'Creando…' : 'Crear gimnasio'}</Button>
      </>}>
      <form noValidate onSubmit={(event) => { event.preventDefault(); void submit(); }}>
        <Field label="Nombre del gimnasio" value={gymName} maxLength={200} error={error ?? undefined} autoComplete="off"
          onChange={(event) => { setGymName(event.target.value); setError(null); }} />
        {formError ? <p role="alert">{formError}</p> : null}
      </form>
    </Modal>
  );
}
