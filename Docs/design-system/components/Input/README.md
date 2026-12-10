# Input

Campo de texto de una línea para formularios, búsqueda de socios y check-in por DNI.

Vista estática escrita a mano a partir de `src/Static_X.Web/src/components/ui/input.tsx`, con los colores del brief. Clase `.sx-input` (estados `is-error`, `is-disabled`), con `.sx-label`, `.sx-hint` y `.sx-error-text`.

## Cuándo usarlo

- Cualquier dato de una línea: nombre, DNI, email, monto. Siempre con `<label>` visible arriba.
- Para montos y DNI, números tabulares.
- En recepción (check-in), la versión grande: ver Search.

## Medidas (del código)

- Alto mínimo 48px, padding 8px × 12px, texto 16px (`body-16`), `radius-md`.
- Borde `border-control`, fondo `surface`, texto `text`, placeholder `text-muted`.
- Foco: contorno de 2px en `focus-ring`, separado 2px.
- Deshabilitado: opacidad .5.
- Error: borde en `status-danger` y mensaje en `status-danger-text` (el brief pide validaciones visibles; el código aún no tiene estado de error).

## Props

Todos los atributos de `<input>`, más `className` para ajustes.

Lo que aporta quien lo usa: la etiqueta, el texto de ayuda y el mensaje de error.
