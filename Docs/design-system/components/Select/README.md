# Select

Lista desplegable para elegir una opción de un conjunto cerrado: plan, sede, medio de pago.

Diseñado desde el brief; no existe en el código todavía.

## Cuándo usarlo

- Entre 3 y 15 opciones. Con 2, usá Tabs segmentadas; con más de 15 (socios), usá Search.
- Siempre con etiqueta visible y una opción por defecto razonable ("Elegí un medio" si no hay).

## Anatomía (`.sx-select`, `.sx-menu`)

- Campo igual al Input (48px, `radius-md`, borde `border-control`) con chevron a la derecha.
- Menú en `surface`, borde `border`, sombra `shadow-md`; ítems de 40px, hover y teclado en `selected`, el elegido en `primary` con check.
- A la derecha de cada ítem, un dato de contexto opcional en `text-muted` (cantidad de socios, precio).
- Error: borde en `status-danger` y mensaje en `status-danger-text`.

Lo que aporta quien lo usa: etiqueta, opciones, valor y mensaje de error.
