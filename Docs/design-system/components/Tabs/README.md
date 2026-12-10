# Tabs

Pestañas para cambiar de vista dentro de una misma pantalla, y control segmentado para alternar períodos.

Diseñado desde el brief; no existe en el código todavía.

## Pestañas (`.sx-tabs`)

- Ficha del socio: Resumen, Pagos, Asistencias, Rutina, Apto médico y Notas.
- Activa: texto `text-strong` y subrayado de 2px en `primary`. Inactiva: `text-muted`.
- Contador opcional (`.sx-tab-count`) en un chip `selected`.
- En celular, scroll horizontal.

## Segmentado (`.sx-segmented`)

Para 2 a 4 opciones cortas: Día, Semana, Mes. Fondo `selected`, opción activa en `surface` con `shadow-sm`.

Usá `role="tablist"`, `role="tab"` y `aria-selected`.
