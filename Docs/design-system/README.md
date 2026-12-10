# Static-X

Software de gestión para gimnasios, usado por recepcionistas, entrenadores y dueños. Moderno, enérgico y profesional, sin parecer un juego. Todo el sistema sale del brief de diseño (sección **Brief de diseño**); los componentes toman su estructura del código del repositorio `MarianoTarditi/Static-X`.

## Voz y contenido

- Español rioplatense, con voseo: "Registrá el pago", "Buscá un socio".
- Montos en pesos argentinos (`$ 38.500`), fechas en formato DD/MM/AAAA (`15/12/2026`).
- Datos de ejemplo verosímiles: nombres, planes y montos reales de un gimnasio argentino.
- **Alumnos**, no "socios": es el término del código y de la API (`Student`, "Alumnos" en el menú). Medios de pago: efectivo, transferencia y tarjeta, los tres que acepta la API.
- Estados de cuota, siempre con estas palabras: **Al día**, **Por vencer** (7 días o menos), **Vencida** y **Sin pagos**.
- Prioridad de producto: check-in y cobro de una cuota en menos de tres clics desde recepción.

## Color

- **Modo claro por defecto** (decisión del 06/12/2026): la app abre en claro y cada usuario puede pasar al oscuro, un violeta profundo, desde el selector "Tema" de su menú de usuario (UserMenu). La elección se guarda en el dispositivo.
- La marca son los violetas del logo. `primary` (violet-600 en claro, violet-400 en oscuro) es el único color de acción: botones primarios y links.
- `violet-400` es hover, foco (`focus-ring`) e íconos activos. `selected` (violet-100) pinta filas seleccionadas, chips y fondos suaves.
- `sidebar` es violet-900 en los dos modos. En oscuro: `background` violet-950 (#140A2A), `surface` violet-850 (#1E1140) y `border` violet-700 (#3A2470). En claro: `background` neutral-50, `surface` blanco y `border` neutral-200.
- Texto: `text` para cuerpo, `text-strong` para títulos, `text-muted` para lo secundario.
- **Degradado de marca:** `gradient-start` → `violet-400` a 45°, como en la X del logo. Dónde va: el panel de marca del login y la activación, el botón de check-in y la **métrica principal de cada pantalla** (`sx-metric--brand`, una sola por pantalla, la primera de su fila). Nunca en botones de acción comunes: "Registrar pago", "Continuar", "Habilitar" y "Empezar" son `sx-btn--primary`.
- **Estados:** `status-success` activo o pagado, `status-warning` por vencer, `status-danger` vencido o bloqueado, `status-info` informativo. Son para puntos, bordes y fondos. Para texto e íconos usá su par `status-*-text` (verde #17794F, ámbar #8F5D00, rojo #B42F2F, azul #1D5FD1 en claro; versiones claras en oscuro), que cumple 4.5:1 en los dos modos.
- **Bordes:** `border` para divisores y tarjetas (decorativo); `border-control` para inputs, selects, checkboxes y botones secundarios, que cumple 3:1 en los dos modos.
- **Gráficos:** `chart-1` (violeta), `chart-2` (naranja) y `chart-3` (aguamarina), validados para daltonismo en claro y oscuro; de la cuarta serie en adelante, `chart-other` como "Otros". Los colores de estado nunca son series.
- **Medios de pago:** transferencia, efectivo y tarjeta van en violeta y neutros (violet-600, violeta claro y neutral-500; en oscuro violet-400, violet-100 y gris), nunca en verde, ámbar ni rojo. Así el verde, el ámbar y el rojo quedan solo para el estado de la cuota (decisión del 03/12/2026).
- **Contraste:** todo el texto cumple AA (4.5:1) y los controles 3:1 en los dos modos. Para lograrlo, `status-danger` pasó de #D64545 (brief) a #D14141 y `on-primary` en oscuro es neutral-900.

## Tipografía

- **Títulos:** `display`, sans condensada en negrita y **recta** (Saira Condensed; Rajdhani como alternativa), con el carácter deportivo del wordmark. Solo de 24px para arriba y solo en tres lugares: el título de cada página (`heading-32`, también el título de pantalla en la app del alumno), los carteles de la tablet de recepción ("ADELANTE", "NO PASA", "PASE PAUSADO") y las superficies de marca (login, activación, landing). Las iniciales que hacen de logo (gimnasio, wordmark) también.
- **Datos en Inter, no en la condensada:** cifras de métricas, montos, precios, horas, días del calendario, contadores, iniciales de avatares y títulos de modal van en Inter semibold con números tabulares. Las cifras de `sx-metric-value` son Inter 600 de 28px. Es la regla de operate.md (una sola familia en la interfaz de trabajo) aplicada el 03/12/2026 con el OK del dueño.
- **Sin cursivas:** ningún texto de la aplicación va en itálica, ni títulos, ni cifras, ni el wordmark. Es una decisión del dueño del producto (03/12/2026) y reemplaza lo que pide el brief.
- **Títulos chicos:** `title-20` y `title-16` en Inter semibold: tarjetas, estados vacíos, calendario, grupos de formulario.
- **Cuerpo y datos:** `sans` (Inter). Estilos `body-16`, `body-14`, `caption-12`. Todos los estilos tienen interlineado: 40 / 32 / 28 / 24 / 24 / 20 / 16px. Números tabulares (`font-variant-numeric: tabular-nums`) en tablas y montos.
- Escala fija: 32 / 24 / 20 / 16 / 14 / 12 px. Las dos familias se cargan desde Google Fonts; no hay archivos de fuente en el sistema.
- **Cómo cargar Saira Condensed:** `family=Saira+Condensed:wght@600;700`. No pedirla con `ital`: Google Fonts no tiene itálicas de esta familia, devuelve error 400 y todo cae en Arial (pasaba en las versiones anteriores de este sistema).

## Forma y espacio

- Radio único: `radius-md` (8px) en botones, inputs, tarjetas y modales.
- Espaciado en múltiplos de 8: `space-1` … `space-8`.
- **Cortes diagonales y franjas, solo en superficies de marca:** las esquinas biseladas y las franjas diagonales inspiradas en la X van en el panel de marca del login, la activación y la recuperación de contraseña, y en la landing. Dentro de la app no se usan: la métrica principal conserva el degradado pero sin bisel ni rayas, y los paneles del check-in son de color plano (decisión del 03/12/2026). `sx-bevel`, `sx-hatch` y `sx-metric-stripes` quedan solo por compatibilidad.
- **Violeta como acento, no como decoración:** en la app el violeta marca acciones, selección y estado. Miniaturas de video, marcas de gimnasio y avatares grandes van en violeta plano, sin degradado.
- Sombras suaves: `shadow-sm` (segmento activo), `shadow-md` (menús, calendario, toasts), `shadow-lg` (modales). Velo de modales: `overlay`.
- Íconos de línea consistentes (Lucide o similar).
- **Maquetas de dispositivo:** todos los celulares usan `sx-phone` (390 × 800) o `sx-phone sx-phone--sm` (320 × 620), con `sx-phone-status` y `sx-phone-island`. El marco es `--sx-device` y los paneles del check-in usan `--kiosk-ok`, `--kiosk-warn` y `--kiosk-bad`, fijos en los dos modos. Están en `bundle.css`.
- **Identidad (frontend-design.md, 03/12/2026):** lo propio de Static-X es la puerta. El Panel abre con "La puerta, ahora", la tablet dice ADELANTE o NO PASA en `display` y la landing muestra una tarde real de recepción. Es el único lugar audaz; todo lo demás queda callado.
- **Sin adornos de plantilla:** sin etiquetas en mayúsculas con espaciado arriba de los títulos (`sx-eyebrow` ahora es minúscula, 13px, gris, y solo para un dato útil como "Paso 2 de 5"), sin repetir arriba del título la sección de la barra lateral, sin cadenas unidas con "·" (se escribe con comas o en una frase), sin numeración salvo en pasos reales, y sin cifras grandes con etiqueta chica como recurso por defecto. Las mayúsculas quedan para titulares en `display` y carteles de la tablet.
- **Colores fijos permitidos:** solo los de marcas ajenas que se muestran tal cual (WhatsApp, Mercado Pago, Excel). Todo lo demás sale de los tokens.

## Responsive

Todas las pantallas se adaptan con tres tramos (reglas comunes en `bundle.css`, ajustes propios al final del `<style>` de cada pantalla, en un bloque `/* Responsive */`):

- **Escritorio, 1025 px o más:** como se diseñaron.
- **Tablet, 721 a 1024 px:** la barra lateral queda solo con íconos (72 px, con el contador de vencidas arriba del ícono). Las grillas de 4 métricas pasan a 2 y los paneles laterales (detalle de clase, reglas de acceso, detalle de reportes, biblioteca de videos) bajan debajo del contenido.
- **Celular, 720 px o menos:** la barra lateral pasa a una fila de secciones que se desliza de costado, fija arriba; la barra superior deja solo búsqueda, notificaciones y avatar; todo va en una columna con 16 px de margen. Los botones del encabezado ocupan el ancho. Las tablas y el calendario semanal se deslizan de costado dentro de su tarjeta; las pestañas y los selectores segmentados también. En la app del alumno la maqueta pierde el marco y se ve a pantalla completa. La tablet de recepción apila el veredicto arriba y los datos abajo.
- Se revisó cada pantalla a 390 px y 768 px, en claro y oscuro, sin desborde horizontal. Para verlo, abrí la pantalla sola y achicá la ventana.

## Accesibilidad

- Objetivo WCAG 2.1 AA. Todas las pantallas pasan axe-core 4.10 en claro y oscuro (03/12/2026); quedan 2 falsos positivos de texto blanco sobre encabezados de color.
- En oscuro, `primary` se redefine en `bundle.css` como mezcla de 60 % violet-400 y 40 % violet-100: violet-400 como texto daba 3.9:1 sobre `surface`. Fondos verdes con texto usan `status-success-text`.
- Foco visible en todo lo interactivo, `sx-skip` para saltar al contenido, etiquetas asociadas a cada campo, `lang` y `<title>` en cada pantalla.
- En celular todo lo que se toca mide 44 px o más. Con `prefers-reduced-motion` se cortan animaciones.

## Estructura

- Sidebar fijo en `sidebar` con el logo arriba, colapsable a solo íconos; en celular pasa a barra inferior.
- Barra superior con buscador global de alumnos (nombre o email), notificaciones, selector de sede y menú de usuario. Breadcrumbs en pantallas internas.
- Breakpoints: escritorio 1440px, tablet 1024px, celular 390px.

## Componentes

La hoja completa vive en `components/bundle.css` (clases `sx-*`, todas sobre tokens). Cada componente tiene su guía en `components/<Nombre>/README.md`.

- **Acciones:** Button.
- **Formularios:** Input, Select, Search (global y check-in), DatePicker, Checkbox (y radio), Switch, FileUpload.
- **Datos:** Table, MetricCard, Badge, Avatar, Chart.
- **Navegación:** Sidebar (con barra inferior para celular), UserMenu (menú de usuario con selector de tema), Breadcrumbs, Tabs, Stepper, Pagination.
- **Superposiciones:** Modal, Toast.
- **Estados:** EmptyState, Skeleton.
- **Pantallas:** LoginScreen, PasswordRecovery (estados del login y recuperación de contraseña), ActivationScreen, DashboardScreen (panel del administrador), StudentsScreen (listado de alumnos), StudentProfileScreen (ficha con pagos), RegisterPaymentScreen (cobro en dos pasos), RoutineBuilderScreen (constructor de rutinas), VideoLibraryScreen (biblioteca de videos), CheckInScreen (check-in por QR en la tablet de recepción, frena a quien debe), StudentQRScreen (pase QR en la app del alumno), AccessControlScreen (ingresos del día y reglas de acceso), ReportsScreen (reportes interactivos: barras, líneas, torta o tabla, con detalle al tocar, y riesgo de baja), OnboardingScreen y OnboardingStepsScreen (alta de un gimnasio nuevo en 5 minutos: logo, planes y precios, cobros, importar alumnos), SettingsScreen (configuración: planes, precios, aumentos y descuentos), EmptyStatesScreen, ErrorStatesScreen y LoadingStatesScreen (estados vacíos, de error y de carga en contexto), LandingScreen (landing pública: la recepción cobrando en vivo, un día en el gimnasio con maquetas animadas, precios, pedido de prueba y botón Ingresar que abre el login), StudentAppScreen (app del alumno en el celular), RemindersScreen y RemindersActivityScreen (recordatorios de cuota por WhatsApp), ClassesScreen (clases y horarios con cupos) y ClassBookingScreen (reservas desde la app), PlatformGymsScreen, PlatformGymDetailScreen y PlatformGymLifecycleScreen (gimnasios, suscripciones, reanudar y habilitar, para el superadministrador), PaymentsScreen (cobros: pagos del día, acciones por recibo y cierre de caja), TrainersScreen (entrenadores, alumnos asignados, clases y permisos), NotificationsScreen (el panel de la campanita), AccountScreen (mi cuenta y menú de usuario), FeedbackStatesScreen (avisos con deshacer, confirmaciones antes de lo que no tiene vuelta y recibo imprimible), TrainerAppScreen (app del profesor: clases de hoy, asistencia y rutinas por renovar) y NotFoundScreen (404 pública).

Las pantallas usan el armazón `sx-app`: sidebar con selector de gimnasio arriba y usuario abajo, barra superior con buscador (`Ctrl K`), notificaciones y menú de usuario, y contenido con márgenes de `space-4`. Todo lo nuevo está en `components/bundle.css`, bajo "App shell y pantallas".

**Después de cada acción:** un aviso (`sx-toast`) dice qué pasó y, si se puede, ofrece "Deshacer" durante 10 segundos. Lo que no tiene vuelta (anular un pago, dar de baja) pide confirmación en un modal que explica qué cambia, con el botón en `sx-btn--danger` y el verbo de la acción. Ver FeedbackStatesScreen.

**Datos de ejemplo:** hoy es jueves 03/12/2026. Un pago de hoy cubre hasta el 01/01/2027. Los recibos se numeran "Recibo N° 2871". Nico es de recepción y Sergio da Spinning.

**Regla de producto:** cobrar una cuota toma dos clics desde el panel, el listado o el check-in: "Registrar pago" abre el cobro con el alumno ya elegido y el monto fijado por la tarifa.

Íconos de línea de 24px con trazo de 2px (`.sx-icon`), en `currentColor`.

## Logo

`assets/Logos/static-x-mark.svg` es la marca **provisional** del repositorio: una interpretación vectorial aproximada, no el archivo original. Reemplazala por el original autorizado cuando esté. El wordmark "Static-X" se escribe como texto aparte, en `display` y **sin punto final**, en todas las pantallas (sidebar, login, activación, landing).

## No sincronizado

- **Tokens del código:** la rama `feat/identity-and-gym-management@0aff370` usa otra paleta (`src/Static_X.Web/src/styles.css`: tema oscuro carbón, primario `#b38ae4`, Segoe UI, radio 6px, Impact como display). Por decisión, el sistema sigue el brief y no esos valores.
- **Wordmark:** `components/brand.tsx` escribe "Static-X." con un punto en `primary` (`brand-dot`). El sistema va sin punto: al implementar, sacá el `brand-dot` de `brand.tsx` y `styles.css`.
- **Modo oscuro:** el brief solo fija violet-900 como fondo. El fondo, las tarjetas y los bordes oscuros usan tres tonos nuevos (violet-950, violet-850 y violet-700), elegidos el 06/12/2026 para un violeta más profundo.
- **Propuestas, no del brief:** interlineados, `space-*`, `shadow-*`, `overlay`, `border-control`, `status-*-text` y `chart-*`.
- **`selected` en oscuro** es violet-400 al 24%: violet-800 se confundía con `surface`.
- **Componentes:** son vistas estáticas en HTML y CSS, sin bundle de React. Button e Input salen de `src/Static_X.Web/src/components/ui/`; el resto se diseñó desde el brief y todavía no existe en el código.
- **Recordarme** en el login: el brief lo pide, pero la API no tiene sesión persistente todavía (ver LoginScreen).
- **Voseo:** las pantallas usan voseo, como pide el brief. El código de la rama todavía usa "usted" (`login.tsx`, `shell.tsx`, la página de activación) y hay tests que verifican esos textos: hay que actualizarlos juntos.
- **Sin backend todavía:** check-in y asistencias, clases y reservas, recordatorios por WhatsApp, pagos por link y reportes. Los prototipos muestran esas acciones igual: es una decisión del producto. El check-in por QR ya está en la navegación, bajo Recepción.
