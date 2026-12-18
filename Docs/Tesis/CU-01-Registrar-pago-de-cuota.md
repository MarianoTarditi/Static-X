# CU-01 — Registrar pago de cuota del alumno

Caso de uso CORE de Static-X. Estado: especificación inicial basada en la implementación existente (auditoría del 15/12/2026, rama `thesis/core-use-cases`).

> **Tarifa única.** Desde el 17/12/2026 el cobro usa solo la tarifa general del gimnasio. Se eliminaron los precios por plan, la matrícula y el descuento por efectivo; las filas de precios por plan quedan en la base pero se ignoran, y los pagos históricos pueden seguir mostrando esos datos. La versión anterior se conserva en la rama de respaldo `archive/plan-prices-enrollment`.

## 1. Ficha del caso de uso

| Campo | Valor |
| --- | --- |
| Identificador | CU-01 |
| Nombre | Registrar pago de cuota del alumno |
| Actor principal | Personal del gimnasio: Administrador del gimnasio (GymAdmin) o Profesor (Trainer) |
| Actores secundarios | Alumno (consulta su comprobante y su cobertura); Recepción (usa la cobertura para admitir el ingreso) |
| Objetivo | Registrar el cobro manual de la cuota mensual de un alumno, extender su cobertura y emitir el comprobante correspondiente |
| Alcance | Sistema Static-X (API + aplicación web) |
| Nivel | Objetivo de usuario |
| Disparador | El alumno abona su cuota en el mostrador del gimnasio |
| Prioridad | CORE |

### Precondiciones

1. El actor inició sesión y tiene seleccionada una membresía activa como Administrador o Profesor del gimnasio.
2. El alumno existe, pertenece al mismo gimnasio y su ficha está activa.
3. El gimnasio tiene una tarifa general vigente a la fecha de pago. Es única para todos los alumnos, sin importar el plan asignado.

### Postcondiciones de éxito

1. Queda persistido un pago válido, inmutable, con importe en centavos de ARS, medio de pago, fecha de pago, operador y período cubierto.
2. La cobertura del alumno se extiende 30 días desde el fin de la cobertura anterior, o desde la fecha de pago si la cobertura estaba vencida.
3. Se incrementa la revisión de pagos del alumno, lo que invalida cualquier vista previa anterior.
4. El comprobante queda disponible para el personal y para el alumno.
5. A partir de ese momento, Recepción admite el ingreso del alumno mientras la cobertura esté vigente.

### Postcondiciones de fracaso

No se registra ningún pago y la cobertura del alumno no cambia.

## 2. Flujo principal

1. El actor abre la pantalla de Pagos (o la ficha del alumno, el panel de inicio o el ingreso manual de Recepción) y elige **Registrar pago**.
2. El sistema muestra el buscador de alumnos.
3. El actor busca y selecciona al alumno.
4. El actor indica la fecha de pago (por defecto, hoy) y el medio de pago (efectivo, transferencia o tarjeta).
5. El sistema calcula la vista previa: importe (la tarifa general vigente a la fecha de pago) y período que se extiende. El importe nunca lo ingresa el actor.
6. El sistema emite un token de vista previa protegido que vincula gimnasio, alumno, operador, revisión, importe, fechas y medio de pago.
7. El actor revisa los datos y confirma el pago.
8. El sistema vuelve a validar las condiciones bajo bloqueo del gimnasio, compara los términos con el token y registra el pago de forma atómica e idempotente.
9. El sistema muestra la confirmación "Pago registrado" con acceso al comprobante.
10. El actor abre o imprime el comprobante.

## 3. Flujos alternativos y de excepción

| Id | Paso | Condición | Respuesta del sistema |
| --- | --- | --- | --- |
| A1 | 4 | La fecha de pago es futura o anterior al último pago válido | Rechaza la vista previa (400) y muestra un mensaje de validación |
| A2 | 5 | No existe tarifa general vigente a la fecha de pago | Rechaza la vista previa (409); el actor debe configurar la tarifa |
| A3 | 3–5 | La ficha del alumno está inactiva | Rechaza la operación (409) |
| A4 | 8 | Otro operador registró o anuló un pago, cambió la tarifa general o cambió el día, después de la vista previa | Rechaza la confirmación (409) y la aplicación recalcula la vista previa automáticamente |
| A5 | 8 | La confirmación se reenvía con la misma clave de idempotencia (doble clic, reintento de red) | Devuelve el pago original, sin duplicarlo |
| A6 | 8 | La misma clave de idempotencia llega con datos distintos | Rechaza la operación (409) |
| A7 | 3 | El alumno no pertenece al gimnasio seleccionado | Responde 404 sin revelar datos de otro gimnasio |
| A8 | Cualquiera | La sesión o la membresía ya no son válidas, o falta el token CSRF | Rechaza la operación (401/403) |
| E1 | Posterior | Se registró un pago por error | El Administrador anula **solo el último** pago válido indicando un motivo; queda auditado, la cobertura vuelve al estado anterior y se notifica a los administradores |

## 4. Reglas de negocio

