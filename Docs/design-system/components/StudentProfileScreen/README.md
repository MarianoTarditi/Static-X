# StudentProfileScreen

Ficha del alumno con la pestaña Pagos abierta.

## Anatomía

- **Encabezado:** avatar grande con el degradado, nombre en `heading-32`, email, entrenador y antigüedad; badges de ficha, cuota y uso de la app. Acciones: Editar ficha, Registrar pago y menú (desactivar o reactivar ficha).
- **Pestañas:** Resumen, Pagos, Rutina, Cuenta y acceso.
- **Cobertura:** tarjeta de marca con "Cubierta hasta", días que quedan y barra del ciclo de 30 días.
- **Resumen:** tarifa vigente, último pago, medio y total del año.
- **Historial:** número, fecha de pago y quién lo registró, período cubierto, medio, monto y estado. Los pagos anulados quedan visibles, tachados, con el motivo.

## Datos del backend

`GET /api/payments/students/{id}` (historial con anulados y auditoría) y `GET /api/payments/prices` (tarifa). El monto nunca se edita a mano: lo fija la tarifa vigente.
