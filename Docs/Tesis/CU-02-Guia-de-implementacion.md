# CU-02 — Guía de implementación: Armar y publicar rutina asistida por IA

> **Estado: diferido (17/12/2026).** La integración con IA se quitó de `thesis/core-use-cases` en el commit `fd7dcc4`; por ahora solo quedan las rutinas manuales. El código completo está en la rama `archive/routine-ai`, y la tabla `RoutineAiSuggestions` y su migración siguen en el esquema. Para restaurarla: `git revert fd7dcc4`.

> **Actualización 16/12/2026:** Esta guía documenta el traspaso original con Claude. La decisión posterior de reemplazar ese adaptador por Gemini Flash está en [el diseño aprobado](../superpowers/specs/2026-12-16-cu02-gemini-provider-design.md); esa decisión prevalece para la integración vigente. Los pasos históricos de Claude no deben ejecutarse.

Documento de traspaso para la IA que implemente el CU-02 en otra sesión. Contiene el contexto, las decisiones ya tomadas, el diseño propuesto y el paso a paso. Redactado el 15/12/2026 sobre la rama `thesis/core-use-cases` (último commit `f21d171`).

> **Regla de oro:** la IA solo **sugiere**. Únicamente el personal del gimnasio (un Profesor o el Administrador del gimnasio con membresía seleccionada y vigente) revisa, edita y publica (cambio aprobado por el usuario el 20/12/2026). Nunca se publica ni se modifica una rutina automáticamente a partir de la salida del modelo (`.opencode/skills/static-x-backend/SKILL.md`, línea 31; `Docs/Static-X_Resumen_Ejecutivo.md`).

---

## 1. Contexto del proyecto

- **Static-X:** SaaS para gimnasios de una sede en Santa Fe (Argentina). Es la tesis final de ingeniería del autor. La cátedra exige dos casos de uso CORE:
  - **CU-01 Registrar pago de cuota:** terminado. Su especificación (`Docs/Tesis/CU-01-Registrar-pago-de-cuota.md`) es la **plantilla de formato** para el CU-02.
  - **CU-02 Armar y publicar rutina asistida por IA:** este documento. Es el diferencial del producto.
- **La cátedra exige patrones de diseño.** El CU-02 debe implementar de forma natural, y documentar en la especificación:
  - **Adapter:** el proveedor de IA detrás de una interfaz de la BLL.
  - **Strategy:** generador real o generador local, intercambiables por inyección de dependencias.
  - **State:** el ciclo de vida de la sugerencia.
- **Stack:**
  - Backend .NET 10 en capas tradicionales: `src/Static_X.API` → `Static_X.BLL` → `Static_X.DAL` → `Static_X.Entity`, con tests en `tests/Static_X.Tests` (xUnit + WebApplicationFactory sobre SQLite).
  - Web React + Vite + TypeScript en `src/Static_X.Web` (TanStack Query v5, vitest + Testing Library, CSS del design system sin Tailwind).
- **Base de desarrollo:** `Static-Xdb` en el servidor `Gojira`, con las 61 migraciones aplicadas. **No apliques migraciones sin autorización explícita del usuario en esa sesión.**
- **Ignorá `.worktrees/backend-operations-verify/`:** es una copia vieja del backend y CodeGraph también la indexa. Trabajá solo sobre `src/` y `tests/`.

## 2. Reglas obligatorias (no negociables)

Leé `AGENTS.md` completo antes de empezar. Resumen de lo que más impacta en el CU-02:

1. **Capas:** API → BLL → DAL → Entity. Prohibido introducir Clean/Onion, CQRS, handlers o capas nuevas.
2. **Ubicación de cada pieza:**
   - **BLL:** contratos en `Interfaces`, implementaciones en `Services`, DTOs en `DTOs/<Módulo>` (una clase por archivo), perfiles de AutoMapper en `Mappings` y excepciones en `Exceptions`.
   - **DAL:** repositorios en `Repositories/Interfaces` y `Repositories/Implementations`, y migraciones en `Persistence`. Los contratos del DAL usan entidades, nunca DTOs.
   - **API:** controladores, autorización, composición en `Program.cs` y adaptadores externos en `Integrations/<Proveedor>`.
