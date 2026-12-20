# CU-02 — Armar y publicar rutina asistida por IA

> **Estado: diferido (17/12/2026).** La integración con IA se quitó de `thesis/core-use-cases` en el commit `fd7dcc4`; por ahora solo quedan las rutinas manuales. El código completo está en la rama `archive/routine-ai`, y la tabla `RoutineAiSuggestions` y su migración siguen en el esquema. Para restaurarla: `git revert fd7dcc4`.

> **Actualización (20/12/2026, aprobada por el usuario).** La autoría y aprobación de rutinas pasa del Profesor al **personal del gimnasio**: un Administrador del gimnasio (GymAdmin) o un Profesor con membresía seleccionada, vigente y del mismo gimnasio. La regla «aprobada por el Profesor» pasa a ser «aprobada por el personal». Donde este documento dice «Profesor» como actor, léase «Profesor o Administrador del gimnasio». El alcance usa `TrainerCoachingScope.LiveStaffStudents`; los nombres heredados (`trainerId`) se conservan por compatibilidad y pueden contener el identificador de un Administrador. La autoridad de plataforma sola no otorga acceso.

**Estado: especificación aprobada, implementación automatizada y migración aplicada a la base de desarrollo; verificación manual pendiente.** La publicación manual y el seguimiento del alumno se preservan.

## 1. Ficha

| Campo | Descripción |
| --- | --- |
| Objetivo | Reducir el tiempo de preparación de una rutina sin delegar al generador la decisión de publicarla. |
| Actor principal | Profesor asignado al alumno dentro del gimnasio seleccionado. |
| Actores secundarios | Alumno, que consulta la rutina publicada; proveedor externo, solo si se habilita la generación remota. |
| Disparador | El Profesor elige **Generar borrador con IA** en el editor de rutinas. |
| Precondiciones | Sesión vigente como Profesor, asignación vigente al alumno, gimnasio habilitado y protección CSRF en las escrituras. No se requiere una rutina previa. |
| Postcondición de éxito | Se publica el contenido revisado por el Profesor con una nueva revisión y la sugerencia queda `Applied`, en una sola transacción. |
| Garantía ante fallo o abandono | No se modifica la rutina publicada ni su progreso. Si una publicación falla con una sugerencia todavía abierta, el intento no cambia su estado. |
| Fuera de alcance | Publicación automática, diagnóstico o asesoramiento médico, historial de borradores en la interfaz y cambios al seguimiento del alumno. |

## 2. Flujo principal

1. El Profesor abre el editor del alumno. El sistema carga la rutina publicada, si existe, y conserva su revisión como precondición de publicación.
2. El Profesor solicita un borrador. Indica objetivo (fuerza, hipertrofia, pérdida de grasa, resistencia o salud general), nivel, días semanales, duración por sesión, equipamiento, restricciones funcionales e indicaciones adicionales.
3. El sistema verifica el alcance del Profesor, valida y normaliza el pedido y lo pasa a la estrategia de generación configurada. No mantiene una transacción de escritura abierta mientras espera al proveedor.
4. El sistema valida el borrador con las reglas de publicación, vuelve a verificar el alcance y guarda la sugerencia como `Generated`. Devuelve su identificador, el borrador sin revisión y su procedencia.
5. Si hay cambios sin guardar, el editor pide confirmación antes de sustituirlos. Si el Profesor acepta, carga el contenido en el mismo editor y muestra un aviso de revisión. Con Gemini: «Borrador generado con IA. Revisalo y ajustalo antes de publicar». Con la estrategia local, el aviso identifica la plantilla y no la presenta como salida de IA.
6. El Profesor revisa y edita el contenido, y elige **Publicar**. El editor envía el contenido revisado, `expectedRevision` y `aiSuggestionId` al `PUT` existente.
7. El sistema verifica alcance, estado y revisión dentro de la transacción existente. Publica el contenido enviado por el Profesor y registra la nueva revisión en la sugerencia `Applied`.
8. El alumno consulta la rutina publicada y marca su progreso por revisión mediante el flujo vigente, sujeto a las reglas de acceso existentes.

