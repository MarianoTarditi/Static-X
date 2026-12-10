# UserMenu

Menú que se abre desde el usuario, arriba a la derecha de la barra superior, con los datos de la cuenta, los accesos personales, el selector de tema y el cierre de sesión.

## Anatomía

- **Disparador:** el bloque de usuario de la barra superior (`button.sx-topbar-user`, avatar, nombre, rol y chevron). Es un botón con `aria-haspopup="menu"` y `aria-expanded`; abierto, el fondo pasa a `selected` y el chevron apunta hacia arriba.
- **Menú** (`.sx-usermenu`, 312px): `surface`, borde `border`, `shadow-lg` y `radius-md`. Se alinea al borde derecho del disparador, 8px por debajo de la barra.
- **Encabezado:** avatar, nombre en `text-strong`, email y "rol · gimnasio" en `text-muted`.
- **Accesos:** Mi cuenta y Cambiar de gimnasio (solo si la persona tiene más de una membresía).
- **Tema** (`.sx-theme-toggle`): dos opciones del mismo ancho, Claro (sol) y Oscuro (luna). La elegida va en `surface` con `shadow-sm`. Debajo, "Se guarda en este dispositivo."
- **Cerrar sesión**, separado por un divisor.

## Comportamiento del tema

- **Claro por defecto.** Elegir una opción cambia el tema al instante, sin cerrar el menú.
- La elección se guarda en `localStorage` (`static-x-theme`: `light` o `dark`), por dispositivo; no viaja al servidor ni a la cuenta.
- Se aplica como `data-theme` en `<html>` antes de pintar la página (script mínimo en `index.html`), para que no parpadee en claro al recargar en oscuro.
- Si `localStorage` no está disponible, se usa claro y el selector sigue funcionando durante la sesión.
- La página de activación (`/activate`) no tiene este menú: sigue la configuración del sistema operativo.

## Accesibilidad

- Implementar con Radix DropdownMenu: Esc cierra y devuelve el foco al disparador; flechas para moverse entre opciones.
- El selector de tema es un grupo de opciones (`role="radiogroup"` con `aria-checked`, o `DropdownMenu.RadioGroup`), con la etiqueta visible "Tema".
- Ítems de 40px de alto (44px en celular). En celular el disparador muestra solo el avatar y el menú usa el ancho disponible menos 8px por lado.
