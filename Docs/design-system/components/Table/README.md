# Table

Tabla de datos con selección, orden y acciones por fila; el listado de socios es el caso principal.

Diseñado desde el brief; la app hoy tiene una tabla de solo lectura en `src/Static_X.Web/src/pages/students.tsx`.

## Anatomía (`.sx-table-wrap`, `.sx-table`)

- Encabezado en `background` con texto de 12px en `text-muted`; la columna ordenada pasa a `text` con flecha.
- Filas de 56px con divisor `border`; hover y fila seleccionada en `selected`.
- Columna de persona: avatar, nombre y email (`.sx-person`).
- Estado siempre con Badge; montos y DNI con números tabulares, montos alineados a la derecha (`.num`).
- Al seleccionar filas aparece la barra de acciones masivas (`.sx-bulkbar`): exportar y enviar recordatorio.
- En pantallas angostas, scroll horizontal (`.sx-table-scroll`).

Lo que aporta quien lo usa: columnas, filas, orden, selección y paginación (ver Pagination).