## 3. Flujos alternativos y de excepción

| ID | Situación | Resultado |
| --- | --- | --- |
| A1 | Generación remota desactivada | Se usa la plantilla local sin red. Sigue siendo un borrador que exige revisión y publicación explícita. |
| A2 | El Profesor no acepta reemplazar cambios locales | El editor conserva su contenido y su revisión. La sugerencia nueva no se aplica ni se vincula a una publicación del borrador anterior. |
| A3 | El Profesor descarta el borrador | El sistema cierra la sugerencia como `Discarded` (`204`) sin publicar. El editor vuelve a mostrar la versión publicada o un editor vacío si no existe. |
| E1 | Proveedor no disponible o tiempo de espera agotado | `503`, `urn:static-x:routine-ai-unavailable`. No se guarda una sugerencia ni se cambia el editor. La publicación manual sigue disponible. |
| E2 | Rechazo del modelo o borrador inválido | `422`, `urn:static-x:routine-ai-declined`. No se persiste el resultado ni se muestra la respuesta cruda. |
| E3 | Límite de generación superado | `429`. No se llama al generador ni se modifica el editor. |
| E4 | Sugerencia aplicada o descartada | `409`, `urn:static-x:routine-ai-suggestion-closed`, al intentar aplicar o descartar de nuevo. El editor lo distingue del conflicto de revisión. |
| E5 | Otra publicación cambió la revisión o ya creó la rutina | `409` según el contrato de publicación vigente. No se sobrescribe la rutina ni se consume la sugerencia. Para publicar sobre la nueva revisión, el Profesor debe revisar los cambios; nunca se actualiza la precondición silenciosamente. |
| E6 | Profesor no asignado, asignación revocada durante la generación o sugerencia ajena al alumno/gimnasio | `404` cuando la sesión conserva su autorización como Profesor. No se revela la existencia de recursos fuera de alcance ni se persiste o publica contenido. Una sesión o rol no autorizado conserva la respuesta de seguridad vigente. |
| E7 | Pedido inválido o CSRF inválido | El sistema rechaza la operación conforme a las validaciones existentes o al nuevo contrato del formulario. No se publica nada ni se cierra una sugerencia abierta. |

## 4. Reglas de negocio