3. **Estilo:**
   - Clases convencionales con propiedades y constructores explícitos. Nada de `record` posicionales ni constructores primarios.
   - Controladores con constructor público explícito, campos `private readonly` y asignación `this.campo = parametro;`, siguiendo `ActivationController`.
   - En los servicios de la BLL y los repositorios del DAL, un `<summary>` XML de una línea, **en inglés**, sobre cada clase y cada método (también los privados).
   - La línea 33 de la skill del backend pide resúmenes en español: **prevalece `AGENTS.md`, en inglés**.
4. **Idioma:**
   - Código, identificadores, comentarios, tests y diagnósticos en inglés.
   - **Todo texto visible para el usuario en español rioplatense profesional con voseo** ("Generá", "Revisá"), como el resto del frontend.
   - Los códigos de error para máquinas van en inglés (`urn:static-x:...`).
5. **Seguridad y tenancy:**
   - El gimnasio y el actor salen siempre de los claims, nunca del cuerpo del pedido.
   - Solo el **personal** (Profesor o GymAdmin) del gimnasio puede operar: reutilizá `TrainerCoachingScope.LiveStaffStudents`. Desde el 20/12/2026 el GymAdmin también edita y publica rutinas de su gimnasio.
   - Las escrituras usan CSRF (es global) y la transacción con `TenantAccountLock`.
6. **Secretos:**
   - La API key del proveedor sale solo de configuración o de variables de entorno (por ejemplo `RoutineAi__ApiKey`, o `dotnet user-secrets` en desarrollo). Nunca en el código ni en el repositorio.
   - Nunca se registra en logs ni se devuelve.
7. **Verificación obligatoria** antes de cada commit:
   - `dotnet build "Static-X.sln"` y `dotnet test "Static-X.sln" --no-build`, que incluyen `ArchitectureTests`, `LanguagePolicyTests`, `DtoContractTests` y `MappingTests`.
   - En `src/Static_X.Web`: build, lint (`--max-warnings 0`) y vitest.
8. **Commits:** convencionales (`feat:`, `fix:`, `test:`, `docs:`), sin línea de co-autoría, en unidades revisables (código + tests + docs juntos). Pusheá solo cuando el usuario lo pida.

## 3. Lo que ya existe (reutilizalo, no lo dupliques)

### Dominio y persistencia de rutinas

- **Entidades:**
  - `StudentRoutine`: clave `StudentId`, una rutina por alumno, con `Guid Revision` como token de concurrencia, `Title`, `Instructions` y `ReviewOn`.
  - `StudentRoutineDay`: clave `(StudentId, Position)`.
  - `StudentRoutineExercise`: `Name`, `Sets`, `Repetitions?`, `DurationSeconds?`, `RestSeconds?` y `Notes`.
  - `StudentExerciseCompletion`: marcas de progreso ligadas a la revisión.
- **Publicación:** `RoutineRepository.cs` (líneas 43–91) abre la transacción, toma `TenantAccountLock`, revalida el alcance del Profesor y reemplaza la rutina completa con una revisión nueva.
  - `expectedRevision = null` crea la rutina; si ya existe, devuelve conflicto.
  - Una revisión distinta de la actual también devuelve conflicto (409).
- **Hoy no existe estado de borrador ni de sugerencia:** el diseño original lo excluyó (`Docs/superpowers/specs/2026-11-18-routines-design.md`, línea 66). El CU-02 lo agrega como algo nuevo y aparte de la rutina publicada.

### BLL

- **Servicio:** `IRoutineService` / `RoutineService` (`ReadForTrainerAsync`, `PublishAsync`, etc.).
- **Validación:** `BuildPublication` (líneas 72–123) aplica estos límites:
  - De 1 a 31 días.
  - De 1 a 50 ejercicios por día.
  - Nombre del ejercicio obligatorio, de hasta 200 caracteres.
  - Series mayores a 0.
  - Exactamente un objetivo positivo: repeticiones o duración.
  - Descanso mayor o igual a 0.
  - Textos de hasta 2000 caracteres.