| Id | Regla |
| --- | --- |
| RN-01 | Los importes se manejan en centavos de ARS (enteros); la tarifa admite de 1 a 10.000.000.000 centavos. |
| RN-02 | El importe es siempre la tarifa general del gimnasio vigente a la fecha de pago, igual para todos los alumnos. El plan asignado no modifica el precio y los precios por plan cargados antes del cambio se ignoran. |
| RN-03 | No hay matrícula ni descuento por pago en efectivo: el medio de pago no altera el importe. Los pagos históricos pueden conservar esos datos y se muestran tal como se registraron. |
| RN-04 | Cada pago extiende 30 días corridos. Si la cobertura estaba vigente, la extensión empieza al final de la anterior; si estaba vencida, en la fecha de pago. |
| RN-05 | Las fechas de negocio se calculan en la zona horaria America/Argentina/Buenos_Aires. |
| RN-06 | La cobertura figura "Por vencer" cuando faltan 8 días o menos para su fin. |
| RN-07 | Los pagos son inmutables; solo se puede anular el último pago válido, con motivo obligatorio (1 a 500 caracteres). |
| RN-08 | Solo el Administrador puede anular pagos y configurar tarifas; el Profesor puede registrar y consultar. |
| RN-09 | El alumno solo ve sus propios pagos y comprobantes, sin datos de auditoría interna. |

## 5. Diagramas

### 5.1 Casos de uso

```mermaid
flowchart LR
  admin([Administrador del gimnasio])
  trainer([Profesor])
  student([Alumno])
  reception([Recepción])

  subgraph Static-X
    cu01((CU-01 Registrar pago de cuota))
    preview((Calcular vista previa))
    receipt((Consultar comprobante))
    void((Anular último pago))
    access((Controlar acceso))
  end

  admin --- cu01
  trainer --- cu01
  cu01 -. include .-> preview
  cu01 -. extend .-> receipt
  admin --- void
  student --- receipt
  reception --- access
  access -. usa cobertura .-> cu01
```

### 5.2 Secuencia del flujo principal

```mermaid
sequenceDiagram
  actor Op as Operador
  participant UI as Web (RegisterPaymentModal)
  participant API as PaymentsController
  participant BLL as PaymentService
  participant DAL as PaymentRepository
  participant DB as SQL Server

  Op->>UI: Selecciona alumno, fecha y medio
  UI->>API: POST /api/payments/students/{id}/preview
  API->>BLL: PreviewAsync(gym, actor, request)
  BLL->>DAL: SnapshotAsync(gym, student)
  DAL->>DB: Alumno, último pago, tarifa vigente
  DB-->>DAL: Snapshot
  DAL-->>BLL: Snapshot
  BLL-->>API: PaymentPreviewResponse + previewToken
  API-->>UI: 200 vista previa
  Op->>UI: Confirma
  UI->>API: POST /api/payments/students/{id} (token, idempotencyKey)
  API->>BLL: RegisterAsync
  BLL->>BLL: Valida token y recalcula términos
  BLL->>DAL: RegisterAsync(payment, revision, today)
  DAL->>DB: Transacción + bloqueo del gimnasio + CAS de revisión + INSERT
  DB-->>DAL: Pago persistido
  DAL-->>BLL: Payment
  BLL-->>API: PaymentResponse
  API-->>UI: 201 Created
  UI-->>Op: "Pago registrado" + comprobante
```

### 5.3 Clases del dominio

```mermaid
classDiagram
  class Gym {
    int Id
  }
  class Student {
    int Id
    int GymId
    bool IsActive
    long PaymentRevision
  }
  class GymPlan {
    long Id
    string Name
  }
  class StudentGymPlan
  class GymPassPrice {
    long Id
    long AmountCents
    DateOnly EffectiveFrom
  }
  class Payment {
    long Id
    int Sequence
    DateOnly PaidOn
    PaymentMethod Method
    long AmountCents
    DateOnly CoverageStart
    DateOnly ExtensionStart
    DateOnly CoverageEndExclusive
    string IdempotencyKey
    DateTimeOffset? VoidedAt
    string? VoidReason
  }
  class PaymentMethod {
    <<enumeration>>
    Cash
    Transfer
    Card
  }

  Gym "1" --> "*" Student
  Gym "1" --> "*" GymPlan
  Gym "1" --> "*" GymPassPrice
  Student "1" --> "0..1" StudentGymPlan
  StudentGymPlan --> "1" GymPlan
  Student "1" --> "*" Payment
  Payment --> "1" GymPassPrice
  Payment --> "0..1" Payment : pago anterior
  Payment --> PaymentMethod
```

### 5.4 Estados

```mermaid
stateDiagram-v2
  direction LR
  state "Pago" as P {
    [*] --> Valido : registrar
    Valido --> Anulado : anular (solo el último)
    Anulado --> [*]
  }
```

```mermaid
stateDiagram-v2
  direction LR
  [*] --> SinPagos
  SinPagos --> Vigente : primer pago
  Vigente --> PorVencer : faltan 8 días o menos
  PorVencer --> Vencida : fin de cobertura
  PorVencer --> Vigente : nuevo pago
  Vencida --> Vigente : nuevo pago
  Vigente --> Vigente : nuevo pago
```

