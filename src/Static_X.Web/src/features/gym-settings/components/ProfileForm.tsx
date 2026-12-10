import { useState, type FormEvent } from 'react';
import { Button, Field, Skeleton, useToast } from '@/components/ui';
import { isAbort } from '@/lib/http';
import { LIMITS, settingsError, useGymProfile, useSettingsMutations, type GymProfile } from '../api';
import { isValidEmail, isValidPhone } from '../labels';
import styles from './GymSettings.module.css';

type Errors = Partial<Record<'displayName' | 'address' | 'phone' | 'contactEmail' | 'form', string>>;

function validate(values: Record<'displayName' | 'address' | 'phone' | 'contactEmail', string>): Errors {
  const errors: Errors = {};
  if (values.displayName.trim().length > LIMITS.displayName) errors.displayName = `Usá hasta ${LIMITS.displayName} caracteres.`;
  if (values.address.trim().length > LIMITS.address) errors.address = `Usá hasta ${LIMITS.address} caracteres.`;
  const phone = values.phone.trim();
  if (phone && (phone.length > LIMITS.phone || !isValidPhone(phone))) errors.phone = 'Ingresá entre 7 y 15 dígitos. Por ejemplo: +54 9 341 555-0187';
  const email = values.contactEmail.trim();
  if (email && (email.length > LIMITS.contactEmail || !isValidEmail(email))) errors.contactEmail = 'Ingresá un correo válido. Por ejemplo: contacto@tugimnasio.com';
  return errors;
}

function Form({ id, profile, showSubmit, onSaved }: { id: string; profile: GymProfile; showSubmit: boolean; onSaved?: () => void }) {
  const toast = useToast();
  const { saveProfile } = useSettingsMutations();
  const [values, setValues] = useState({
    displayName: profile.displayName ?? '', address: profile.address ?? '', phone: profile.phone ?? '', contactEmail: profile.contactEmail ?? '',
  });
  const [errors, setErrors] = useState<Errors>({});
  const set = (key: keyof typeof values) => (event: { target: { value: string } }) => setValues((current) => ({ ...current, [key]: event.target.value }));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (saveProfile.isPending) return;
    const next = validate(values);
    setErrors(next);
    if (Object.keys(next).length > 0) return;
    const blankToNull = (value: string) => value.trim() || null;
    try {
      const saved = await saveProfile.mutateAsync({
        displayName: blankToNull(values.displayName), address: blankToNull(values.address),
        phone: blankToNull(values.phone), contactEmail: blankToNull(values.contactEmail),
      });
      setValues({ displayName: saved.displayName ?? '', address: saved.address ?? '', phone: saved.phone ?? '', contactEmail: saved.contactEmail ?? '' });
      toast({ tone: 'success', title: 'Datos del gimnasio guardados' });
      onSaved?.();
    } catch (error) {
      if (!isAbort(error)) setErrors({ form: settingsError(error) });
    }
  };

  return (
    <form id={id} className={styles.fields} onSubmit={(event) => void submit(event)} noValidate>
      <Field label="Nombre del gimnasio" value={values.displayName} onChange={set('displayName')} error={errors.displayName}
        placeholder={profile.effectiveDisplayName} maxLength={LIMITS.displayName} autoComplete="organization"
        hint={`Es el nombre que ven tus alumnos y tu equipo. Si lo dejás vacío, usamos ${profile.effectiveDisplayName}.`} />
      <div className={styles.two}>
        <Field label="Dirección" value={values.address} onChange={set('address')} error={errors.address}
          maxLength={LIMITS.address} autoComplete="street-address" placeholder="Av. del Parque 123, Rosario" />
        <Field label="Teléfono o WhatsApp" type="tel" inputMode="tel" value={values.phone} onChange={set('phone')} error={errors.phone}
          maxLength={LIMITS.phone} autoComplete="tel" placeholder="+54 9 341 555-0187" />
      </div>
      <Field label="Correo de contacto" type="email" value={values.contactEmail} onChange={set('contactEmail')} error={errors.contactEmail}
        maxLength={LIMITS.contactEmail} autoComplete="email" placeholder="contacto@tugimnasio.com" />
      {errors.form ? <p className={styles.err} role="alert">{errors.form}</p> : null}
      {showSubmit ? (
        <div className={styles.formActions}>
          <Button type="submit" variant="primary" loading={saveProfile.isPending}>Guardar cambios</Button>
        </div>
      ) : null}
    </form>
  );
}

/** Profile fields (PUT replaces all four; blank clears). The wizard submits it from its footer through `id`. */
export function ProfileForm({ id, showSubmit = true, onSaved }: { id: string; showSubmit?: boolean; onSaved?: () => void }) {
  const profile = useGymProfile();
  if (profile.isError) return <p className={styles.err} role="alert">{settingsError(profile.error, 'No pudimos cargar los datos del gimnasio. Probá de nuevo en un momento.')}</p>;
  if (!profile.data) {
    return <div className={styles.fields} aria-hidden="true"><Skeleton width="40%" height={12} /><Skeleton width="100%" height={36} /><Skeleton width="60%" height={12} /><Skeleton width="100%" height={36} /></div>;
  }
  return <Form id={id} profile={profile.data} showSubmit={showSubmit} onSaved={onSaved} />;
}