- **Usá exactamente esa misma validación para la salida de la IA.**
- **DTOs** en `BLL/DTOs/Students/`: `PublishRoutineRequest`, `RoutineDayRequest`, `RoutineExerciseRequest`, `RoutineResponse` y sus hermanos.
- **Mapeo:** `RoutineProfile`.

### API

- **`StudentRoutinesController`** (`api/students/{studentId}/routine`, rol Trainer): `GET` y `PUT` para publicar.
- **`MyRoutineController`** (`api/student/me/routine`): vista del alumno y progreso.
- **Middleware:** `StudentApiErrorsMiddleware` mapea los errores de esas rutas, y `PaymentAccessMiddleware` exige cobertura vigente al alumno.
- **Rate limiting:** `Program.cs` (líneas 240–275), con políticas de ventana fija y una respuesta 429 con título en español. Para copiar la partición por usuario, mirá la política `login-email-change`.

### Patrón de integraciones externas a imitar

- **Contratos en la BLL:** `IFeeReminderDeliveryTransport` e `IActivationEmailSender`.
- **Adaptadores en la API:** `Integrations/MetaWhatsAppOutboundClient.cs`, `Integrations/Email/Resend*Sender.cs`.
- **Feature flag:** `Integrations/FeeReminderDeliveryOptions.cs`.
  - `Load(IConfiguration)` devuelve `null` si el flag está apagado.
  - Si está encendido pero incompleto, el arranque falla nombrando la clave de configuración, nunca su valor.
  - `Program.cs` (líneas 155–160) registra la implementación real o la local según el resultado.
- **Fakes de test:** `FeeReminderDeliveryTests.cs` (`ReminderTransportFake` y verificación del registro según el flag) y `MetaWhatsAppOutboundTests.cs` (un `FakeHandler` de HTTP).

### Frontend

- **Carpeta:** `features/routines/` contiene `api.ts` (hooks y `LIMITS`), `draft.ts`, `components/` y `screens/RoutineBuilderScreen.tsx`. La ruta es `/students/:id/rutina`.
- **`draft.ts`:** expone `toDraft(routine)`, `toPublish(draft, expectedRevision)` y `fingerprint`. **Un borrador de IA se carga en el editor existente pasándolo por `toDraft`**, sin crear un editor nuevo.
- **HTTP:** `lib/http.ts` tiene la allowlist de códigos `urn:static-x:*` por prefijo de ruta y estado, y `errorMessage`. Las escrituras con CSRF salen de `app/session.ts` (`privatePost` y `privatePut`).
- **Tests:** `test/api-mock.ts` (`mockApi`) y `test/routines.test.tsx`.

### Tests backend a reutilizar

- `StudentRoutineHttpTests.cs`: `CreateAssignedAppAsync` siembra la asignación del Profesor, y también tiene `PutAsync` con CSRF.
- `PaymentHttpApp`, dentro de `PaymentHttpTests.cs`: reloj inyectable y `LoginAsync`.
- `FeePaymentEndToEndTests.cs`: modelo de prueba de punta a punta en un solo escenario.

## 4. Diseño propuesto

### 4.1 Flujo del caso de uso

1. El Profesor abre la rutina de un alumno asignado y elige **Generar borrador con IA**.
2. Completa un breve formulario:
   - Objetivo: fuerza, hipertrofia, pérdida de grasa, resistencia o salud general.
   - Nivel: principiante, intermedio o avanzado.
   - Días por semana.
   - Duración por sesión.
   - Equipamiento disponible.
   - Restricciones o lesiones (texto libre).
   - Indicaciones adicionales.
3. El sistema genera la sugerencia, la valida con las reglas de publicación y la guarda en estado `Generated`.
4. El borrador se carga en el editor actual con un aviso: "Borrador generado con IA. Revisalo y ajustalo antes de publicar."
5. El Profesor edita libremente y publica con el `PUT` existente, enviando además el `aiSuggestionId`. En la misma transacción, la sugerencia pasa a `Applied`.
6. Alternativa: el Profesor descarta el borrador y la sugerencia pasa a `Discarded`.
7. El alumno ve la rutina publicada y marca su progreso igual que hoy. Para él no cambia nada, ni sabe que la generó una IA, salvo que el usuario decida mostrarlo.

