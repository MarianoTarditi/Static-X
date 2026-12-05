# Recepción manual

El personal del gimnasio seleccionado puede buscar al alumno mediante `GET /api/students/roster` y consultar la ficha exacta mediante `GET /api/students/{id}/profile`. Esas consultas no registran intentos ni sustituyen la decisión del servidor.

Para registrar un intento, un administrador del gimnasio o entrenador con membresía seleccionada envía `POST /api/reception/students/{studentId}/attempts` sin cuerpo, con la cookie de sesión y el encabezado `X-CSRF-TOKEN` obtenido mediante `GET /api/account/csrf`. La ficha se identifica exclusivamente por el segmento de ruta; gimnasio, rol y actor se obtienen de la sesión. La autoridad de plataforma por sí sola no habilita la operación. Todas las respuestas de recepción incluyen `Cache-Control: no-store`.

Una ficha local existente devuelve `200 OK` tanto si se admite como si se deniega el ingreso. La respuesta es el comprobante de la operación registrada; no existe una URL para consultarlo posteriormente.

```json
{
  "id": 42,
  "gymId": 7,
  "studentId": 51,
  "actorId": "staff-id",
  "occurredAt": "2026-11-15T12:00:00+00:00",
  "businessDate": "2026-11-15",
  "admitted": true,
  "reason": "PaidCoverage"
}
```

| Código | Decisión |
| --- | --- |
| `InactiveStudent` | Ficha inactiva; se deniega el ingreso aunque exista un pago. |
| `NoPayment` | No hay ningún pago sin anular. |
| `CoverageNotStarted` | La cobertura aún no comenzó. |
| `CoverageExpired` | La cobertura venció; el último día válido es el anterior al fin exclusivo. |
| `PaidCoverage` | Ficha activa con cobertura pagada y comenzada; se admite el ingreso. |

La cobertura se determina con el último pago no anulado por secuencia y con la fecha de Buenos Aires correspondiente al instante registrado en UTC. La admisión a la aplicación no interviene. Un pago nuevo permite realizar otro intento; no modifica un comprobante anterior. Cada POST válido para una ficha local registra un intento nuevo.

Una ficha inexistente o de otro gimnasio produce el mismo `404` («No se encontró al alumno.») sin registrar un intento. Un identificador entero no positivo o la falta de CSRF producen `400`; la falta de sesión, `401`; y una sesión sin el rol seleccionado requerido, `403`.

La persistencia usa la transacción serializable y el bloqueo compartido del gimnasio para coordinar pagos, cambios del gimnasio y cambios directos de ficha. Los intentos solo se agregan mediante la aplicación; no hay edición, listado ni eliminación. La migración de SQL Server añade únicamente la tabla de auditoría y su índice; su reversión rechaza una tabla no vacía. La verificación local con SQLite y generación de SQL sin conexión no demuestra el comportamiento concurrente de SQL Server. No se aplicó la migración.

Quedan fuera de este alcance los códigos QR, el PIN, las excepciones manuales, las clases, la automatización, las notificaciones, los informes y la interfaz web.
