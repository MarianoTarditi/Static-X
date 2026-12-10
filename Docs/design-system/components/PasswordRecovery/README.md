# PasswordRecovery

Estados del formulario de login: cargando, error, pedir enlace de recuperación, enlace enviado, contraseña nueva y confirmación.

Implementados en `src/Static_X.Web/src/pages/login.tsx` y `src/Static_X.Web/src/lib/recovery.ts`.

## Flujo

1. "¿Olvidó su contraseña?" cambia el formulario por el de correo. Envía `POST /api/account/forgot-password` con un token CSRF nuevo.
2. La confirmación es siempre la misma, exista o no la cuenta: no revela qué correos están registrados.
3. El correo trae un enlace `#reset-password=…`. Al abrirlo, la app lee el token una sola vez, lo borra de la barra de direcciones y muestra "Cree una contraseña nueva".
4. `POST /api/account/reset-password`; si responde 400, el enlace venció (30 minutos) o la contraseña no cumple los requisitos.

## Reglas

- Mientras carga, el botón muestra un spinner y el texto en gerundio ("Iniciando sesión…"); los campos se deshabilitan.
- Los errores van en un aviso con borde `status-danger` y texto `status-danger-text`, con `role="alert"`.
- Las confirmaciones van con borde `status-success` y `role="status"`.
- Siempre hay una salida: "Volver a iniciar sesión".
