# DashboardScreen

Panel del administrador del gimnasio: lo primero que ve la dueña o el dueño al entrar.

## Anatomía

- **Encabezado:** saludo en `heading-32`, la fecha dentro del subtítulo ("Jueves 3 de diciembre. Así viene Fénix Training Club.") y dos acciones: "Nueva ficha" (secundario) y "Registrar pago" (`sx-btn--primary`).
- **La puerta, ahora:** la franja que abre el panel, en violet-900 (en oscuro, violet-800 con borde violet-600). Muestra lo que pasa en recepción en este momento: estado de la tablet, ingresos de hoy, alumnos adentro, frenados por cuota vencida y lo cobrado en la puerta. Debajo, el último alumno frenado que sigue en recepción, con "Cobrar $ 42.000" a mano. Reemplaza la fila de cuatro tarjetas de métricas: alumnos activos y cuotas por vencer ya están en "Estado de las cuotas", y lo cobrado en el mes en el subtítulo del gráfico. Es el elemento propio de Static-X en la app y el único con fondo oscuro.
- **Cobros de 6 meses:** barras `chart-1`; el mes en curso va al 45% de opacidad y con la etiqueta "(en curso)" para no leerse como caída. Debajo, promedio, mejor mes y crecimiento.
- **Estado de las cuotas:** barra apilada con los cuatro estados del backend (al día, por vencer, vencida, sin pagos) y los medios de pago del mes.
- **Cuotas vencidas:** lista con "Registrar pago" por fila; abre RegisterPaymentScreen con el alumno ya elegido (2 clics).
- **Últimos pagos:** quién pagó, medio, monto y quién lo registró.
- **Aviso:** alumnos activos sin cuenta en la app, con acceso a invitarlos.

## Datos del backend

`GET /api/dashboard` (fichas totales, activas, inactivas y activas sin cuenta), `GET /api/payments/summary` (cobertura y renovaciones estimadas) y `GET /api/payments/collections` (cobrado por medio, solo administrador). El gráfico de 6 meses sale de pedir `collections` por mes.