### 4.2 Patrones de diseño

| Patrón | Pieza | Ubicación |
| --- | --- | --- |
| **Adapter** | `IRoutineDraftGenerator` traduce el pedido de dominio a la API del proveedor y su respuesta a un borrador de dominio | Contrato en `BLL/Interfaces`; adaptador `ClaudeRoutineDraftGenerator` en `API/Integrations/Ai/` |
| **Strategy** | Implementaciones intercambiables del generador: la real (Claude) y una local determinística (`TemplateRoutineDraftGenerator`, que arma una rutina base desde plantillas, para tests, demos sin red o con el flag apagado) | Registro condicional en `Program.cs` según `RoutineAiOptions.Load` |
| **State** | Ciclo de vida de la sugerencia: `Generated` → `Applied` o `Discarded`. Cada estado es un objeto que responde `CanApply` / `CanDiscard` y la transición resultante, para que una sugerencia aplicada o descartada no se pueda reutilizar | Clases de estado en `BLL/Services/` (una por archivo), usadas por el servicio |
| **Repository + DI** | Ya existentes; el nuevo repositorio sigue el mismo patrón | DAL |

Documentá los tres patrones con un diagrama de clases en la especificación del CU-02. Es evidencia directa para la cátedra.

### 4.3 Modelo de datos nuevo (requiere migración)

Entidad `RoutineAiSuggestion`, una tabla nueva, sin tocar las tablas de rutinas:

| Campo | Tipo | Notas |
| --- | --- | --- |
| `Id` | `Guid` | Clave |
| `GymId`, `StudentId` | `int` | Tenancy; FK a `Student` |
| `RequestedById` | `string` | Profesor que la pidió (de los claims) |
| `State` | enum `RoutineAiSuggestionState` | `Generated = 1`, `Applied = 2`, `Discarded = 3` |
| `BriefJson` | `string` | Pedido normalizado. **Sin datos identificatorios del alumno** |
| `DraftJson` | `string` | Borrador validado devuelto por el generador |
| `Generator` | `string` | `claude` o `template` |
| `Model` | `string?` | Por ejemplo `claude-opus-5-5` |
| `InputTokens`, `OutputTokens` | `int?` | Para control de costos |
| `CreatedAt`, `ResolvedAt` | `DateTimeOffset` / `DateTimeOffset?` | UTC, con `TimeProvider` |
| `AppliedRoutineRevision` | `Guid?` | Revisión publicada cuando se aplicó |

- Agregá un índice por `(GymId, StudentId, CreatedAt)`.
- Creá la migración con `dotnet ef migrations add AddRoutineAiSuggestions` y **no la apliques sin autorización del usuario**.

### 4.4 Endpoints nuevos

Todos van en `StudentRoutinesController` (rol Trainer y Profesor asignado). Si el controlador crece demasiado, usá un archivo parcial `StudentRoutinesController.AiSuggestions.cs`, como ya se hace con otros controladores.

| Verbo y ruta | Pedido | Respuesta |
| --- | --- | --- |
| `POST api/students/{studentId}/routine/ai-suggestions` | `RoutineAiBriefRequest` | 201 `RoutineAiSuggestionResponse` (id, estado, borrador con la forma de `RoutineResponse` sin revisión, generador, aviso) |
| `POST api/students/{studentId}/routine/ai-suggestions/{suggestionId}/discard` | sin cuerpo | 204 |
| `PUT api/students/{studentId}/routine` (existente) | `PublishRoutineRequest` + `AiSuggestionId?` opcional (cambio aditivo) | igual que hoy; si trae el id, marca `Applied` en la misma transacción |

