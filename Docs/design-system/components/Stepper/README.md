# Stepper

Indicador de pasos para formularios largos, como el alta de socio.

Diseñado desde el brief; no existe en el código todavía.

## Estados (`.sx-step`)

- `is-done`: círculo `primary` con tilde y línea de conexión `primary`.
- `is-current`: contorno `primary` con halo `selected`; usá `aria-current="step"`.
- Pendiente: contorno `border-control` y número en `text-muted`.
- `is-error`: contorno `status-danger` y el motivo debajo en `status-danger-text`.

## Reglas

- Alta de socio: Datos personales, Contacto y emergencia, Plan y pago inicial, Apto médico, Foto y Resumen.
- Los pasos completos se pueden volver a abrir; los futuros, no.
- En celular mostrá solo "Paso 3 de 6" y el nombre del paso actual.
