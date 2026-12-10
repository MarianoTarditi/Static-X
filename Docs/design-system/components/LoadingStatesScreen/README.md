# LoadingStatesScreen

Estados de carga. Si algo tarda menos de 300 ms no se muestra nada. Después se usan esqueletos con la forma del contenido; de 3 s en adelante, progreso, y de 10 s en adelante, la tarea pasa a segundo plano.

- **Tabla y panel:** esqueletos (`sx-skel`) que respetan las filas, las métricas y el gráfico, para que nada salte al cargar.
- **Botón mientras guarda:** pasa de normal a "Registrando…" y después a listo. Conserva su ancho y se bloquea mientras guarda, así un doble clic no cobra dos veces.
- **Subida de videos:** porcentaje, MB, tiempo restante y cola. Se puede seguir usando el sistema.
- **Importación de Excel:** muestra el anillo de progreso y cada paso.
- **Gráfico actualizando:** el gráfico anterior queda atenuado mientras llegan los datos nuevos.
- **App y check-in:** esqueleto del pase QR y "Validando…" en la tablet, que debe responder en menos de 1 s.
- **Guardado automático:** "Guardando…" pasa a "Guardado hace 2 s", con un toast que permite deshacer.
