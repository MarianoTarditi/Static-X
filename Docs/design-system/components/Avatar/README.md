# Avatar

Foto o iniciales de un socio o entrenador.

Diseñado desde el brief; no existe en el código todavía.

## Tamaños

- `sm` 32px: tablas y listas.
- Base 40px: menús y encabezados de tarjeta.
- `lg` 64px: check-ins recientes.
- `xl` 96px: ficha del socio y respuesta de check-in.

## Reglas

- Con foto: `<img>` dentro de `.sx-avatar`, recortada al círculo. Sin foto: dos iniciales en `text-strong` sobre `selected`.
- Punto de estado opcional (`.sx-avatar-status`) en `status-success` o `status-danger`, siempre acompañado de texto en otro lugar.
- Grupo (`.sx-avatar-group`): hasta 3 avatares y un "+N".
