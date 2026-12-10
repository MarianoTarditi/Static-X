# ReportsScreen

Reportes interactivos del gimnasio. Cada reporte se puede ver como barras, líneas, torta o tabla, y al tocar un mes, un día o una porción se abre su detalle.

## Anatomía

- **Período:** 3, 6 o 12 meses, o fechas a elección. Cambia todo lo de abajo: métricas, gráfico, detalle y tabla.
- **Métricas:** lo cobrado (contra el período anterior), las asistencias, los alumnos netos (altas menos bajas) y la retención.
- **Reportes:** Ingresos por medio de pago, Asistencias por actividad, Altas y bajas, y Horas pico (día de la semana por franja horaria).
- **Tipo de gráfico:**
  - Barras: apiladas cuando las series suman un total; agrupadas en altas y bajas.
  - Líneas: una por serie, con etiqueta directa.
  - Torta: el total de cada serie en el período.
  - Tabla: los mismos números, accesible sin hover.
- **Leyenda:** cada serie se prende y se apaga. El color sigue a la serie, nunca a su posición.
- **Tooltip:** al pasar por un mes muestra todas las series y el total. En líneas suma una guía vertical.
- **Detalle:**
  - Con un mes o un día elegido: el total, la variación contra el anterior, el reparto por serie y un botón al listado (por ejemplo, "Ver los pagos de noviembre").
  - Con una porción de la torta: su evolución mes a mes.
- **Riesgo de baja:** alumnos que vienen menos o dejaron de venir. Muestra el nivel, el último ingreso, los ingresos por semana, la cuota y el motivo, con un botón para escribirles por WhatsApp.

## Reglas

- Colores `chart-1`, `chart-2`, `chart-3` y `chart-other`, en ese orden. Los colores de estado no se usan como series.
- Un solo eje Y, siempre desde cero. Separación de 2px entre segmentos y puntas redondeadas de 4px.
- Los textos van en tinta de texto, nunca del color de la serie.
- Los datos de ejemplo cuadran con el panel: noviembre $ 8.040.000, 214 alumnos activos.
