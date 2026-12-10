# FeedbackStatesScreen

Qué responde el sistema después de una acción y antes de una que no tiene vuelta.

## Reglas

- **Avisos (`sx-toast`):** dicen qué pasó con el dato concreto (alumno, monto, recibo). Si se puede volver atrás, "Deshacer" queda 10 segundos con una barra de tiempo. Si algo falló a medias, dicen qué sí se hizo y ofrecen reintentar.
- **Confirmaciones (`sx-modal`):** solo para lo que no se deshace solo: anular un pago, dar de baja, cerrar la caja con diferencia, salir sin guardar. Explican qué cambia en una lista corta y el botón usa el verbo de la acción ("Anular pago", no "Aceptar"). Rojo (`sx-btn--danger`) solo cuando se pierde o se corta algo.
- **Recibo:** el mismo que llega por WhatsApp, listo para imprimir o bajar en PDF. Papel blanco en los dos modos.
