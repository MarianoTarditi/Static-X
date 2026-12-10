# PlatformGymDetailScreen

Administración de la suscripción de un gimnasio, para el superadministrador.

## Anatomía

- **Encabezado:** marca, nombre, zona, alumnos activos, antigüedad y estado. "Suspender gimnasio" a la derecha (pide confirmación); en un gimnasio suspendido pasa a "Reanudar gimnasio", y en uno pendiente a "Habilitar gimnasio".
- **Cifras:** deuda actual en la tarjeta de marca, precio mensual, fin del período y pagado en el año.
- **Registrar pago:** importe y fecha de recepción, con la deuda que queda después. No acepta más que la deuda ni fechas futuras.
- **Precio mensual:** se aplica a los próximos períodos, nunca a cargos ya generados.
- **Administradores:** confirmación del correo y aceptación de la membresía.
- **Historial:** pagos, cargos, cambios de precio, habilitación, suspensión y reanudación, con quién y cuándo, y la deuda después de cada movimiento.

## Datos del backend

`GET /api/gyms/{id}/subscription`, `GET /api/gyms/{id}/administrators` y `POST /api/gyms/{id}/subscription/operations` con `Price`, `Enable`, `Suspend`, `Resume` o `Payment` y una `key` única: si la red falla, "Reintentar la misma operación" reenvía la misma key y no duplica el pago.