**Errores**, con el patrón ProblemDetails + `type` ya usado en pagos:
- `urn:static-x:routine-ai-unavailable` (503): el proveedor falló, superó el tiempo de espera o el flag está apagado sin generador local.
- `urn:static-x:routine-ai-declined` (422): el modelo rechazó el pedido o devolvió algo que no pasa la validación.
- `urn:static-x:routine-ai-suggestion-closed` (409): se intentó aplicar o descartar una sugerencia que ya no está en `Generated`.
- 404: la sugerencia no es de ese alumno o gimnasio.
- 429: superó el límite de generación.

Sumá esos códigos a la allowlist de `lib/http.ts` y sus mensajes en voseo en el frontend.

### 4.5 Integración con Claude (adaptador)

- **SDK oficial de Anthropic para C#:** paquete NuGet `Anthropic`, cliente `AnthropicClient`, `client.Messages.Create(new MessageCreateParams { ... })`. **No escribas llamadas HTTP a mano.**
  - Antes de escribir código, leé la documentación oficial del SDK: <https://platform.claude.com/docs> y el repositorio del SDK de C#.
  - Verificá el nombre de la propiedad para pasar la API key desde configuración; no la adivines.
- **Modelo:** por defecto `claude-opus-5-5`. Que el modelo sea configurable (`RoutineAi:Model`): si el usuario prefiere bajar costos, puede elegir `claude-haiku-5-5` o `claude-sonnet-5-5`. **Esa decisión es del usuario.**
- **Salida estructurada:** usá `OutputConfig = new OutputConfig { Format = new JsonOutputFormat { Schema = ... } }` con un JSON Schema que replique los límites de `BuildPublication`:
  - `additionalProperties: false`.
  - `required` en todos los niveles.
  - `sets` entero ≥ 1, y `repetitions` o `durationSeconds`.
  - Igual, **revalidá en la BLL**: el esquema no reemplaza la validación de negocio.
- **Pensamiento y esfuerzo:**
  - Con `claude-opus-5-5`, el pensamiento adaptativo viene activado y no se puede desactivar.
  - Fijá `output_config.effort` explícitamente: `medium` es un buen punto de partida.
  - No uses `budget_tokens` ni `temperature`: devuelven 400 en los modelos actuales.
- **`MaxTokens`:** alrededor de 16000 en un pedido sin streaming.
- **Tiempo de espera:** de 60 a 90 segundos en el cliente. El SDK ya reintenta 2 veces: no escribas otro bucle de reintentos.
- **Rechazos:** si `StopReason == "refusal"`, devolvé `routine-ai-declined`. Revisá en la documentación del SDK el parámetro de *fallbacks* del servidor para `claude-opus-5-5`, y decidí con el usuario si lo activás.
- **Errores del SDK:** capturá una cadena de excepciones tipadas del espacio de nombres `Anthropic.Exceptions` (límite de tasa, 5xx, conexión), de la más específica a la más general. Mapealas a `routine-ai-unavailable` y registrá el detalle técnico en el log, sin la API key.
- **Prompt:**
  - **System:** rol de asistente de un profesor de gimnasio. La salida es un borrador para que un profesional la revise. Ejercicios comunes con nombres en español. Respetar las restricciones y lesiones indicadas. No dar consejos médicos.
  - **Usuario:** el pedido normalizado.
  - **No envíes nombre, email, DNI ni ningún identificador del alumno.**
- **Configuración** (`RoutineAiOptions.Load`):
  - `RoutineAi:Enabled` (por defecto `false`).
  - `RoutineAi:ApiKey`.
  - `RoutineAi:Model`.
  - `RoutineAi:TimeoutSeconds`.
  - Con el flag apagado se registra `TemplateRoutineDraftGenerator`, así la demo funciona sin red.
- **Costos:** un borrador típico consume del orden de 2.000 a 4.000 tokens de salida, unos centavos de dólar por generación con Opus 5.5. Guardá los tokens en `RoutineAiSuggestion` para poder informarlo en la tesis.
- **Credenciales en desarrollo:** el usuario puede usar una API key de la Claude Console guardada con `dotnet user-secrets`. Nunca pegues ni pidas la key en el chat.

### 4.6 Rate limiting

