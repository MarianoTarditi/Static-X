import { useState, type FormEvent } from 'react';
import { Button, Field } from '@/components/ui';
import form from '@/components/layout/AuthForm.module.css';

export interface LoginFormProps {
  busy: boolean;
  error?: string;
  notice?: string;
  onSubmit: (input: { email: string; password: string }) => void;
  onForgot: () => void;
}

/** Presentational sign-in form (LoginScreen preview). */
export function LoginForm({ busy, error, notice, onSubmit, onForgot }: LoginFormProps) {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [errors, setErrors] = useState<{ email?: string; password?: string }>({});

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const next: typeof errors = {};
    const trimmed = email.trim();
    if (!trimmed) next.email = 'Ingresá tu correo electrónico.';
    else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmed)) next.email = 'Revisá el correo. Por ejemplo: usuario@ejemplo.com';
    if (!password) next.password = 'Ingresá tu contraseña.';
    setErrors(next);
    if (next.email || next.password) return;
    onSubmit({ email: trimmed, password });
  };

  return (
    <form onSubmit={submit} noValidate aria-busy={busy}>
      <h2 className={form.title}>Hola de nuevo</h2>
      <p className={form.intro}>Entrá con el correo que cargó tu gimnasio.</p>
      {notice ? <p className={form.notice} role="status">{notice}</p> : null}
      <Field className={form.field} label="Correo electrónico" type="email" autoComplete="username" inputMode="email"
        placeholder="usuario@ejemplo.com" value={email} onChange={(event) => setEmail(event.target.value)} disabled={busy} error={errors.email} />
      <div className={form.field}>
        <div className={form.row}>
          <label className="sx-label" htmlFor="login-password">Contraseña</label>
          <button type="button" className={form.link} onClick={onForgot}>¿Olvidaste tu contraseña?</button>
        </div>
        <input id="login-password" className={errors.password ? 'sx-input is-error' : 'sx-input'} type="password" autoComplete="current-password"
          value={password} onChange={(event) => setPassword(event.target.value)} disabled={busy}
          aria-invalid={errors.password ? true : undefined} aria-describedby={errors.password ? 'login-password-error' : undefined} />
        {errors.password ? <p className="sx-error-text" id="login-password-error">{errors.password}</p> : null}
      </div>
      <Button type="submit" variant="primary" className={form.full} loading={busy}>{busy ? 'Iniciando sesión…' : 'Iniciar sesión'}</Button>
      {error ? <p className={form.err} role="alert">{error}</p> : null}
      <p className={form.help}>¿Todavía no tenés acceso? Pedíselo a la administración de tu gimnasio.</p>
    </form>
  );
}