- **RN1 — Autoridad y aislamiento.** El gimnasio y el actor provienen de la sesión validada; `studentId` es solo el destino solicitado. La BLL y la DAL reutilizan `TrainerCoachingScope.AssignedStudents`. Se propone que solo el Profesor que solicitó la sugerencia pueda resolverla mientras conserve la asignación. Un Profesor reasignado puede generar su propio borrador y publicar manualmente, pero no resolver el borrador ajeno.
- **RN2 — Validación común.** La BLL comparte la validación para generación y publicación: 1–31 días, 1–50 ejercicios por día, sin entradas nulas; título y nombre del día opcionales de hasta 200 caracteres; nombre del ejercicio obligatorio de hasta 200; indicaciones y notas de hasta 2.000. Las series son enteros positivos; exactamente uno de `repetitions` y `durationSeconds` es positivo y el otro es nulo; el descanso es opcional y no negativo. El esquema del proveedor no reemplaza la validación de la BLL.
- **RN3 — Aprobación explícita.** Generar, cargar, editar o descartar no cambia la rutina publicada, su revisión ni las marcas de progreso. El `PUT` sin `aiSuggestionId` conserva la publicación manual. El `PUT` con ese campo guarda el contenido revisado, no una copia automática de `DraftJson`.
- **RN4 — Estado y concurrencia.** `Generated` puede pasar una sola vez a `Applied` o `Discarded`. La DAL verifica el estado vigente bajo `TenantAccountLock`. La publicación y la transición a `Applied` confirman juntas o se revierten juntas. En una carrera entre aplicar y descartar, solo puede ganar una transición. La precondición sigue siendo la revisión de la rutina que el Profesor abrió en el editor, no un atributo del borrador.
- **RN5 — Datos mínimos.** Ningún nombre, correo, DNI, identificador, ficha ni historial del alumno se incorpora al pedido remoto. Se propone enviar solo valores numéricos acotados y opciones predefinidas de objetivo, nivel, equipamiento y restricciones funcionales. El texto libre, incluidas las indicaciones adicionales, no se envía al proveedor; el Profesor puede incorporar esas indicaciones al revisar el borrador. Se persiste el pedido minimizado, no texto clínico ni la respuesta cruda del proveedor. No se registran credenciales, pedidos o borradores en diagnósticos. La política de conservación requiere validación antes de habilitar el proveedor.
- **RN6 — Generación controlada.** La política `routine-ai-draft` limita únicamente la generación a 10 solicitudes por hora por Profesor. La estrategia se elige por configuración. Un rechazo de Gemini se informa al Profesor sin intentar otro modelo automáticamente. El nivel gratuito también está sujeto a los límites del proyecto en Google AI Studio.
- **RN7 — Registro independiente.** `RoutineAiSuggestion` guarda identificador, gimnasio, alumno, Profesor solicitante, estado, pedido minimizado, borrador validado, generador, modelo y tokens si están disponibles, fechas UTC de creación y resolución, y revisión aplicada cuando corresponde. No cambia el esquema de las tablas de rutina. El alumno no recibe el identificador de sugerencia ni metadatos del proveedor.

### Contratos HTTP previstos

Base: `api/students/{studentId}/routine`. Los tres contratos usan el rol Profesor, alcance de asignación y CSRF.

| Operación | Contrato |
| --- | --- |
| `POST ai-suggestions` | `RoutineAiBriefRequest` → `201` con `RoutineAiSuggestionResponse`: identificador, estado, borrador sin revisión, generador y aviso. |
| `POST ai-suggestions/{suggestionId}/discard` | Sin cuerpo → `204`. |
| `PUT` sobre la ruta base | `PublishRoutineRequest` con `AiSuggestionId` opcional. Mantiene `201` para primera publicación y `200` para reemplazo, con la envoltura vigente. |

## 5. Diagramas

### Casos de uso

```mermaid
flowchart LR
    P[Profesor asignado]
    A[Alumno]
    X[Proveedor de IA habilitado]
    subgraph SX[Static-X]
        G([Generar borrador])
        E([Revisar y editar borrador])
        R([Publicar rutina])
        D([Descartar sugerencia])
        V([Consultar rutina publicada])
    end
    P --- G
    P --- E
    P --- R
    P --- D
    G --- X
    A --- V
```

### Secuencia de generación y publicación

```mermaid
sequenceDiagram
    actor P as Profesor
    participant W as Editor web
    participant S as API / BLL
    participant G as Generador configurado
    participant D as DAL
    P->>W: Solicita un borrador
    W->>S: POST ai-suggestions
    S->>D: Comprueba alcance del Profesor
    S->>G: Envía el pedido minimizado
    G-->>S: Devuelve borrador
    S->>S: Valida con reglas de publicación
    S->>D: Revalida alcance y guarda Generated
    S-->>W: 201, borrador sin revisión e identificador
    W-->>P: Muestra borrador para revisión
    P->>W: Edita y elige Publicar
    W->>S: PUT con contenido, expectedRevision y aiSuggestionId
    S->>D: Publica y transiciona a Applied bajo el mismo bloqueo
    D-->>S: Confirma ambos cambios en una transacción
    S-->>W: Devuelve rutina con nueva revisión
```

### Clases y patrones