## 6. Criterios de aceptación

| Id | Dado | Cuando | Entonces |
| --- | --- | --- | --- |
| CA-01 | Un alumno activo con tarifa vigente y cobertura vencida | El Administrador registra un pago en efectivo hoy | Se crea el pago, la cobertura va de hoy a hoy + 30 días y el alumno figura "Al día" |
| CA-02 | Un alumno con cobertura vigente hasta el día 10 | Se registra un pago el día 5 | La extensión empieza el día 10, sin perder días |
| CA-03 | Un alumno con plan asignado y un precio por plan heredado en la base | Se registra un pago | El importe es la tarifa general vigente; el precio por plan se ignora |
| CA-04 | Una vista previa calculada | Otro operador registra un pago para el mismo alumno antes de confirmar | La confirmación se rechaza y la vista previa se recalcula |
| CA-05 | Una confirmación enviada | Se reenvía con la misma clave de idempotencia | Existe un solo pago |
| CA-06 | Un pago registrado | El alumno abre "Mis pagos" | Ve el pago y su comprobante, sin datos de auditoría |
| CA-07 | Un alumno con cobertura vigente | Se presenta en Recepción | Se admite el ingreso |
| CA-08 | El último pago anulado y sin cobertura anterior vigente | El alumno se presenta en Recepción | Se rechaza el ingreso por falta de pago |
| CA-09 | Un Profesor con sesión iniciada | Intenta anular un pago | La operación se rechaza (403) |

## 7. Trazabilidad con la implementación

| Elemento | Ubicación |
| --- | --- |
| Endpoints del personal | `src/Static_X.API/Controllers/PaymentsController.cs` |
| Endpoints del alumno | `src/Static_X.API/Controllers/StudentPaymentsController.cs` |
| Reglas de negocio | `src/Static_X.BLL/Services/PaymentService.cs`, `PaymentCoveragePolicy` |
| Persistencia | `src/Static_X.DAL/Repositories/Implementations/PaymentRepository.cs` |
| Entidades | `src/Static_X.Entity/Entities/Payment.cs`, `GymPassPrice` |
| Control de cobertura | `src/Static_X.API/Middleware/PaymentAccessMiddleware.cs` |
| Interfaz web | `src/Static_X.Web/src/features/payments/` (`RegisterPaymentModal`, `ReceiptScreen`, `VoidPaymentModal`) |
| Prueba de punta a punta del CU | `tests/Static_X.Tests/FeePaymentEndToEndTests.cs` (`CU01_PreviewRegisterReceiptOwnHistoryAdmitVoidAndDenyAgain`) |
| Pruebas | `tests/Static_X.Tests/PaymentHttpTests.cs` (incluye `PlanStudent_IsChargedGeneralTariffIgnoringLegacyPlanPriceAndStalePreviewAfterTariffChangeIsRejected`), `PaymentServiceTests.cs`, `PaymentRepositoryTests.cs`, `PaymentConcurrencyTests.cs`; `src/Static_X.Web/src/test/payments*.test.tsx` |

## 8. Brechas para considerar el CU completo

### Imprescindibles

1. ~~Aplicar y validar las migraciones de pagos, planes y tarifas en la base de demostración.~~ **Resuelto:** `Static-Xdb` tiene aplicadas las 61 migraciones, hasta `AddFeeReminderDelivery` (verificado el 15/12/2026).
2. ~~Prueba de punta a punta del flujo: vista previa → registro → comprobante → Recepción admite → anulación → Recepción rechaza.~~ **Resuelto:** `FeePaymentEndToEndTests` recorre el flujo completo solo por HTTP, incluido "Mis pagos" y que el entrenador no puede anular.
3. ~~Mensajes de error específicos en español para "sin tarifa", "alumno inactivo", "fecha anterior al último pago" y "vista previa desactualizada".~~ **Resuelto:** cada rechazo devuelve un `type` propio (`urn:static-x:payment-*`) y la interfaz muestra un mensaje específico.
4. ~~Corregir el período del comprobante: debe mostrar el inicio de la extensión (`extensionStart`).~~ **Resuelto:** el comprobante expone `extensionStart` y la interfaz muestra el período desde esa fecha.

### Recomendadas

5. Mostrar la tarifa aplicada en la vista previa y en el historial.
6. ~~Mostrar en la ficha la tarifa del plan del alumno.~~ **Descartado:** se usa una única tarifa general.
7. Endpoint de cobertura por alumno para el personal, en lugar de calcularla en el navegador.
8. Buscador de alumnos paginado y con filtro de inactivos en el servidor.
9. ~~Responder 404 al anular un pago de otro alumno.~~ **Resuelto:** un pago de otro alumno, de otro gimnasio o inexistente responde 404; 409 queda solo para un pago propio que no es el último válido.
10. Paginación en "Mis pagos".
11. Pruebas faltantes: pagos recientes y la confirmación desactualizada en la interfaz.

### Opcionales

12. Mostrar el nombre del operador en el historial.
13. Comprobante en PDF.
