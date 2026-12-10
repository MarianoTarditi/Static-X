# DatePicker

Selector de fecha o rango de fechas en formato DD/MM/AAAA.

Diseñado desde el brief; no existe en el código todavía.

## Cuándo usarlo

- Fecha única: vencimientos, fecha de pago, apto médico.
- Rango: historial de pagos y reportes.
- El campo acepta escribir la fecha a mano; el calendario es una ayuda.

## Anatomía (`.sx-cal`)

- Semana de lunes a domingo, encabezado del mes en `display`.
- Hoy: contorno de 1px en `primary`. Extremos del rango: fondo `primary`, texto `on-primary`. Días intermedios: `selected`.
- Días de otros meses en `text-muted`.
- Panel en `surface` con `shadow-md` y `radius-md`.

Lo que aporta quien lo usa: valor, mínimo y máximo, y si es fecha única o rango.
