# RoutineBuilderScreen

Constructor de la rutina de un alumno, para entrenadores.

## Anatomía

- **Encabezado:** título de la rutina, días y ejercicios, última edición y estado de guardado ("Cambios sin guardar").
- **Días:** tarjetas por día; la activa con el degradado y la esquina biselada. "Agregar día" al final.
- **Tabla editable:** cada celda es un campo que se ve como texto hasta el hover o la selección. Ejercicio con su video vinculado, series, repeticiones o tiempo, descanso y notas. Se reordena arrastrando.
- **Indicaciones generales** de la rutina.
- **Biblioteca de videos** al costado para vincular un video a cada ejercicio.

## Datos del backend

`StudentRoutine` (título, indicaciones, días) y `StudentRoutineExercise` (nombre, series, repeticiones o duración en segundos, descanso, notas). La API guarda con `revision`: si otro entrenador guardó antes, avisar y no pisar.
