# Toast

Aviso breve que confirma una acción o informa algo sin interrumpir.

Diseñado desde el brief; no existe en el código todavía.

## Variantes

- `success`: pago registrado, socio guardado.
- `warning`: cuota por vencer.
- `danger`: error al guardar (usá `role="alert"`).
- `info`: cambios de clase o de sistema.

## Reglas

- Abajo a la derecha en escritorio y arriba en celular, de a uno o apilados hasta 3.
- Ícono de color de estado, título en negrita y una línea de detalle en `text-muted`; acción opcional en `primary`.
- Se cierran solos a los 5 segundos, salvo los de error y los que tienen acción.
