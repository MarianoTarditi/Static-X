# ActivationScreen

Página de activación de cuenta (`/activate`): adonde llega quien recibe una invitación por correo, para crear su contraseña o, si ya tiene cuenta, aceptar el nuevo gimnasio.

Usa la misma estructura dividida que LoginScreen: el panel de marca (degradado, franjas diagonales, logo, wordmark "Static-X") a la izquierda y el formulario a la derecha. El panel de marca cambia solo el texto ("Tu primer día empieza acá.") y el pie (`00 — ACTIVACIÓN`).

## Anatomía (estado 1)

- Eyebrow "Invitación" en `primary` y título `display` 40px.
- Tarjeta de invitación: marca del gimnasio (`sx-ws-mark`), nombre, quién invitó y el rol en una pastilla `selected`.
- Correo de la invitación como dato fijo (borde punteado `border-control`, no editable), con ayuda "con este vas a iniciar sesión".
- Contraseña y "Repetí la contraseña", con botón para mostrarla (ojo, 40px). Debajo, los requisitos en dos columnas: se tildan en `status-success-text` a medida que se cumplen. Son las reglas de Identity por defecto: 6 caracteres, mayúscula, minúscula, número y símbolo.
- Botón primario a todo el ancho, nota sobre el vencimiento del enlace y link "Iniciá sesión para aceptar" para quien ya tiene cuenta.

## Estados

1. **Formulario** (arriba, a tamaño real).
2. **Activando:** campos deshabilitados y botón con spinner "Activando tu cuenta…".
3. **Error de conexión:** aviso `status-danger`, el enlace sigue sirviendo, botón "Probar de nuevo".
4. **Cuenta activada:** check grande `status-success`, recuerda el correo y lleva al login. La activación no inicia sesión sola.
5. **Enlace vencido o ya usado:** aviso `status-warning` y botón secundario al login. Un solo mensaje para los dos casos.
6. **Ya tenés cuenta:** no pide contraseña. Con sesión iniciada (6a) muestra la invitación, "Aceptar invitación" y "Ahora no", y con qué correo entró. Sin sesión (6b) manda a iniciar sesión para aceptar.

## Voz

Voseo y frases cortas. Nunca "usuario", "token" ni códigos de error: "el enlace", "tu gimnasio", "tu cuenta".

## No sincronizado con el código

- La página actual (`src/Static_X.API/ActivationPage/`) tiene un solo campo, usa "usted" y no muestra gimnasio, rol ni correo: la API de activación no devuelve contexto antes de activar (`POST /api/account/activation` solo recibe token y contraseña). Mostrar la tarjeta de invitación y el correo necesita un endpoint de vista previa del token, sin datos sensibles.
- La API responde el mismo `400` para enlace vencido, usado o contraseña rechazada. Con los requisitos validados en el cliente, un `400` se muestra como estado 5.
- El estado 6 corresponde a `POST /api/account/activation/accept` (con sesión y CSRF); todavía no tiene pantalla en `Static_X.Web`.
- La política de seguridad de la página no permite imágenes ni fuentes externas: para tener el logo hay que servirlo desde el mismo origen o como SVG embebido.
- Los tokens están copiados en `activation.css`; si cambian en `styles.css`, hay que actualizarlos también ahí.