Nueva política `routine-ai-draft`, particionada por usuario (`NameIdentifier`), por ejemplo 10 generaciones por hora, con `[EnableRateLimiting]` en el endpoint de generación. Sumá la rama del título en español en `OnRejected`.

### 4.7 Frontend

- En `RoutineBuilderScreen`, agregá el botón **Generar borrador con IA**, que abre un modal con el formulario del pedido.
  - Usá componentes de `components/ui`, con estados de carga ("Generando borrador…"), error y vacío.
- Al recibir la respuesta:
  - Si el editor tiene cambios sin guardar, pedí confirmación antes de reemplazarlos.
  - Cargá el borrador con `toDraft`.
  - Guardá `aiSuggestionId` en el estado.
  - Mostrá un aviso visible de que es un borrador generado con IA.
- Al publicar, `toPublish` incluye `aiSuggestionId` si existe.
- Agregá una acción **Descartar borrador**.
- Respetá la arquitectura actual: hooks de TanStack Query en `features/routines/api.ts` (`useGenerateRoutineSuggestion`, `useDiscardRoutineSuggestion`), contenedor/presentacional y textos en voseo.

## 5. Paso a paso

### Fase 0 — Preparación (sin escribir código)

1. `git status` y `git log -3`: confirmá que estás en `thesis/core-use-cases` con el árbol limpio.
2. Leé, en este orden:
   1. `AGENTS.md`.
   2. `.opencode/skills/static-x-backend/SKILL.md`.
   3. `Docs/BackendArchitecture.md`.
   4. `Docs/Guia_Backend_Senior_NET_Capas.md`.
   5. `Docs/superpowers/specs/2026-11-18-routines-design.md`.
   6. `Docs/StudentRoutineProgress.md`.
   7. `Docs/StudentTrainerAssignments.md`.
   8. `Docs/Tesis/CU-01-Registrar-pago-de-cuota.md`, como plantilla.
3. Leé el código de la sección 3. Si tenés CodeGraph, usá `codegraph_explore` antes que Read o Grep.
4. Corré el build y todos los tests para tener una línea base en verde: 1819 tests de backend y 171 de web al cierre del CU-01.

### Fase 1 — Verificar supuestos

Confirmá en el código, y anotá las diferencias, que:
- Solo un Profesor asignado publica (`TrainerCoachingScope`).
- Los límites de `BuildPublication` son los de la sección 3.
- `toDraft` acepta una rutina sin revisión.
- No existe código de IA previo.

Si algo no coincide con esta guía, **la evidencia del código manda**: ajustá el diseño y avisale al usuario.

### Fase 2 — Especificación (documento, sin código)

Creá `Docs/Tesis/CU-02-Armar-rutina-asistida-por-IA.md` con la misma estructura que el CU-01:
1. Ficha.
2. Flujo principal.
3. Flujos alternativos y de excepción: proveedor caído, rechazo del modelo, salida inválida, límite superado, sugerencia ya aplicada, conflicto de revisión al publicar, Profesor no asignado.
4. Reglas de negocio.
5. Diagramas en Mermaid: casos de uso, secuencia, clases (con Adapter, Strategy y State visibles) y estados de la sugerencia.
6. Criterios de aceptación Dado/Cuando/Entonces.
7. Trazabilidad.
8. Brechas.

**Mostrásela al usuario y esperá su aprobación antes de seguir.**

### Fase 3 — Diseño y decisiones con el usuario

Confirmá con el usuario, **de a una pregunta por vez**:
1. El modelo: `claude-opus-5-5` por defecto, o uno más barato.
2. Si el alumno debe ver que la rutina fue generada con IA.
3. El límite de generaciones por hora.
4. Si se activan los *fallbacks* ante rechazos.
5. La autorización para aplicar la migración `AddRoutineAiSuggestions` en `Static-Xdb`.

### Fase 4 — Implementación en unidades de trabajo

Cada unidad se cierra con build, tests y un commit.

