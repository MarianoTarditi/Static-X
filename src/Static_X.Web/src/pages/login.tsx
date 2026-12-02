import { type FormEvent } from 'react';
import { useSession } from '@/auth/provider';
import { Brand } from '@/components/brand';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { ErrorNotice } from '@/components/feedback';

export default function LoginPage() {
  const { session, state } = useSession();
  const busy = state.status === 'anonymous' && state.busy;

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    const form = event.currentTarget;
    const fields = new FormData(form);
    const password = String(fields.get('password'));
    // Do not retain credentials in state, browser storage or the DOM after submission.
    form.reset();
    void session.login({ email: String(fields.get('email')).trim(), password });
  }

  return <main className="login-layout">
    <section className="login-story" aria-label="Espacio de Static-X">
      <Brand />
      <div className="story-copy"><p className="eyebrow">EL ESFUERZO COMIENZA AQUÍ</p><h1>Creado para<br />el compromiso<br /><span>de cada día.</span></h1><p>Menos obstáculos. Más enfoque.<br />Su gimnasio, conectado.</p></div>
      <img className="hero-mark" src="/brand/static-x-mark.svg" alt="" width="685" height="440" />
      <div className="story-footer"><span>STATIC-X / ESPACIO DEL GIMNASIO</span><span aria-hidden="true">01 — ACCESO</span></div>
    </section>
    <section className="login-form-panel" aria-labelledby="login-heading">
      <div className="mobile-brand"><Brand /></div>
      <div className="login-form-wrap"><p className="eyebrow">SU PRÓXIMA SESIÓN</p><h2 id="login-heading">Bienvenido nuevamente.</h2><p className="muted intro">Inicie sesión en su espacio de Static-X.</p>
        <form onSubmit={submit} className="login-form">
          <fieldset disabled={busy}><legend className="sr-only">Datos de inicio de sesión</legend>
            <div className="field"><label htmlFor="email">Correo electrónico</label><Input id="email" name="email" type="email" autoComplete="username" required placeholder="usuario@ejemplo.com" /></div>
            <div className="field"><label htmlFor="password">Contraseña</label><Input id="password" name="password" type="password" autoComplete="current-password" required /></div>
            <Button type="submit" className="w-full mt-3">{busy ? 'Iniciando sesión…' : 'Iniciar sesión'}<span aria-hidden="true">↗</span></Button>
          </fieldset>
        </form>
        {state.status === 'anonymous' && state.message ? <ErrorNotice message={state.message} /> : null}
        <p className="login-help">¿Necesita acceso? Comuníquese con la administración de su gimnasio.</p>
      </div>
      <p className="security-note"><span aria-hidden="true">◇</span> Sesión segura. Sus credenciales son privadas.</p>
    </section>
  </main>;
}
