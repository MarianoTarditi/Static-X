# Skeleton

Bloques de carga que reservan el lugar del contenido mientras llega.

Diseñado desde el brief; la app hoy muestra un spinner (`feedback.tsx`).

## Reglas (`.sx-skel`)

- Repetí la forma real: círculo para avatares, barras de 10–12px para texto, pastilla para badges.
- Color `selected` con un brillo que recorre de izquierda a derecha; sin animación si el usuario pide movimiento reducido.
- Marcá el contenedor con `aria-busy="true"`.
- Usalo cuando la carga tarda más de 300ms; para acciones puntuales, un spinner en el botón.
