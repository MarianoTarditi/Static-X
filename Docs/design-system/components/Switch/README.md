# Switch

Interruptor para activar o desactivar una configuración que se aplica en el momento.

Diseñado desde el brief; no existe en el código todavía.

## Cuándo usarlo

- Preferencias de Configuración y notificaciones: avisos de vencimiento, bloqueo automático, medios de pago.
- Si el cambio se guarda con un botón, usá Checkbox.

## Anatomía (`.sx-switch`)

- 40 × 24px. Apagado: contorno y perilla en `border-control` sobre `surface`. Encendido: fondo `primary` y perilla `on-primary`. La diferencia no depende solo del color: cambia el relleno y la posición.
- Etiqueta a la izquierda y ayuda opcional debajo; usá `role="switch"`.
