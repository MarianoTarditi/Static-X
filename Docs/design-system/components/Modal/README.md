# Modal

Diálogo sobre la pantalla para confirmar una acción o completar un formulario corto.

Diseñado desde el brief; no existe en el código todavía.

## Cuándo usarlo

- Confirmaciones con resumen: registrar pago, dar de baja, bloquear acceso.
- Formularios de 1 a 4 campos. El alta de socio (formulario por pasos) va en página propia.

## Anatomía

- Velo `overlay`; panel `surface` de hasta 480px, `radius-md`, `shadow-lg`.
- Título en `display` 24px y subtítulo en `text-muted`; botón de cerrar arriba a la derecha.
- Resumen con `.sx-summary`: etiqueta a la izquierda y valor a la derecha, tabular.
- Pie en `background` con las acciones a la derecha: secundaria y después primaria (o Peligro si es destructiva).

Atrapá el foco adentro, cerrá con Esc y devolvé el foco al botón que lo abrió.
