(() => {
    'use strict';

    // Mirrors the SPA password policy (ASP.NET Identity defaults); the server remains authoritative.
    const rules = {
        length: (value) => value.length >= 6,
        upper: (value) => /[A-Z]/.test(value),
        lower: (value) => /[a-z]/.test(value),
        digit: (value) => /[0-9]/.test(value),
        symbol: (value) => /[^A-Za-z0-9]/.test(value)
    };
    const meetsPolicy = (value) => Object.values(rules).every((rule) => rule(value));

    let token = readInvitation();
    document.addEventListener('DOMContentLoaded', () => {
        const form = document.getElementById('activation-form');
        const fields = document.getElementById('activation-fields');
        const password = document.getElementById('new-password');
        const repeat = document.getElementById('repeat-password');
        const toggle = document.getElementById('toggle-password');
        const submit = document.getElementById('activation-submit');
        const status = document.getElementById('activation-status');
        const view = document.getElementById('activation-view');
        const done = document.getElementById('activation-done');
        const passwordError = document.getElementById('password-error');
        const repeatError = document.getElementById('repeat-error');
        const ruleItems = document.querySelectorAll('#password-rules li');

        const setStatus = (text, tone) => {
            status.textContent = text;
            status.className = tone ? 'status ' + tone : 'status';
        };
        const setFieldError = (input, element, text) => {
            element.textContent = text || '';
            element.hidden = !text;
            if (text) input.setAttribute('aria-invalid', 'true'); else input.removeAttribute('aria-invalid');
        };
        const finish = (title, text) => {
            view.hidden = true;
            done.hidden = false;
            document.getElementById('done-title').textContent = title;
            document.getElementById('done-text').textContent = text;
            setStatus('');
        };
        const unusable = () => finish('Este enlace ya no sirve.',
            'Puede que haya vencido o que ya se haya usado. Pedile a tu gimnasio que te envíe una invitación nueva.');

        password.addEventListener('input', () => {
            ruleItems.forEach((item) => item.classList.toggle('met', rules[item.dataset.rule](password.value)));
        });
        // Each password field toggles its own visibility with an eye / eye-off icon.
        [[toggle, password], [document.getElementById('toggle-repeat'), repeat]].forEach(([button, input]) => {
            button.addEventListener('click', () => {
                const show = input.type === 'password';
                input.type = show ? 'text' : 'password';
                button.querySelector('.eye-on').hidden = show;
                button.querySelector('.eye-off').hidden = !show;
                button.setAttribute('aria-pressed', String(show));
                button.setAttribute('aria-label', show ? 'Ocultar contraseña' : 'Mostrar contraseña');
            });
        });

        form.addEventListener('submit', async (event) => {
            event.preventDefault();
            if (!token || fields.disabled) return;
            const passwordInvalid = !meetsPolicy(password.value);
            const repeatInvalid = repeat.value !== password.value;
            setFieldError(password, passwordError, passwordInvalid ? 'La contraseña todavía no cumple todos los requisitos.' : '');
            setFieldError(repeat, repeatError, repeatInvalid ? 'Las contraseñas no coinciden. Escribila de nuevo.' : '');
            if (passwordInvalid) { password.focus(); return; }
            if (repeatInvalid) { repeat.focus(); return; }

            fields.disabled = true;
            submit.textContent = 'Activando tu cuenta…';
            setStatus('');
            const body = JSON.stringify({ token, password: password.value });
            const options = { mode: 'same-origin', credentials: 'same-origin', cache: 'no-store',
                redirect: 'error', referrerPolicy: 'no-referrer' };

            try {
                const csrfResponse = await fetch('/api/account/csrf', options);
                if (!csrfResponse.ok || !token) throw new Error();
                const csrf = (await csrfResponse.json()).token;
                if (typeof csrf !== 'string' || !csrf || !token) throw new Error();

                const response = await fetch('/api/account/activation', {
                    ...options,
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
                    body
                });
                if (response.status === 200) {
                    token = '';
                    password.value = '';
                    repeat.value = '';
                    finish('Cuenta activada.', 'Ya sos parte del equipo. Iniciá sesión con el correo de la invitación y tu contraseña nueva.');
                } else if (token && response.status === 400) {
                    let type = '';
                    try { type = (await response.json()).type; } catch { /* Non-JSON problem bodies are treated as invalid links. */ }
                    if (type === 'urn:static-x:password-rejected') {
                        setFieldError(password, passwordError, 'La contraseña no cumple los requisitos.');
                    } else {
                        token = '';
                        password.value = '';
                        repeat.value = '';
                        unusable();
                    }
                } else if (token) {
                    setStatus('No pudimos activar tu cuenta. Revisá tu conexión y probá de nuevo: el enlace sigue sirviendo.', 'err');
                }
            } catch {
                if (token) setStatus('No pudimos activar tu cuenta. Revisá tu conexión y probá de nuevo: el enlace sigue sirviendo.', 'err');
            } finally {
                submit.textContent = 'Activar cuenta';
                if (token) {
                    fields.disabled = false;
                    password.focus();
                }
            }
        });

        window.addEventListener('pagehide', () => {
            token = '';
            password.value = '';
            repeat.value = '';
            fields.disabled = true;
        });

        fields.disabled = !token;
        if (!token) unusable();
    }, { once: true });

    function readInvitation() {
        const fragment = window.location.hash;
        const prefix = '#activation=';
        try {
            if (fragment || window.location.search) window.history.replaceState(null, '', '/activate');
            if (!fragment.startsWith(prefix)) return '';
            const value = decodeURIComponent(fragment.slice(prefix.length));
            return value.length === 64 && !/[^a-f\d]/i.test(value) ? value : '';
        } catch {
            // Do not enable submission if the URL cannot be scrubbed or decoded.
            return '';
        }
    }
})();