```mermaid
classDiagram
    class IRoutineDraftGenerator {
        <<interface>>
        +GenerateAsync()
    }
    class RoutineSuggestionLifecycle {
        <<interface>>
        +CanApply()
        +CanDiscard()
    }
    RoutineAiSuggestionService --> IRoutineDraftGenerator : usa la estrategia inyectada
    IRoutineDraftGenerator <|.. TemplateRoutineDraftGenerator : Strategy local
    IRoutineDraftGenerator <|-- IRoutineAiProvider : proveedor externo
    IRoutineAiProvider <|.. GeminiRoutineAiProvider : Strategy remota
    GeminiRoutineAiProvider --> GoogleGenAiClient : Adapter
    RoutineAiSuggestionService --> RoutineSuggestionLifecycle : consulta la transición
    RoutineSuggestionLifecycle <|.. GeneratedSuggestionState
    RoutineSuggestionLifecycle <|.. AppliedSuggestionState
    RoutineSuggestionLifecycle <|.. DiscardedSuggestionState
    RoutineAiSuggestionService --> IRoutineAiSuggestionRepository : persiste la sugerencia
    RoutineService --> IRoutineRepository : publicación atómica
```

El **Adapter** traduce entre el contrato de generación de la BLL y el proveedor desde la API. **Strategy** permite sustituir el generador remoto por una plantilla mediante inyección de dependencias. **State** representa las transiciones permitidas con objetos de la BLL; la DAL conserva la comprobación del estado persistido bajo el bloqueo, sin depender de la BLL. Los nombres internos del diagrama son de diseño.

### Estados de la sugerencia

```mermaid
stateDiagram-v2
    [*] --> Generated: Borrador válido persistido
    Generated --> Applied: Publicación explícita confirmada
    Generated --> Discarded: Descarte explícito confirmado
    Applied --> [*]
    Discarded --> [*]
```

## 6. Criterios de aceptación

| ID | Dado | Cuando | Entonces |
| --- | --- | --- | --- |
| CA1 | Un Profesor asignado y una rutina publicada con progreso | Genera un borrador válido | Recibe `201`, la sugerencia queda `Generated` y la rutina, revisión y progreso conservan sus valores. |
| CA2 | Una sugerencia `Generated` propia y una revisión vigente, o ausencia de rutina | El Profesor edita y publica explícitamente | El alumno autorizado ve exactamente la rutina publicada; la sugerencia queda `Applied` con esa nueva revisión y ambos cambios se confirman juntos. |
| CA3 | Una sugerencia abierta | El Profesor la descarta o compite el descarte con una publicación | El descarte exitoso devuelve `204` y no toca la rutina. En concurrencia solo se confirma una transición; reutilizar una sugerencia cerrada devuelve `409` con el código específico. |
| CA4 | Una sugerencia abierta y una revisión desactualizada | El Profesor intenta publicar | Recibe el `409` de revisión y se conservan tanto la rutina vigente como el estado abierto. |
| CA5 | Un actor sin alcance, una asignación revocada durante la generación o una escritura sin CSRF | Intenta generar, descartar o publicar | La operación se rechaza sin filtrar datos ni confirmar escrituras. La falta de alcance detectada antes de generar no invoca al proveedor. |
| CA6 | Un proveedor simulado caído, un rechazo, una salida que incumple RN2 o un usuario que agotó su cupo | Se solicita un borrador | Se devuelve `503`, `422`, `422` o `429`, respectivamente, sin nueva sugerencia ni cambio en la rutina. |
| CA7 | El proveedor remoto está desactivado y el editor tiene cambios sin guardar | Se solicita un borrador | La plantilla funciona sin red. El editor pide confirmación antes de sustituir cambios y no cambia la revisión de publicación. |
| CA8 | Un pedido con campos de entrenamiento y texto de libre ingreso | Se construye la solicitud remota | El envío contiene solo el subconjunto permitido del pedido, sin datos identificatorios ni texto libre. |
| CA9 | Una publicación manual válida | Se envía el `PUT` sin `aiSuggestionId` | Se conserva el contrato y el resultado anteriores al CU-02. |

