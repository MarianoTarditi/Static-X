# PaymentsScreen

Cobros del gimnasio: lo que entró hoy y en el mes, lo que falta cobrar y el cierre de caja de recepción.

## Anatomía

- **Métricas:** cobrado hoy, cobrado en el mes (la métrica de marca), deuda vencida con acceso a mandar el link y lo que vence en 7 días.
- **Pagos:** tabla con recibo, alumno (y quién registró), hora, medio y monto. Filtro por período (Hoy, el mes, Anulados), búsqueda por alumno o N° de recibo y por medio. El menú de cada fila tiene Ver recibo, Reenviar por WhatsApp, Imprimir y Anular pago (en rojo, abre la confirmación de FeedbackStatesScreen).
- **Caja de hoy:** total por medio, el efectivo contado y si coincide, y "Cerrar caja". Si no coincide, pide una explicación pero no bloquea.
- **Cierres anteriores:** quién cerró, a qué hora, total y si coincidió.
