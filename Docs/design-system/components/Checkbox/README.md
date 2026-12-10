# Checkbox

Casillas de verificación y botones de opción para elegir una o varias opciones visibles.

Diseñado desde el brief; no existe en el código todavía.

## Cuándo usarlo

- **Checkbox** (`.sx-cb`): opciones independientes o selección múltiple en tablas. Estado intermedio para "seleccionar todos" con parte elegida.
- **Radio** (`.sx-radio`): una opción entre 2 y 5 que conviene ver todas juntas, como el medio de pago. Con más opciones, usá Select.
- **Opción en tarjeta** (`.sx-option-card`): cuando cada opción tiene detalle, como elegir plan con precio.

## Anatomía

- Control de 20px con borde `border-control` (3:1); marcado en `primary` con tilde en `on-primary`.
- Toda la fila (`.sx-choice`) es clickeable: control, etiqueta y ayuda opcional en `text-muted`.
- Deshabilitado: opacidad .45 y una razón en la etiqueta.
