# Brief de diseño

**Diseñá el sistema de interfaces completo de "Static-X", un software de gestión para gimnasios. Lo usan recepcionistas, entrenadores y dueños. Adjunto el logo como referencia de marca.**

1. IDENTIDAD VISUAL

Paleta (conservar los violetas del logo):

- Violeta 900 #1E0F3D: fondo del sidebar y del modo oscuro
- Violeta 800 #2A1650: títulos y textos destacados
- Violeta 600 #5B34A8: color primario, botones y links
- Violeta 400 #9566E0: hover, foco e íconos activos
- Violeta 100 #EEE7FB: fondos suaves, filas seleccionadas y chips
- Degradado de marca: #3B1F75 → #9566E0 a 45°, como en la X del logo. Usalo con moderación: header del login, tarjeta principal del dashboard y botón de check-in
- Neutros: #FFFFFF, #F5F4F8 (fondo de la app), #E4E1EC (bordes), #6B6478 (texto secundario), #16121F (texto principal)
- Estados: verde #22A06B activo o pagado, ámbar #E8A317 por vencer, rojo #D64545 vencido o bloqueado, azul #3B82F6 informativo

Tipografía:

- Títulos: sans geométrica, condensada, en itálica y negrita, con estilo deportivo como el wordmark (por ejemplo Saira Condensed o Rajdhani)
- Cuerpo y datos: Inter, con números tabulares en tablas y montos
- Escala: 32 / 24 / 20 / 16 / 14 / 12 px

Estilo:

- Moderno, enérgico y profesional, sin parecer un juego
- Detalles con cortes diagonales inspirados en la X: esquinas biseladas en tarjetas destacadas, separadores en ángulo y fondos con franjas diagonales sutiles
- Radio de bordes de 8 px, sombras suaves y espaciado en múltiplos de 8
- Íconos de línea consistentes (Lucide o similar)
- Diseñar modo claro y modo oscuro

2. ESTRUCTURA Y NAVEGACIÓN

- Sidebar fijo en violeta oscuro con el logo arriba, colapsable a solo íconos
- Barra superior con buscador global de socios por nombre o DNI, notificaciones, selector de sede y menú de usuario
- Breadcrumbs en pantallas internas
- Responsive: escritorio 1440 px, tablet 1024 px y celular 390 px. En celular, el sidebar pasa a una barra inferior

3. PANTALLAS

Login

- Pantalla dividida: a un lado el degradado de marca con el logo grande y al otro el formulario
- Email, contraseña, "recordarme" y "olvidé mi contraseña"

Dashboard

- Tarjetas de métricas: socios activos, ingresos del mes con variación frente al mes anterior, asistencias de hoy y cuotas por vencer en los próximos 7 días
- Gráfico de ingresos de los últimos 6 meses
- Gráfico de asistencias por hora para ver la ocupación
- Lista de últimos check-ins con foto y hora
- Lista de cuotas vencidas con acción rápida "Registrar pago"
- Próximas clases del día con cupo ocupado

Socios

- Tabla con foto, nombre, DNI, plan, vencimiento, estado y última asistencia
- Filtros por estado, plan y sede, búsqueda, orden y paginación
- Acciones masivas: exportar y enviar recordatorio
- Ficha del socio con encabezado de foto, datos y estado. Pestañas: Resumen, Pagos, Asistencias, Rutina, Apto médico y Notas

Alta y edición de socio

- Formulario por pasos: datos personales, contacto y emergencia, plan y pago inicial, apto médico, foto
- Validaciones visibles y resumen final antes de confirmar

Planes y membresías

- Tarjetas por plan con precio, duración, accesos por semana y clases incluidas
- Crear y editar plan, descuentos y promociones

Pagos y cuotas

- Registrar pago: buscar socio, elegir concepto, monto, medio de pago (efectivo, débito, transferencia o Mercado Pago) y emitir comprobante
- Historial con filtros por fecha y medio
- Vista de deudores con total adeudado y días de atraso

Check-in o control de acceso

- Pensado para la recepción, en tablet o pantalla táctil
- Campo grande para DNI o escaneo de QR
- Respuesta a pantalla completa: verde "Acceso permitido" con foto y días restantes, o rojo "Cuota vencida" con acción para cobrar

Clases y horarios

- Calendario semanal por sala, con bloques de color por tipo de clase
- Detalle de clase con entrenador, cupo, inscriptos y lista de espera

Entrenadores y staff

- Listado con roles y permisos: administrador, recepción y entrenador
- Ficha con horarios asignados y clases

Rutinas

- Constructor de rutinas por día, con ejercicio, series, repeticiones, peso y descanso
- Asignar rutina a un socio

Reportes

- Ingresos, altas y bajas, retención, asistencias y ocupación por clase
- Selector de rango de fechas y exportación a PDF y Excel

Configuración

- Datos del gimnasio, sedes, horarios de apertura, medios de pago, notificaciones y usuarios

4. COMPONENTES

Armá también una hoja de componentes con: botones primario, secundario, fantasma y peligro en todos sus estados; inputs, selects, datepicker y búsqueda; tablas; tarjetas de métricas; badges de estado; avatares; tabs; modales; toasts; estados vacíos ilustrados; skeletons de carga; y paginación.

5. REQUISITOS

- Todos los textos en español rioplatense, con montos en pesos argentinos y fechas en formato DD/MM/AAAA
- Contraste accesible (WCAG AA) sobre los violetas
- Datos de ejemplo realistas: nombres, planes y montos verosímiles
- Prioridad: que la recepción pueda hacer check-in y cobrar una cuota en menos de tres clics
