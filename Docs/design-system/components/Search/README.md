# Search

Buscador de socios por nombre o DNI, en dos formatos: global (barra superior) y check-in (recepción).

Diseñado desde el brief; no existe en el código todavía.

## Buscador global (`.sx-field-icon` + `.sx-input`)

- Ícono de lupa a la izquierda y atajo `Ctrl K` a la derecha.
- Resultados mientras se escribe (desde 3 caracteres): avatar, nombre, DNI y plan, con el Badge de estado a la derecha. Enter abre la ficha del primero.

## Check-in (`.sx-input--xl`)

- Campo de 72px con texto de 32px centrado, números tabulares, `inputmode="numeric"`.
- Siempre con foco al cargar la pantalla; acepta DNI tecleado o lectura de QR.
- Al confirmar, la respuesta va a pantalla completa (verde "Acceso permitido" o rojo "Cuota vencida").

Lo que aporta quien lo usa: la búsqueda (con debounce), los resultados y la acción al elegir.
