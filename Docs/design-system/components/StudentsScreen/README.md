# StudentsScreen

Listado de alumnos (`/students`): la pantalla que más usa la recepción.

## Anatomía

- **Filtros:** control segmentado Activas / Inactivas / Todas (parámetro `activo`), búsqueda por nombre, apellido o email (`search`), cuota y entrenador como chips de filtro.
- **Barra masiva:** aparece al seleccionar filas; invitar a la app y exportar.
- **Columnas:** alumno (avatar, nombre, email), estado de cuota (`Badge`), "Cubierta hasta" (en rojo si venció), último pago con su medio, estado de la cuenta en la app (activa, invitación enviada, sin cuenta), entrenador y acciones.
- **Acción por fila:** ícono de tarjeta = "Registrar pago" directo, sin entrar a la ficha.
- **Paginación:** 20 por página, como la API.

## Reglas

- El orden por defecto es por vencimiento ascendente: los que deben aparecen primero.
- Fechas en DD/MM/AAAA y números tabulares.
