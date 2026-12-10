# RemindersScreen

Configuración de los recordatorios de cuota por WhatsApp.

## Anatomía

- **Estado de la conexión:** número del gimnasio conectado, en verde, junto a "Enviarme una prueba" y "Guardar cambios".
- **Cuándo se envían:** tres momentos con su interruptor: 3 días antes, el día del vencimiento y cuota vencida (2 días después, repite cada 5, máximo 3). Cada uno muestra la hora y cuántos mensajes salen por mes. El elegido abre su mensaje.
- **Mensaje:** editor con variables resaltadas (`{nombre}`, `{gimnasio}`, `{monto}`, `{vencimiento}`, `{dias_de_atraso}`, `{link_de_pago}`), contador y estado de aprobación de la plantilla.
- **Link de pago:** Mercado Pago (se acredita solo) o alias para transferir (lo confirma recepción).
- **Reglas de envío:** horario, domingos y feriados, frenar apenas paga y fichas inactivas.
- **Vista previa:** chat de WhatsApp con datos reales del alumno, la tarjeta del link y la confirmación automática del pago.

## Pendiente de backend

Todo: no hay integración con WhatsApp ni pagos online todavía.
