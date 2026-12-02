import { describe, expect, it, vi } from 'vitest';
import { waitFor } from '@testing-library/react';
import { readFileSync } from 'node:fs';
import { URL as NodeURL } from 'node:url';

// Load API-owned fixtures in the Node test runner without expanding Vite's browser filesystem access.
const page = readFileSync(new NodeURL('../../../Static_X.API/ActivationPage/index.html', import.meta.url), 'utf8');
const script = readFileSync(new NodeURL('../../../Static_X.API/ActivationPage/activation.js', import.meta.url), 'utf8');

function setup(status = 200, fragment = `#activation=${'A'.repeat(64)}`, networkFailure = false) {
  const document = new DOMParser().parseFromString(page, 'text/html');
  const callbacks = new Map<string, () => void>();
  const history = { replaceState: vi.fn() };
  const window = { location: { hash: fragment, search: '' }, history,
    addEventListener: (event: string, callback: () => void) => callbacks.set(event, callback) };
  const fetcher = vi.fn(async (path: string) => {
    if (networkFailure) throw new TypeError('private transport detail');
    return path.endsWith('/csrf') ? { ok: true, json: async () => ({ token: 'anonymous-csrf' }) }
      : { status, json: vi.fn(() => { throw new Error('Response details must not be consumed'); }) };
  });
  // Execute only the repository-owned script against an isolated document and fake transport.
  new Function('document', 'window', 'fetch', script)(document, window, fetcher);
  document.dispatchEvent(new Event('DOMContentLoaded'));
  const form = document.getElementById('activation-form') as HTMLFormElement;
  const password = document.getElementById('new-password') as HTMLInputElement;
  const fields = document.getElementById('activation-fields') as HTMLFieldSetElement;
  const message = document.getElementById('activation-status')!;
  const submit = () => { password.value = 'English user password 42!'; form.dispatchEvent(new Event('submit', { cancelable: true })); };
  return { document, callbacks, history, fetcher, form, password, fields, message, submit };
}

describe('Spanish activation page preserves security boundaries', () => {
  it('activates with unchanged token password and CSRF contracts then prevents replay', async () => {
    const view = setup();
    expect(view.document.documentElement.lang).toBe('es');
    expect(view.document.title).toBe('Activar su cuenta | Static-X');
    expect(view.message.textContent).toBe('Ingrese su nueva contraseña para activar su cuenta.');
    expect(view.history.replaceState).toHaveBeenCalledWith(null, '', '/activate');
    view.submit();
    expect(view.password.value).toBe('');
    await waitFor(() => expect(view.message.textContent).toBe('Cuenta activada. Ya puede iniciar sesión por separado.'));
    expect(view.fetcher).toHaveBeenCalledTimes(2);
    const calls = view.fetcher.mock.calls as unknown as [string, RequestInit][];
    expect(calls[0][0]).toBe('/api/account/csrf');
    expect(calls[1][0]).toBe('/api/account/activation');
    expect(calls[1][1]).toMatchObject({ method: 'POST', mode: 'same-origin', credentials: 'same-origin', cache: 'no-store', redirect: 'error', referrerPolicy: 'no-referrer', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': 'anonymous-csrf' } });
    expect(JSON.parse(String(calls[1][1].body))).toEqual({ token: 'A'.repeat(64), password: 'English user password 42!' });
    expect(view.form.hidden).toBe(true);
    view.submit();
    expect(view.fetcher).toHaveBeenCalledTimes(2);
  });

  it.each([400, 503])('shows safe Spanish failure for status %s and keeps explicit retry available', async (status) => {
    const view = setup(status); view.submit();
    await waitFor(() => expect(view.message.textContent).toBe(status === 400
      ? 'No se aceptó la activación. Pruebe con otra contraseña o solicite una nueva invitación si el enlace venció o ya fue utilizado.'
      : 'No se pudo completar la activación. Intente nuevamente.'));
    expect(view.fields.disabled).toBe(false);
    expect(view.fetcher).toHaveBeenCalledTimes(2);
    expect(view.password.value).toBe('');
  });

  it('shows a safe Spanish network failure without an automatic resend', async () => {
    const view = setup(200, undefined, true); view.submit();
    await waitFor(() => expect(view.message.textContent).toBe('No se pudo completar la activación. Intente nuevamente.'));
    expect(view.fetcher).toHaveBeenCalledTimes(1);
  });

  it('disables invalid invitations and clears credentials and token on page exit', () => {
    const invalid = setup(200, '#activation=invalid'); invalid.submit();
    expect(invalid.message.textContent).toBe('Abra el enlace de activación del correo de invitación.');
    expect(invalid.fields.disabled).toBe(true);
    expect(invalid.fetcher).not.toHaveBeenCalled();
    const valid = setup(); valid.password.value = 'Private password';
    valid.callbacks.get('pagehide')!();
    expect(valid.password.value).toBe('');
    expect(valid.fields.disabled).toBe(true);
    expect(valid.message.textContent).toBe('Abra el enlace de activación del correo de invitación.');
    valid.submit(); expect(valid.fetcher).not.toHaveBeenCalled();
  });
});
