# VideoLibraryScreen

Biblioteca privada de videos del gimnasio (`/videos`).

## Anatomía

- Control segmentado por categoría (Todos, Ejercicio, Informativo), búsqueda y espacio usado.
- Grilla de 3 columnas: miniatura con degradado violeta, botón de play y duración; título, categoría como chip, formato y peso.
- La primera tarjeta muestra la carga en curso: zona de arrastre activa con barra de progreso.

## Reglas

- Solo MP4, hasta 100 MB por archivo (límite de la API).
- Los alumnos ven los videos solo con la cuota al día; entrenadores suben, reemplazan y eliminan.