1. **Persistencia:**
   - Entidad `RoutineAiSuggestion` y el enum de estados en Entity.
   - Configuración EF y migración en el DAL.
   - `IRoutineAiSuggestionRepository` / `RoutineAiSuggestionRepository`, basado en entidades, con `TenantAccountLock` y verificación de alcance del Profesor.
   - Agregá el marcado `Applied` dentro de la transacción de publicación de `RoutineRepository`.
   - Tests de persistencia.
   - Commit: `feat(routines): persist AI routine suggestions`.
2. **BLL:**
   - DTOs (`RoutineAiBriefRequest`, `RoutineAiSuggestionResponse`, etc.).
   - Contrato `IRoutineDraftGenerator` con su resultado de dominio.
   - Clases de estado.
   - `IRoutineAiSuggestionService` / `RoutineAiSuggestionService`: valida el pedido, llama al generador, revalida con las reglas de `BuildPublication` (extraé esa validación a un componente compartido en vez de copiarla), persiste y aplica las transiciones.
   - Perfil de AutoMapper.
   - `TemplateRoutineDraftGenerator`.
   - Tests de servicio con un generador falso.
   - Commit: `feat(routines): add AI suggestion service with state lifecycle`.
3. **API:**
   - Endpoints, mapeo de errores, política de rate limiting.
   - `RoutineAiOptions` y `ClaudeRoutineDraftGenerator` en `Integrations/Ai`.
   - Registro condicional en `Program.cs` y el paquete NuGet `Anthropic`.
   - Tests HTTP: autorización, Profesor no asignado, CSRF, aplicar, descartar, sugerencia cerrada, 429, flag apagado.
   - Tests del adaptador con un fake de HTTP o del cliente. **Ningún test llama a la API real.**
   - Commit: `feat(routines): expose AI routine drafts through Claude`.
4. **Frontend:**
   - Hooks, modal, carga en el editor, aviso, descarte, envío del `aiSuggestionId`, mensajes de error en voseo y tests en vitest.
   - Commit: `feat(web): generate AI routine drafts in the routine builder`.
5. **Punta a punta y documentación:**
   - `RoutineAiEndToEndTests.cs` con el generador de plantillas: generar, cargar, editar, publicar con `aiSuggestionId`, sugerencia `Applied`, el alumno ve la rutina, intentar reaplicar da 409, descartar otra sugerencia.
   - Docs del módulo (`Docs/RoutineAiSuggestions.md`) y trazabilidad del CU-02.
   - Commit: `test(routines): cover the CU-02 flow end to end`.

### Fase 5 — Revisión

El cambio integra una dependencia externa y envía datos a un tercero, así que corresponde la revisión completa con 4 lentes: riesgo, confiabilidad, resiliencia y legibilidad. Prestá atención a:
- Que no se filtren datos personales ni la API key.
- Que la salida del modelo nunca se publique sin el `PUT` explícito del Profesor.
- Que el comportamiento sea degradado y claro cuando el proveedor falla.

Corregí lo bloqueante antes de cerrar.

### Fase 6 — Verificación manual (con el usuario)

1. Con `RoutineAi:Enabled=false`: probá el flujo completo en el navegador contra `Static-Xdb` con el generador de plantillas.
2. Con `RoutineAi:Enabled=true` y la key en `user-secrets`: generá 2 o 3 borradores reales con distintos pedidos. Revisá la calidad, los tiempos y los tokens consumidos, y anotá los resultados para la tesis.
3. Actualizá la sección de brechas de la especificación.

## 6. Criterios de terminado

- [ ] Especificación del CU-02 aprobada por el usuario.
- [ ] Adapter, Strategy y State implementados y documentados con un diagrama.
- [ ] Ninguna rutina se publica sin la acción explícita del Profesor. Hay un test que lo demuestra.
- [ ] La salida de la IA pasa por la misma validación que una publicación manual.
- [ ] No se envían identificadores del alumno al proveedor. Revisado en la revisión de riesgo.
- [ ] Funciona sin red con el flag apagado (generador de plantillas).
- [ ] Build, tests de backend y web, y lint en verde. Prueba de punta a punta del CU-02.
- [ ] Migración creada y aplicada solo con autorización.
- [ ] Commits convencionales por unidad de trabajo, sin co-autoría.
