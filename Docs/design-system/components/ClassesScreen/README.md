# ClassesScreen

Calendario semanal de clases con cupos, para administración y recepción.

## Anatomía

- **Barra:** semana anterior, hoy y siguiente; filtro por sala; leyenda de tipos.
- **Calendario:** lunes a sábado de 7 a 22 h. Cada clase es un bloque teñido con su color de serie (`chart-1` Funcional, `chart-2` Cross, `chart-3` Spinning, `chart-other` Movilidad), con nombre, cupo `13/16`, hora, sala, entrenador y una barra de ocupación. Si se llena dice "Lleno +3" (en espera) en `status-warning-text`. El día de hoy va sombreado y una línea roja marca la hora actual.
- **Detalle de la clase seleccionada:** encabezado con el color del tipo, cupo, inscriptos con su estado de cuota y lista de espera ordenada con "Dar lugar".

## Reglas

- Cuando alguien cancela, el primero de la lista de espera recibe el lugar y un aviso por WhatsApp; tiene 30 minutos para confirmar.
- El tipo nunca se distingue solo por color: el nombre siempre está escrito.

## Pendiente de backend

No hay clases, salas ni reservas en la API todavía.
