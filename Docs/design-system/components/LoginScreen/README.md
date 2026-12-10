# LoginScreen

Pantalla de inicio de sesión: panel de marca con el degradado a la izquierda y formulario a la derecha.

Implementada en `src/Static_X.Web/src/pages/login.tsx`.

## Anatomía

- **Panel de marca** (55%): degradado `gradient-start` → `violet-600` → `violet-400` a 45°, franjas diagonales al 5% y la marca en blanco como marca de agua grande. Todo el texto en blanco o `violet-100`; el degradado se aclara solo en la esquina superior derecha, donde no hay texto. Wordmark "Static-X" sin punto, igual que en el sidebar y en ActivationScreen. Titular en `display` 64px, en mayúsculas y en dos líneas: "Cobrás en la puerta. / Entrenan adentro.", con la bajada "Entrá para ver quién vino hoy, quién debe y qué clase se está llenando." Sin etiqueta arriba del titular ni pie con numeración ("01 — Acceso"): eran adornos de plantilla.
- **Formulario** (45%, máx. 380px): título "Hola de nuevo" en `display`, la bajada "Entrá con el correo que cargó tu gimnasio.", correo, contraseña con el link "¿Olvidaste tu contraseña?" alineado a la derecha de la etiqueta, botón primario a todo el ancho y nota de ayuda.
- **Celular (menos de 700px):** el panel de marca se oculta y el logo pasa arriba del formulario.

## Estados

Cargando, error, recuperación de contraseña y contraseña nueva: ver PasswordRecovery.

## Pendiente

- **Recordarme:** el brief lo pide, pero el backend no tiene sesión persistente (`LoginRequest` no recibe esa opción). Agregarlo requiere que la API emita una cookie persistente cuando se marca.
- **Wordmark:** el código (`components/brand.tsx`) escribe "Static-X." con un punto en `primary` (`brand-dot`) en el login, el shell y las pantallas de sesión. El sistema lo escribe sin punto; al implementar, sacá el `brand-dot` o, si se decide conservarlo, agregalo en todas las pantallas del sistema.
- **Titular:** el código todavía dice "Creado para el compromiso de cada día." en tres líneas.
- El prototipo usa voseo ("Ingresá a tu espacio", "¿Olvidaste tu contraseña?"). El código todavía usa "usted": al implementarlo, actualizá también `language-policy.test.tsx`. El título pasa a "Hola de nuevo" (antes "Bienvenido nuevamente.", que iba en masculino) y el botón "Iniciar sesión" no cambia.
