# Recepción

For computer check-in by DNI, see the [rollout guide](ReceptionDniRollout.md).

## Monthly coverage and expiry warnings

`GET` and `PUT /api/reception/settings/warning` (selected `GymAdmin`, or `Trainer` with Reception View to read and Update to write; `PUT` requires CSRF) read and set `warningDays` (0–3, default 0). With a nonzero setting, a covered ficha in the last configured days before the exclusive end is admitted with `CoverageExpiringSoon`.

Admission always requires current monthly coverage: there are no grace days, administrator exceptions, day passes or QR passes. The `RemoveReceptionExtras` migration maps historical `GracePeriod`, `AuthorizedException` and `DayPass` attempts to `PaidCoverage`, so they still count as admitted visits.

## Ingreso manual

El personal del gimnasio seleccionado puede buscar al alumno mediante `GET /api/students/roster` y consultar la ficha exacta mediante `GET /api/students/{id}/profile`. Esas consultas no registran intentos ni sustituyen la decisión del servidor.

Para registrar un intento, un administrador del gimnasio o entrenador con membresía seleccionada envía `POST /api/reception/students/{studentId}/attempts` sin cuerpo, con la cookie de sesión y el encabezado `X-CSRF-TOKEN` obtenido mediante `GET /api/account/csrf`. La ficha se identifica exclusivamente por el segmento de ruta; gimnasio, rol y actor se obtienen de la sesión. La autoridad de plataforma por sí sola no habilita la operación. Un entrenador necesita además el permiso Alta de Recepción (ver [AccessControl.md](AccessControl.md)). Todas las respuestas de recepción incluyen `Cache-Control: no-store`.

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
| `CoverageExpiringSoon` | Cobertura vigente próxima a vencer; se admite el ingreso con aviso. |

La cobertura se determina con el último pago no anulado por secuencia y con la fecha de Buenos Aires correspondiente al instante registrado en UTC. La admisión a la aplicación no interviene. Un pago nuevo permite realizar otro intento; no modifica un comprobante anterior. Cada POST válido para una ficha local registra un intento nuevo.

Una ficha inexistente o de otro gimnasio produce el mismo `404` («No se encontró al alumno.») sin registrar un intento. Un identificador entero no positivo o la falta de CSRF producen `400`; la falta de sesión, `401`; y una sesión sin el rol seleccionado requerido, `403`.

La persistencia usa la transacción serializable y el bloqueo compartido del gimnasio para coordinar pagos, cambios del gimnasio y cambios directos de ficha. Los intentos solo se agregan mediante la aplicación; no hay edición ni eliminación. La migración de SQL Server añade únicamente la tabla de auditoría y su índice; su reversión rechaza una tabla no vacía. La verificación local con SQLite y generación de SQL sin conexión no demuestra el comportamiento concurrente de SQL Server. No se aplicó la migración.

## Historial del día

`GET /api/reception/attempts` consulta los intentos registrados para la fecha actual de Buenos Aires según la fecha de negocio almacenada. Puede consultarlo un administrador, o un entrenador con el permiso Consultar de Recepción, con membresía vigente en el gimnasio seleccionado. No requiere cuerpo ni encabezado CSRF, no modifica datos y devuelve `Cache-Control: no-store`. La autoridad de plataforma sola no concede acceso. No hay selectores de gimnasio ni fecha.

Los únicos parámetros son `page` (desde 1; predeterminado: 1) y `pageSize` (de 1 a 100; predeterminado: 20). Una página válida sin resultados devuelve `200` con `items` vacío. Una paginación inválida, incluido un desplazamiento mayor a `2147483647`, devuelve `400` con un mensaje en español. Sin sesión válida devuelve `401`; sin el rol seleccionado requerido, `403`.

