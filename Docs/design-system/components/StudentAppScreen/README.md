# StudentAppScreen

La app del alumno en el celular (390px): inicio, rutina y pagos.

## Anatomía

- **Inicio:** días que quedan de cuota en la tarjeta de marca, la rutina que toca hoy con "Empezar" y los videos nuevos.
- **Mi rutina:** selector de día, progreso, ejercicios con casilla de hecho y acceso al video.
- **Mis pagos:** tarifa vigente, estado, cómo pagar y el historial sin datos internos (no muestra quién registró ni motivos de anulación).
- Barra inferior fija en `sidebar` con cinco destinos.

## Datos del backend

`GET /api/student/me/coverage`, `GET /api/student/me/payments` y la rutina publicada del alumno.
