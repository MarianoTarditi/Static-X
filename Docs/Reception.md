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

La persistencia usa la transacción serializable y el bloqueo compartido del gimnasio para coordinar pagos, cambios del gimnasio y cambios directos de ficha. Los intentos solo se agregan mediante la aplicación; no hay edición ni eliminación. La migración de SQL Server añade únicamente la tabla de auditoría y su índice; su reversión rechaza una tabla no vacía. La verificación local con SQLite y generación de SQL sin conexión no demuestra el comportamiento concurrente de SQL Server. No se aplicó la migración.

## Historial del día

`GET /api/reception/attempts` consulta los intentos registrados para la fecha actual de Buenos Aires según la fecha de negocio almacenada. Solo un administrador con membresía vigente en el gimnasio seleccionado puede consultar el historial. No requiere cuerpo ni encabezado CSRF, no modifica datos y devuelve `Cache-Control: no-store`. La autoridad de plataforma sola no concede acceso. No hay selectores de gimnasio ni fecha.

Los únicos parámetros son `page` (desde 1; predeterminado: 1) y `pageSize` (de 1 a 100; predeterminado: 20). Una página válida sin resultados devuelve `200` con `items` vacío. Una paginación inválida, incluido un desplazamiento mayor a `2147483647`, devuelve `400` con un mensaje en español. Sin sesión válida devuelve `401`; sin el rol seleccionado requerido, `403`.

```json
{
  "businessDate": "2026-11-15",
  "items": [
    {
      "studentId": 51,
      "studentName": "Ana Pérez",
      "occurredAt": "2026-11-15T12:00:00+00:00",
      "actorId": "staff-id",
      "admitted": true,
      "reason": "PaidCoverage"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

Los intentos se ordenan por hora registrada en UTC, del más reciente al más antiguo; a igual hora, figura primero el último registrado. La respuesta muestra el nombre actual de la ficha del mismo gimnasio y la decisión histórica, sin reevaluar la cobertura ni exponer el identificador global de auditoría. `totalCount` corresponde únicamente a la paginación del día y el gimnasio seleccionados.

Quedan fuera de este alcance los códigos QR, el PIN, las excepciones manuales, las clases, la automatización, las notificaciones, los informes y la interfaz web.
