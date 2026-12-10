# AccessControlScreen

Panel de check-in del administrador: ingresos del día, quiénes fueron frenados por la cuota, lo cobrado en la puerta y las reglas de ingreso.

## Anatomía

- **Encabezado:** estado de la tablet de recepción (conectada, último escaneo), "Ingreso manual" y "Abrir modo recepción", que abre CheckInScreen.
- **Métricas:** ingresos de hoy, frenados por cuota (y qué pasó con ellos), cobrado en la puerta y lo que quedó sin cobrar.
- **Ingresos de hoy:** tabla con hora, alumno, resultado (Entró, Entró con aviso, Frenada, Excepción, Cobró y entró) y detalle. A quien se fue sin pagar se le puede mandar el link por WhatsApp.
- **Reglas de ingreso:** frenar con cuota vencida, días de gracia (0 a 3), aviso desde 3 días antes, frenar fichas sin pagos y excepción con PIN (máximo 1 por mes).
- **Ingresos por hora:** barras del día, con la hora actual resaltada.
