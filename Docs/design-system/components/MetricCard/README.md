# MetricCard

Tarjeta de métrica del dashboard: un número grande con su etiqueta y su variación.

Diseñado desde el brief; no existe en el código todavía.

## Cuándo usarlo

- Socios activos, ingresos del mes, asistencias de hoy, cuotas por vencer en 7 días.
- La métrica principal de cada pantalla usa la variante de marca (`.sx-metric--brand`): degradado de marca, esquina biselada y franjas diagonales. Una sola por pantalla y siempre la primera de su fila, para que sea el ancla visual (Panel, Reportes, Control de acceso, Recordatorios, Gimnasios). El resto de las métricas de la fila van en la variante común.

## Anatomía (`.sx-metric`)

- Etiqueta de 13px con ícono de línea, en `text-muted`.
- Valor en `display` 32px, `text-strong`, números tabulares.
- Variación: flecha en `status-success-text` (sube) o `status-danger-text` (baja), el número en `text` y la comparación en `text-muted`. El color nunca va solo: siempre flecha y signo.

Lo que aporta quien lo usa: etiqueta, valor ya formateado ($ 4.812.300) y variación.
