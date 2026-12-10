# Pagination

Navegación entre páginas de una tabla, con el rango de resultados.

Diseñado desde el brief; la app tiene botones Anterior/Siguiente en `students.tsx`.

## Anatomía (`.sx-pagination`)

- A la izquierda, "Mostrando 21–40 de 1.248 socios" en `text-muted`, tabular.
- A la derecha, flechas con borde y números de 36px; la página actual en `primary` con `aria-current="page"`.
- Primera, última, la actual y sus vecinas; el resto se resume con "…".
- En los extremos, la flecha queda deshabilitada.