```json
{
  "businessDate": "2026-11-15",
  "items": [
    {
      "id": 123,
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

Los intentos se ordenan por hora registrada en UTC, del más reciente al más antiguo; a igual hora, figura primero el último registrado. La respuesta muestra el nombre actual de la ficha y la decisión original. `totalCount` corresponde al día y gimnasio seleccionados.

## Daily decision summary

`GET /api/reception/summary` returns read-only decision counts for the selected gym's current Buenos Aires business date. It accepts no body, gym selector, date selector or pagination. Like history, it requires a live selected GymAdmin membership, or a Trainer one with Reception View, with its exact persisted revision; platform authority alone grants no access. It requires no CSRF header and retains the existing reception `Cache-Control: no-store` policy. Missing authentication returns `401`; insufficient or stale selected authority is rejected, never returned as an empty summary.

```json
{
  "businessDate": "2026-11-15",
  "totalAttempts": 12,
  "admittedAttempts": 7,
  "coverageExpiredDenials": 2,
  "inactiveStudentDenials": 1,
  "noPaymentDenials": 1,
  "coverageNotStartedDenials": 1
}
```

`admittedAttempts` counts new admissions (`PaidCoverage` and `CoverageExpiringSoon`). Each denial field counts its matching persisted reason. Repeated attempts count separately. An empty day returns zero counts.

Authorization and the aggregates are separate reads; the summary is not an immutable cash closing.

## Historical admitted-visit report

`GET /api/reception/report?from=2026-11-14&to=2026-11-15` returns admitted visits per stored Buenos Aires business date, an hourly breakdown and comparison with the immediately preceding equal-length period. Both dates are required in exact `YYYY-MM-DD` format; bounds are inclusive, ordered and limited to 1–366 days. Missing, malformed, reversed or longer ranges return `400` with a safe Spanish message. The complete preceding period must fit within `DateOnly`: a request whose preceding start would fall before `0001-01-01` also returns `400`, without clipping the comparison. Dates are not silently clamped to today: future dates are allowed and show only persisted facts, normally zero. The endpoint accepts no gym selector or body and requires no CSRF header. Existing reception `Cache-Control: no-store` handling applies.

```json
{
  "from": "2026-11-14",
  "to": "2026-11-15",
  "totalAdmittedVisits": 7,
  "days": [
    { "businessDate": "2026-11-14", "admittedVisits": 0 },
    { "businessDate": "2026-11-15", "admittedVisits": 7 }
  ],
  "previousFrom": "2026-11-12",
  "previousTo": "2026-11-13",
  "previousTotalAdmittedVisits": 10,
  "admittedVisitsChange": -3,
  "hours": [
    { "hour": 0, "admittedVisits": 0 },
    { "hour": 1, "admittedVisits": 0 },
    { "hour": 2, "admittedVisits": 0 },
    { "hour": 3, "admittedVisits": 0 },
    { "hour": 4, "admittedVisits": 0 },
    { "hour": 5, "admittedVisits": 0 },
    { "hour": 6, "admittedVisits": 0 },
    { "hour": 7, "admittedVisits": 0 },
    { "hour": 8, "admittedVisits": 0 },
    { "hour": 9, "admittedVisits": 5 },
    { "hour": 10, "admittedVisits": 0 },
    { "hour": 11, "admittedVisits": 0 },
    { "hour": 12, "admittedVisits": 0 },
    { "hour": 13, "admittedVisits": 0 },
    { "hour": 14, "admittedVisits": 0 },
    { "hour": 15, "admittedVisits": 0 },
    { "hour": 16, "admittedVisits": 0 },
    { "hour": 17, "admittedVisits": 0 },
    { "hour": 18, "admittedVisits": 2 },
    { "hour": 19, "admittedVisits": 0 },
    { "hour": 20, "admittedVisits": 0 },
    { "hour": 21, "admittedVisits": 0 },
    { "hour": 22, "admittedVisits": 0 },
    { "hour": 23, "admittedVisits": 0 }
  ]
}
```

The report counts persisted admissions, including historical admissions under the retired rules. Repeated visits by the same student count separately; denied attempts and QR requests without a persisted admission do not count. The response contains no gym, student, actor, attempt or pass identifiers. Later payments or ficha changes do not rewrite admission history. Days are returned in ascending order, exactly once each, including zero-filled dates. `totalAdmittedVisits` is the sum of the daily series, using a 64-bit period total.

### Comparison and hour fields

| Field | Meaning |
| --- | --- |
| `previousFrom`, `previousTo` | Inclusive immediately preceding bounds: for `N = to - from + 1` days, `previousFrom = from - N`, `previousTo = from - 1`. |
| `previousTotalAdmittedVisits` | Persisted admitted visits over those preceding business dates; zero when empty. |
| `admittedVisitsChange` | Signed absolute-count difference, `totalAdmittedVisits - previousTotalAdmittedVisits`; not the magnitude or a percentage. A zero base requires no special case. |
| `hours` | Exactly 24 ascending entries, hours 0–23, zero-filled across the requested current period only. `admittedVisits` uses a 64-bit count. |
| `weekdayHours` | Exactly 168 entries in ISO weekday order (Monday = 1, Sunday = 7), then hour 0–23. Each entry has `isoWeekday`, `hour`, `admittedVisits`, `dateCount`, and `averageAdmittedVisits`. The average divides by every occurrence of that weekday in the selected range, including dates with no activity, and is `null` when the weekday is absent. |

No percentage field is included. Period membership continues to use stored `BusinessDate`; hour classification uses persisted UTC `OccurredAt` converted through the same canonical `America/Argentina/Buenos_Aires` zone as reception and coverage. It does not infer the hour from the stored date or assume a permanent UTC offset. During historical clock changes, repeated local hours are combined and skipped hours contribute no visits.

The report requires a live selected GymAdmin membership, or a Trainer one with Reception View, and exact persisted revision, using the same gym-enabled, role, acceptance, membership-enabled, blocking and suspension predicate as daily reads. Each of its three sequential reads (current daily counts, preceding daily counts and current hourly counts) includes that same authority query in its own statement: no authority row is rejected, while an authorized empty period becomes a zero-filled result. Platform authority alone grants no access. Authentication failures retain `401`; insufficient or stale selected authority is rejected rather than reported as zero. No transactionally frozen cross-statement snapshot is promised: concurrent admissions can cause daily and hourly totals to differ during a request. No overlapping operations share the context.

DAL filters by gym, bounded stored `BusinessDate` and admitted reason, then groups daily counts in SQL, returning at most 366 rows per period. BLL validates independently and fills the current daily series. The weekday comes from the stored business date. The 24-hour totals roll up the same counts used for the weekday grid. No schema or migration changes are needed. Activity/payment-method attribution, unique-attendee counts, occupancy, retention, percentage change and fabricated historical backfill remain out of scope.

### Provider-aware hourly aggregation and tradeoffs

BLL inspects the installed canonical zone's adjustment rules over a conservative two-day envelope around the requested bounds. Only when no overlapping rule changes the base/daylight offset and the base offset is a whole number of hours does it certify a UTC-day anchor for SQL aggregation. SQL Server and SQLite group the stored business date and UTC hour, returning at most 24 aggregate rows per date with 64-bit counts (or an authorized empty sentinel). SQLite extracts the hour from the stored ISO UTC text. BLL's supplied zone selector converts each UTC-hour representative to the local hour. This path relies on the existing reception writer's UTC timestamp/business-date invariant.

For historical adjustment-rule ranges, non-whole-hour offsets, calendar extremes or other providers, DAL streams only stored business dates and instants from the selected period through an authority-bound query. It keeps 168 counters and does not truncate results. This fallback transfers one date and timestamp per admitted visit, so work and network traffic scale with the visit count even though application aggregation memory is fixed. Runtime provider equivalence and historical transition cases remain unverified.

Contract inventories include the new DTOs, action and response fields. Only solution compilation is authorized for this slice; functional tests, generated SQL inspection and SQL Server execution/translation verification remain deferred. Compilation does not establish runtime query behavior.
