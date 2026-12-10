# RegisterPaymentScreen

Registro de un pago en dos pasos: revisar y confirmar, y comprobante.

## Flujo

1. **Revisar:** alumno con su estado, fecha de pago (puede ser pasada, nunca futura), medio de pago como tarjetas de opción (efectivo, transferencia, tarjeta) y el cálculo: tarifa vigente, período que cubre y nuevo vencimiento. Si la cuota estaba vencida, el período arranca el día del pago; si no, se suma al vencimiento actual.
2. **Comprobante:** confirmación con número, medio, período, quién lo registró y el total en `display`.

## Datos del backend

Paso 1 = `POST /api/payments/students/{id}/preview` (devuelve monto, período y `previewToken`). Confirmar = `POST /api/payments/students/{id}` con el token y una `idempotencyKey`, así un doble clic no cobra dos veces.

## Reglas

- El botón de confirmar repite el monto: "Confirmar pago de $ 42.000".
- Desde el panel o el listado, el alumno llega preelegido: cobrar una cuota toma dos clics.
