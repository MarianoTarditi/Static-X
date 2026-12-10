# RemindersActivityScreen

Resultados de los recordatorios: cuánto ayudan a cobrar y qué pasó con cada envío.

## Anatomía

- **Métricas:** morosidad actual y cuánto bajó, mensajes enviados (entregados y leídos), cobrado dentro de las 48 h de un aviso y porcentaje que pagó por link.
- **Morosidad mensual:** línea `chart-1` con la zona desde que se activaron los recordatorios sombreada en `selected`, y abajo el promedio de antes y después.
- **Del aviso al pago:** embudo enviados → entregados → leídos → pagaron, y la efectividad de cada momento.
- **Registro de envíos:** fecha, alumno, recordatorio y resultado (Entregado, Leído, Pagó, No se pudo enviar). Los errores ofrecen la acción para corregirlos.

## Regla

"Pagó" solo cuenta pagos registrados dentro de las 48 h siguientes al aviso, por link o en recepción.
