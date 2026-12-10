# EmptyState

Estado vacío ilustrado para listas sin datos o búsquedas sin resultados.

Diseñado desde el brief; la app tiene un estado vacío simple en `students.tsx`.

## Anatomía (`.sx-empty`)

- Ilustración geométrica de 160 × 112 con cortes diagonales como la X: bloques en `selected`, `primary` y `violet-400`, sin personas ni dibujos.
- Título en `title-20` (Inter semibold, clase `.sx-subtitle`), una o dos líneas de explicación en `text-muted` y una sola acción.

## Variantes

- **Sin datos todavía:** invita a crear (botón primario).
- **Sin resultados:** repite lo buscado, sugiere otra búsqueda y ofrece limpiar filtros (botón secundario).