## 7. Trazabilidad

| Reglas y criterios | Base verificada | Evidencia nueva prevista |
| --- | --- | --- |
| RN1, CA5 | `StudentRoutinesController`, `TrainerCoachingScope`, `StudentTrainerAssignmentHttpTests` | Pruebas HTTP de rol, asignación, reasignación, CSRF y separación entre alumnos/gimnasios. |
| RN2, CA6, CA9 | `RoutinePublicationBuilder`, `StudentRoutineHttpTests` | `RoutineAiSuggestionServiceTests` prueba la validación de la salida y la publicación manual conserva su cobertura. |
| RN3–RN4, RN7, CA1–CA4 | `RoutineRepository`, `StudentRoutinePersistenceTests`, `StudentRoutineHttpTests` | Pruebas de transiciones, rollback y concurrencia; `RoutineAiEndToEndTests` con la estrategia local. |
| RN5–RN6, CA6–CA8 | Patrones de integración de `FeeReminderDeliveryOptions` y políticas en `Program.cs` | Pruebas del adapter sin red real y pruebas HTTP de cupo, errores y selección de estrategia. |
| CA2, CA7, CA9 | `features/routines/draft.ts`, `routines.test.tsx`, [progreso](../StudentRoutineProgress.md) | Pruebas web de carga, aviso, confirmación, revisión, descarte y publicación; consulta del alumno de punta a punta. |

## 8. Brechas

- **Diferencias respecto de la guía resueltas.** `toDraft` acepta contenido sin `revision`; el lector de rutinas publicadas sigue exigiendo una revisión. `RoutinePublicationBuilder` comparte los límites de validación de la publicación manual y de la salida generada. Los textos de indicaciones adicionales permanecen en el editor y no se envían al proveedor; las restricciones funcionales son opciones predefinidas.
- **Decisiones confirmadas.** Para la etapa de tesis se reemplazó el proveedor remoto de Claude por Gemini 3.8 Flash (`gemini-3.8-flash`), modelo estable configurable del nivel gratuito de Google AI Studio. El usuario aceptó expresamente que Google pueda utilizar las solicitudes y respuestas del nivel gratuito para mejorar sus productos. El alumno no ve un aviso de procedencia. Se mantienen 10 generaciones por hora por Profesor y sin fallback ante rechazos.
- **Evidencia automatizada.** `RoutineAiSuggestionPersistenceTests` verifica alcance, transición, rollback y concurrencia en SQLite; `RoutineAiSuggestionServiceTests` cubre minimización, validación, plantilla y estados; `RoutineAiAdapterTests` usa transporte falso sin red; `StudentRoutineHttpTests` comprueba CSRF, rol, cupo, descarte y publicación; `RoutineAiEndToEndTests` incluye la consulta del alumno. Los tests web cubren el editor y sus mensajes. No se probó la calidad de una generación real ni el rendimiento de SQL Server.
- **Migración aplicada; prueba del proveedor pendiente.** Con autorización expresa, `20261216022642_AddRoutineAiSuggestions` se aplicó a `Static-Xdb` el 16/12/2026. `dotnet ef migrations list` confirmó que no hay migraciones pendientes. Una prueba focalizada contra SQL Server generó y descartó un borrador local sin publicar nada. Posteriormente, el usuario generó y aplicó un borrador con `Generator=template`. Resta configurar una clave externa del nivel gratuito, ejecutar una generación real con Gemini y registrar calidad, tiempos y tokens. Véase la [guía de implementación](CU-02-Guia-de-implementacion.md) para el diseño original con Claude, reemplazado por el [diseño aprobado de Gemini](../superpowers/specs/2026-12-16-cu02-gemini-provider-design.md).
